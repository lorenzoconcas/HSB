// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Constants;
using Xunit;

namespace HSB.Tests;

/// <summary>The ban list works from the current directory, so these tests must not run in parallel.</summary>
[Collection("ip-filter-files")]
public sealed class IpFilterTests : IDisposable
{
    private const string BanFile = "./banned_ips.txt";
    private const string AllowFile = "./allowed_ips.txt";

    public IpFilterTests()
    {
        File.Delete(BanFile);
        File.Delete(AllowFile);
    }

    public void Dispose()
    {
        File.Delete(BanFile);
        File.Delete(AllowFile);
    }

    private static TestServer StartWith(BlockMode mode) => TestServer.Start(config =>
    {
        config.BlockMode = mode;
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    private static Task<string> Ping(TestServer s) =>
        s.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n", timeoutMs: 2000);

    [Fact]
    public async Task BanList_BlocksListedIp_EvenWithoutAnAllowFile()
    {
        File.WriteAllText(BanFile, "127.0.0.1\n::ffff:127.0.0.1\n::1\n");
        var server = StartWith(BlockMode.BanList);

        Assert.Equal(403, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task BanList_AllowsUnlistedIp()
    {
        File.WriteAllText(BanFile, "10.9.9.9\n");
        var server = StartWith(BlockMode.BanList);

        Assert.Equal(200, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task BanList_WithoutAnyFile_DoesNotFail()
    {
        var server = StartWith(BlockMode.BanList);

        Assert.Equal(200, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task AllowList_BlocksUnlistedIp()
    {
        File.WriteAllText(AllowFile, "10.9.9.9\n");
        var server = StartWith(BlockMode.AllowList);

        Assert.Equal(403, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task AllowList_MissingFile_FailsClosed()
    {
        var server = StartWith(BlockMode.AllowList);

        Assert.Equal(403, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task AllowList_AllowsListedIp()
    {
        File.WriteAllText(AllowFile, "# comment\n127.0.0.1\n::ffff:127.0.0.1\n::1\n");
        var server = StartWith(BlockMode.AllowList);

        Assert.Equal(200, TestServer.StatusOf(await Ping(server)));
    }

    [Fact]
    public async Task EditedList_IsPickedUpWithoutRestart()
    {
        File.WriteAllText(BanFile, "10.9.9.9\n");
        var server = StartWith(BlockMode.BanList);
        Assert.Equal(200, TestServer.StatusOf(await Ping(server)));

        File.WriteAllText(BanFile, "10.9.9.9\n127.0.0.1\n::ffff:127.0.0.1\n::1\n");
        await Task.Delay(1200); // lists are re-read at most once per second
        Assert.Equal(403, TestServer.StatusOf(await Ping(server)));
    }
}


public sealed class IpListStoreTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "hsb-ips-" + Guid.NewGuid().ToString("N") + ".txt");

    public void Dispose() => File.Delete(path);

    [Fact]
    public void TryAdd_IsAtomicAndDeduplicated()
    {
        Parallel.For(0, 200, _ => Utils.IpListStore.TryAdd(path, "203.0.113.7"));

        Assert.Equal(["203.0.113.7"], File.ReadAllLines(path));
        Assert.True(Utils.IpListStore.Contains(path, "203.0.113.7"));
    }

    [Fact]
    public void TryAdd_RefusesNewlinesInTheAddress()
    {
        Assert.False(Utils.IpListStore.TryAdd(path, "1.2.3.4\n5.6.7.8"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Contains_FollowsFileChanges_AndMissingFileIsEmpty()
    {
        Assert.False(Utils.IpListStore.Contains(path, "1.1.1.1"));

        File.WriteAllText(path, "1.1.1.1\n");
        Assert.True(Utils.IpListStore.Contains(path, "1.1.1.1"));

        File.WriteAllText(path, "2.2.2.2\n3.3.3.3\n"); // different length: seen immediately
        Assert.False(Utils.IpListStore.Contains(path, "1.1.1.1"));
        Assert.True(Utils.IpListStore.Contains(path, "2.2.2.2"));
    }

    [Fact]
    public async Task Contains_SeesSameLengthEditsWithinASecond()
    {
        File.WriteAllText(path, "1.1.1.1\n");
        Assert.True(Utils.IpListStore.Contains(path, "1.1.1.1"));

        File.WriteAllText(path, "2.2.2.2\n"); // same length, possibly the same timestamp tick
        await Task.Delay(1200);
        Assert.False(Utils.IpListStore.Contains(path, "1.1.1.1"));
        Assert.True(Utils.IpListStore.Contains(path, "2.2.2.2"));
    }
}
