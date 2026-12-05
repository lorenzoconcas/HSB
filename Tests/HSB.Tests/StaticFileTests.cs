// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

/// <summary>Validators, conditional requests and byte ranges for static files.</summary>
public sealed class StaticFileTests
{
    private static readonly byte[] Big = Enumerable.Range(0, 300_000).Select(i => (byte)('a' + i % 26)).ToArray();

    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "static-files-" + Guid.NewGuid().ToString("N"));

    private static readonly TestServer Server = TestServer.Start(config =>
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "ten.txt"), "0123456789");
        File.WriteAllBytes(Path.Combine(Root, "big.bin"), Big);
        config.StaticFolderPath = Root;
        config.StaticCacheControl = "public, max-age=60";
    });

    private static string Get(string path, params string[] headers) =>
        $"GET {path} HTTP/1.1\r\nHost: x\r\n{string.Concat(headers.Select(h => h + "\r\n"))}\r\n";

    private static async Task<HttpReply> Reply(string request)
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);
        await client.SendAsync(request);
        return (await client.ReadReplyAsync())!;
    }

    private static async Task<(string ETag, string LastModified)> ValidatorsAsync()
    {
        var reply = await Reply(Get("/ten.txt"));
        return (reply.Header("ETag")!, reply.Header("Last-Modified")!);
    }

    // ---- validators ---------------------------------------------------------------------------

    [Fact]
    public async Task File_CarriesValidators_AndTheCacheControlFromTheConfiguration()
    {
        var reply = await Reply(Get("/ten.txt"));

        Assert.Equal(200, reply.Status);
        Assert.Equal("0123456789", reply.Body);
        Assert.Matches("^\"[0-9a-f]+-[0-9a-f]+\"$", reply.Header("ETag"));
        Assert.Equal("bytes", reply.Header("Accept-Ranges"));
        Assert.Equal("public, max-age=60", reply.Header("Cache-Control"));

        var expected = new FileInfo(Path.Combine(Root, "ten.txt")).LastWriteTimeUtc;
        Assert.StartsWith(expected.ToString("ddd, dd MMM yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            reply.Header("Last-Modified"));
    }

    // ---- conditional requests -----------------------------------------------------------------

    [Fact]
    public async Task IfNoneMatch_WithTheCurrentETag_Is304_AndKeepsTheConnectionUsable()
    {
        var (etag, _) = await ValidatorsAsync();
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Get("/ten.txt", $"If-None-Match: {etag}"));
        var notModified = await client.ReadReplyAsync();
        await client.SendAsync(Get("/ten.txt"));
        var next = await client.ReadReplyAsync();

        Assert.Equal(304, notModified!.Status);
        Assert.Equal("", notModified.Body);
        Assert.Null(notModified.Header("Content-Length"));
        Assert.Equal(etag, notModified.Header("ETag"));
        Assert.Equal(200, next!.Status);
        Assert.Equal("0123456789", next.Body);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("\"other\", {etag}")]
    [InlineData("W/{etag}")]
    public async Task IfNoneMatch_Variants_Are304(string template)
    {
        var (etag, _) = await ValidatorsAsync();
        var reply = await Reply(Get("/ten.txt", "If-None-Match: " + template.Replace("{etag}", etag)));
        Assert.Equal(304, reply.Status);
    }

    [Fact]
    public async Task IfNoneMatch_WithAnotherETag_ServesTheFile()
    {
        var reply = await Reply(Get("/ten.txt", "If-None-Match: \"stale\""));
        Assert.Equal(200, reply.Status);
    }

    [Fact]
    public async Task IfModifiedSince_IsHonoured()
    {
        var (_, lastModified) = await ValidatorsAsync();

        Assert.Equal(304, (await Reply(Get("/ten.txt", $"If-Modified-Since: {lastModified}"))).Status);
        Assert.Equal(200, (await Reply(Get("/ten.txt", "If-Modified-Since: Mon, 01 Jan 2001 00:00:00 GMT"))).Status);
        Assert.Equal(200, (await Reply(Get("/ten.txt", "If-Modified-Since: not a date"))).Status);
    }

    [Fact]
    public async Task IfNoneMatch_TakesPrecedenceOverIfModifiedSince()
    {
        var (_, lastModified) = await ValidatorsAsync();

        var reply = await Reply(Get("/ten.txt", "If-None-Match: \"stale\"", $"If-Modified-Since: {lastModified}"));

        Assert.Equal(200, reply.Status);
    }

    // ---- ranges -------------------------------------------------------------------------------

    [Theory]
    [InlineData("bytes=2-5", "2345", "bytes 2-5/10")]
    [InlineData("bytes=7-", "789", "bytes 7-9/10")]
    [InlineData("bytes=-3", "789", "bytes 7-9/10")]
    [InlineData("bytes=0-0", "0", "bytes 0-0/10")]
    [InlineData("bytes=5-100", "56789", "bytes 5-9/10")]
    [InlineData("bytes=-100", "0123456789", "bytes 0-9/10")]
    public async Task SingleRange_Is206WithTheRightSlice(string range, string expectedBody, string contentRange)
    {
        var reply = await Reply(Get("/ten.txt", "Range: " + range));

        Assert.Equal(206, reply.Status);
        Assert.Equal(expectedBody, reply.Body);
        Assert.Equal(contentRange, reply.Header("Content-Range"));
        Assert.Equal(expectedBody.Length.ToString(), reply.Header("Content-Length"));
    }

    [Theory]
    [InlineData("bytes=20-30")]
    [InlineData("bytes=10-")]
    [InlineData("bytes=-0")]
    public async Task UnsatisfiableRange_Is416(string range)
    {
        var reply = await Reply(Get("/ten.txt", "Range: " + range));

        Assert.Equal(416, reply.Status);
        Assert.Equal("bytes */10", reply.Header("Content-Range"));
        Assert.Equal("", reply.Body);
    }

    [Theory]
    [InlineData("bytes=0-1,4-5")]
    [InlineData("items=0-1")]
    [InlineData("bytes=abc")]
    [InlineData("bytes=5-2")]
    [InlineData("bytes=")]
    public async Task IgnorableRange_ServesTheWholeFile(string range)
    {
        var reply = await Reply(Get("/ten.txt", "Range: " + range));

        Assert.Equal(200, reply.Status);
        Assert.Equal("0123456789", reply.Body);
    }

    [Fact]
    public async Task IfRange_AppliesTheRangeOnlyToTheCurrentVersion()
    {
        var (etag, _) = await ValidatorsAsync();

        var current = await Reply(Get("/ten.txt", "Range: bytes=0-3", $"If-Range: {etag}"));
        var stale = await Reply(Get("/ten.txt", "Range: bytes=0-3", "If-Range: \"stale\""));

        Assert.Equal(206, current.Status);
        Assert.Equal(200, stale.Status);
        Assert.Equal("0123456789", stale.Body);
    }

    [Fact]
    public async Task LargeFile_RangeInTheMiddle_ReturnsExactlyThoseBytes()
    {
        var reply = await Reply(Get("/big.bin", "Range: bytes=70000-140000"));

        Assert.Equal(206, reply.Status);
        Assert.Equal(70001, reply.Body.Length);
        Assert.Equal(System.Text.Encoding.ASCII.GetString(Big, 70000, 70001), reply.Body);
    }

    [Fact]
    public async Task LargeFile_WithoutRange_IsComplete()
    {
        var reply = await Reply(Get("/big.bin"));

        Assert.Equal(200, reply.Status);
        Assert.Equal(Big.Length.ToString(), reply.Header("Content-Length"));
        Assert.Equal(System.Text.Encoding.ASCII.GetString(Big), reply.Body);
    }

    [Fact]
    public async Task ResumingADownload_ReassemblesTheFile()
    {
        var first = await Reply(Get("/big.bin", "Range: bytes=0-99999"));
        var rest = await Reply(Get("/big.bin", "Range: bytes=100000-"));

        Assert.Equal(System.Text.Encoding.ASCII.GetString(Big), first.Body + rest.Body);
    }

    [Fact]
    public async Task HeadWithRange_HasNoBody()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);
        await client.SendAsync("HEAD /ten.txt HTTP/1.1\r\nHost: x\r\nRange: bytes=2-5\r\n\r\n" + Get("/ten.txt"));

        var head = await client.ReadReplyAsync(headResponse: true);
        var next = await client.ReadReplyAsync();

        Assert.Equal(206, head!.Status);
        Assert.Equal("4", head.Header("Content-Length"));
        Assert.Equal("0123456789", next!.Body);
    }

    [Theory]
    [InlineData("Range: bytes=2-5", "206 Partial Content")]
    [InlineData("Range: bytes=50-60", "416 Range Not Satisfiable")]
    [InlineData("If-None-Match: *", "304 Not Modified")]
    public async Task StatusLines_UseTheStandardReasonPhrases(string header, string expected)
    {
        var reply = await Reply(Get("/ten.txt", header));

        Assert.StartsWith("HTTP/1.1 " + expected, reply.Head);
    }
}
