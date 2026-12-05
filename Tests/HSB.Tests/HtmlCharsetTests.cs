// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using Xunit;

namespace HSB.Tests;

/// <summary>The charset an HTML response declares must be the one its bytes are written in.</summary>
public sealed class HtmlCharsetTests
{
    private const string Page = "<!doctype html><meta charset=\"utf-8\"><p>città · perché</p>";

    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "html-" + Guid.NewGuid().ToString("N"));

    private static readonly TestServer Server = TestServer.Start(config =>
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "index.html"), Page, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(Root, "plain.html"), Page, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(Root, "wide.html"), Page, Encoding.Unicode);
        File.WriteAllText(Path.Combine(Root, "tiny.html"), "ok", new UTF8Encoding(false));
        config.StaticFolderPath = Root;
        config.Get("/file/:name", (Request req, Response res) => res.SendHtmlFile(Path.Combine(Root, req.Parameters["name"])));
        config.Get("/latin", (Request req, Response res) => res.SendHtmlContent("<p>città</p>", encoding: "iso-8859-1"));
    });

    private static readonly HttpClient Client = new() { BaseAddress = new Uri($"http://127.0.0.1:{Server.Port}") };

    [Theory]
    [InlineData("/file/plain.html")]
    [InlineData("/file/wide.html")]
    public async Task SendHtmlFile_DeclaresTheEncodingItSends(string path)
    {
        var reply = await Client.GetAsync(path);

        Assert.Equal("utf-8", reply.Content.Headers.ContentType!.CharSet);
        Assert.Equal(Page, Encoding.UTF8.GetString(await reply.Content.ReadAsByteArrayAsync()));
    }

    [Fact]
    public async Task SendHtmlFile_SendsAFileShorterThanFourBytes()
    {
        var reply = await Client.GetAsync("/file/tiny.html");

        Assert.Equal(200, (int)reply.StatusCode);
        Assert.Equal("ok", await reply.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SendHtmlContent_EncodesWithTheRequestedEncoding()
    {
        var reply = await Client.GetAsync("/latin");

        Assert.Equal("iso-8859-1", reply.Content.Headers.ContentType!.CharSet);
        Assert.Equal("<p>città</p>", Encoding.Latin1.GetString(await reply.Content.ReadAsByteArrayAsync()));
    }

    [Fact]
    public async Task TheRoot_IsServedLikeAnyOtherStaticFile()
    {
        var root = await Client.GetAsync("/");
        var named = await Client.GetAsync("/index.html");

        Assert.Equal(named.Content.Headers.ContentType, root.Content.Headers.ContentType);
        Assert.Equal(await named.Content.ReadAsByteArrayAsync(), await root.Content.ReadAsByteArrayAsync());
        Assert.NotNull(root.Headers.ETag);

        using var again = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, "/");
        again.Headers.IfNoneMatch.Add(root.Headers.ETag!);
        Assert.Equal(304, (int)(await Client.SendAsync(again)).StatusCode);
    }
}
