// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace HSB;

/// <summary>
/// In-memory session store of a server (<see cref="Configuration.Sessions"/>). Thread-safe, bounded (<see cref="MaxSessions"/>) and expiring: a client
/// that never presents a cookie cannot grow the store without limit.
/// </summary>
public class SessionManager
{
    private readonly ConcurrentDictionary<string, Session> data = new();
    private long nextPurgeUtcTicks;
    private long nextForcedPurgeUtcTicks;

    /// <summary>Maximum number of stored sessions; beyond it new visitors get a transient (unstored) session.</summary>
    public int MaxSessions { get; set; } = 100_000;

    public string CreateSession(Session sessionData)
    {
        while (true)
        {
            var uuid = NewToken();
            if (data.TryAdd(uuid, sessionData))
            {
                return uuid;
            }
        }
    }

    /// <summary>Stores the session unless the store is full (after dropping expired sessions).</summary>
    internal bool TryCreateSession(Session sessionData, out string token)
    {
        PurgeExpiredIfDue();

        if (data.Count >= MaxSessions)
        {
            // A full store must not turn every new visitor into a scan of the whole store: forced purges are rate limited.
            PurgeExpiredIfDue(force: true);
            if (data.Count >= MaxSessions)
            {
                token = string.Empty;
                return false;
            }
        }

        token = CreateSession(sessionData);
        return true;
    }

    public Session GetSession(string token)
    {
        if (!TryGetValidSession(token, out var session) || session == null)
        {
            throw new KeyNotFoundException("Session not found or expired");
        }

        return session;
    }

    internal bool IsValidSession(string value) => TryGetValidSession(value, out _);

    internal bool TryGetValidSession(string token, out Session? session)
    {
        if (data.TryGetValue(token, out var found))
        {
            if (!found.IsExpired(DateTimeOffset.UtcNow))
            {
                session = found;
                return true;
            }

            data.TryRemove(token, out _);
        }

        session = null;
        return false;
    }

    internal void Remove(string token) => data.TryRemove(token, out _);

    public int Count => data.Count;

    private static string NewToken() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private void PurgeExpiredIfDue(bool force = false)
    {
        var now = DateTime.UtcNow.Ticks;
        // Regular purge once a minute; when the store is full, at most once a second.
        ref var field = ref (force ? ref nextForcedPurgeUtcTicks : ref nextPurgeUtcTicks);
        var interval = force ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
        var due = Interlocked.Read(ref field);
        if (now < due || Interlocked.CompareExchange(ref field, now + interval, due) != due)
        {
            return;
        }

        PurgeExpired();
    }

    private void PurgeExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in data)
        {
            if (pair.Value.IsExpired(now))
            {
                data.TryRemove(pair.Key, out _);
            }
        }
    }
}

public class Session
{
    private readonly ConcurrentDictionary<string, object> attributes = new();

    /// <summary>When the session stops being valid; null means it never does.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public Session()
    {
    }

    public Session(DateTimeOffset? expiresAt)
    {
        ExpiresAt = expiresAt;
    }

    internal bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    internal void CopyAttributesTo(Session other)
    {
        foreach (var pair in attributes)
        {
            other.attributes[pair.Key] = pair.Value;
        }
    }

    public T? GetAttribute<T>(string name)
    {
        return attributes.TryGetValue(name, out var value) && value is T typed ? typed : default;
    }

    public void SetAttribute<T>(string name, T item)
    {
        attributes[name] = item!;
    }
}
