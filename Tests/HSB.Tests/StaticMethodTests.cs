// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

/// <summary>Static files can only be read: any other method is refused instead of being answered as a GET.</summary>
public sealed class StaticMethodTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "methods-" + Guid.NewGuid().ToString("N"));

    private static readonly TestServer WithFolder = TestServer.Start(config =>
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "index.html"), "home");
        File.WriteAllText(Path.Combine(Root, "ten.txt"), "0123456789");
        config.StaticFolderPath = Root;
        config.Post("/ten.txt", (Request req, Response res) => res.Send("a route"));
    });

    private static readonly TestServer WithoutFolder = TestServer.Start(_ => { });

    private static async Task<HttpResponseMessage> Send(TestServer server, string method, string path)
    {
        using var client = new HttpClient();
        return await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), $"http://127.0.0.1:{server.Port}{path}"));
    }

    [Theory]
    [InlineData("POST", "/")]
    [InlineData("DELETE", "/")]
    [InlineData("PUT", "/index.html")]
    [InlineData("DELETE", "/ten.txt")]
    [InlineData("PATCH", "/ten.txt")]
    [InlineData("OPTIONS", "/ten.txt")]
    public async Task OtherMethods_AreNotAllowed(string method, string path)
    {
        var reply = await Send(WithFolder, method, path);

        Assert.Equal(405, (int)reply.StatusCode);
        Assert.Equal(["GET", "HEAD"], reply.Content.Headers.Allow);
        Assert.DoesNotContain("0123456789", await reply.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("GET", "/")]
    [InlineData("HEAD", "/")]
    [InlineData("GET", "/ten.txt")]
    [InlineData("HEAD", "/ten.txt")]
    public async Task ReadingStillWorks(string method, string path) =>
        Assert.Equal(200, (int)(await Send(WithFolder, method, path)).StatusCode);

    [Fact]
    public async Task ARouteOnTheSamePath_ComesFirst() =>
        Assert.Equal("a route", await (await Send(WithFolder, "POST", "/ten.txt")).Content.ReadAsStringAsync());

    [Fact]
    public async Task AMissingPath_IsStillNotFound() =>
        Assert.Equal(404, (int)(await Send(WithFolder, "POST", "/nothing.txt")).StatusCode);

    [Fact]
    public async Task TheDefaultHomePage_IsReadOnlyToo()
    {
        Assert.Equal(200, (int)(await Send(WithoutFolder, "GET", "/")).StatusCode);
        Assert.Equal(405, (int)(await Send(WithoutFolder, "POST", "/")).StatusCode);
    }
}
