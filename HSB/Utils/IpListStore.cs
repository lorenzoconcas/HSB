// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;

namespace HSB.Utils;

/// <summary>
/// IP list files (allowed_ips.txt / banned_ips.txt) cached in memory and reloaded only when the file changes,
/// instead of being re-read from disk on every request. Appends are serialized and the list is bounded.
/// </summary>
internal static class IpListStore
{
    /// <summary>Upper bound for auto-appended entries, so an attacker cannot grow the file without limit.</summary>
    public const int MaxEntries = 100_000;

    /// <summary>
    /// A snapshot is also refreshed after this long even when size and timestamp look unchanged: file systems with
    /// coarse timestamps (or an edit of the same length within one tick) would otherwise serve a stale list.
    /// </summary>
    private static readonly long MaxSnapshotAgeTicks = TimeSpan.FromSeconds(1).Ticks;

    private sealed record Snapshot(DateTime LastWriteUtc, long Length, long LoadedAtTicks, HashSet<string> Entries);

    private static readonly ConcurrentDictionary<string, Snapshot> Cache = new();
    private static readonly object WriteLock = new();

    public static bool Exists(string path) => File.Exists(path);

    public static bool Contains(string path, string ip)
    {
        var entries = Load(path);
        return entries != null && entries.Contains(ip.Trim());
    }

    /// <summary>Appends the address unless it is already listed or the list is full. Returns true when it was added.</summary>
    public static bool TryAdd(string path, string ip)
    {
        ip = ip.Trim();
        if (ip.Length == 0 || ip.Contains('\n') || ip.Contains('\r'))
        {
            return false;
        }

        lock (WriteLock)
        {
            var entries = Load(path);
            if (entries != null && (entries.Contains(ip) || entries.Count >= MaxEntries))
            {
                return false;
            }

            File.AppendAllText(path, ip + "\n");
            Cache.TryRemove(path, out _);
            return true;
        }
    }

    private static HashSet<string>? Load(string path)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists)
            {
                Cache.TryRemove(path, out _);
                return null;
            }
        }
        catch (IOException)
        {
            return null;
        }

        if (Cache.TryGetValue(path, out var snapshot) &&
            snapshot.LastWriteUtc == info.LastWriteTimeUtc &&
            snapshot.Length == info.Length &&
            DateTime.UtcNow.Ticks - snapshot.LoadedAtTicks < MaxSnapshotAgeTicks)
        {
            return snapshot.Entries;
        }

        try
        {
            var entries = new HashSet<string>(
                File.ReadAllLines(path)
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0 && !line.StartsWith('#')),
                StringComparer.OrdinalIgnoreCase);

            Cache[path] = new Snapshot(info.LastWriteTimeUtc, info.Length, DateTime.UtcNow.Ticks, entries);
            return entries;
        }
        catch (IOException)
        {
            // The file is being written right now: keep serving the previous snapshot if there is one.
            return snapshot?.Entries;
        }
    }
}
