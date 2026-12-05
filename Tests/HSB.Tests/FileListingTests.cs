// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;
using Xunit;

namespace HSB.Tests;

/// <summary>The development file server (<c>ListFiles</c>), modelled on <c>python -m http.server</c>.</summary>
public sealed class FileListingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hsb-list").FullName;

    public FileListingTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "sub dir", "deeper"));
        Directory.CreateDirectory(Path.Combine(root, "site"));
        Directory.CreateDirectory(Path.Combine(root, "old"));
        File.WriteAllText(Path.Combine(root, "sub dir", "inner file.txt"), "INNER");
        File.WriteAllText(Path.Combine(root, "site", "index.html"), "SITE");
        File.WriteAllText(Path.Combine(root, "old", "index.htm"), "OLD");
        File.WriteAllText(Path.Combine(root, ".hidden"), "H");
        File.WriteAllText(Path.Combine(root, "b&#.txt"), "x");
    }

    public void Dispose() => Directory.Delete(root, true);

    private TestServer Start(Action<Configuration>? extra = null) => TestServer.Start(config =>
    {
        config.ListFiles = true;
        config.StaticFolderPath = root;
        extra?.Invoke(config);
    });

    private static async Task<HttpReply> Get(HttpTestClient client, string path)
    {
        await client.SendAsync($"GET {path} HTTP/1.1\r\nHost: x\r\n\r\n");
        var reply = await client.ReadReplyAsync(3000);
        Assert.NotNull(reply);
        return reply;
    }

    private static string[] Links(HttpReply reply) =>
        Regex.Matches(reply.Body, "<a href='([^']*)'>").Select(m => m.Groups[1].Value).ToArray();

    [Fact]
    public async Task FoldersWithoutAnIndex_AreListed_AndFilesDownloaded()
    {
        using var client = await HttpTestClient.ConnectAsync(Start().Port);

        var top = await Get(client, "/");
        Assert.Equal(["/.hidden", "/b%26%23.txt", "/old/", "/site/", "/sub%20dir/"], Links(top));
        Assert.Contains(">b&amp;#.txt</a>", top.Body);
        Assert.Equal(["/", "/sub%20dir/deeper/", "/sub%20dir/inner%20file.txt"], Links(await Get(client, "/sub%20dir/")));
        Assert.Equal(["/sub%20dir/"], Links(await Get(client, "/sub%20dir/deeper/")));
        Assert.Equal("INNER", (await Get(client, "/sub%20dir/inner%20file.txt")).Body);
        Assert.Equal(404, (await Get(client, "/missing")).Status);
    }

    [Theory]
    [InlineData("/site/", "SITE")]
    [InlineData("/old/", "OLD")]
    public async Task AFolderWithAnIndex_ServesIt(string path, string content)
    {
        using var client = await HttpTestClient.ConnectAsync(Start().Port);

        Assert.Equal(content, (await Get(client, path)).Body);
    }

    [Fact]
    public async Task TheIndexOfTheRoot_ReplacesTheList()
    {
        File.WriteAllText(Path.Combine(root, "index.html"), "HOME");
        using var client = await HttpTestClient.ConnectAsync(Start().Port);

        Assert.Equal("HOME", (await Get(client, "/")).Body);
    }

    [Fact]
    public async Task AFolderWithoutTheSlash_IsRedirected()
    {
        var server = Start();

        var reply = await server.SendRawAsync("GET /sub%20dir?x=1 HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(301, TestServer.StatusOf(reply));
        Assert.Contains("Location: /sub%20dir/?x=1", reply);
    }

    [Fact]
    public async Task WithoutTheFlag_NothingIsListedOrRedirected()
    {
        var server = TestServer.Start(config => config.StaticFolderPath = root);
        using var client = await HttpTestClient.ConnectAsync(server.Port);

        foreach (var path in new[] {"/sub%20dir", "/sub%20dir/", "/site", "/site/", "/old/"})
        {
            Assert.Equal(404, (await Get(client, path)).Status);
        }

        Assert.DoesNotContain(".hidden", (await Get(client, "/")).Body);
    }

    [Fact]
    public async Task RegisteredRoutes_ComeFirst()
    {
        var server = Start(config => config.Get("/site/", (Response res) => res.Send("ROUTE")));
        using var client = await HttpTestClient.ConnectAsync(server.Port);

        Assert.Equal("ROUTE", (await Get(client, "/site/")).Body);
    }
}
