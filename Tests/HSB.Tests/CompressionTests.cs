// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace HSB.Tests;

public sealed class CompressionTests
{
    private static readonly string Big = string.Concat(Enumerable.Range(0, 400).Select(i => $"{{\"id\":{i},\"name\":\"item-{i}\"}},"));

    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "compress-" + Guid.NewGuid().ToString("N"));

    private static void Routes(Configuration config)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "app.js"), string.Concat(Enumerable.Repeat("function hello() { return 'world'; }\n", 200)));
        File.WriteAllText(Path.Combine(Root, "tiny.js"), "x=1");
        File.WriteAllBytes(Path.Combine(Root, "pic.png"), new byte[4000]);
        config.StaticFolderPath = Root;
        config.Get("/big", (Request req, Response res) => res.Send(Big, "application/json"));
        config.Get("/small", (Request req, Response res) => res.Send("tiny", "text/plain"));
        config.Get("/image", (Request req, Response res) => res.SendFile(new byte[4000], "image/png"));
        config.Get("/stream", async (Request req, Response res) =>
        {
            await res.InitStream("text/plain");
            await res.AddStreamChunk(Big);
            await res.EndStream();
        });
    }

    private static readonly TestServer Off = TestServer.Start(Routes);

    private static readonly TestServer On = TestServer.Start(config =>
    {
        Routes(config);
        config.Compression.Enabled = true;
    });

    private static async Task<HttpReply> Reply(TestServer server, string path, string? acceptEncoding, params string[] extra)
    {
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        var headers = (acceptEncoding == null ? "" : $"Accept-Encoding: {acceptEncoding}\r\n") + string.Concat(extra.Select(h => h + "\r\n"));
        await client.SendAsync($"GET {path} HTTP/1.1\r\nHost: x\r\n{headers}\r\n");
        return (await client.ReadReplyAsync())!;
    }

    private static string Decode(HttpReply reply)
    {
        using var input = new MemoryStream(reply.BodyBytes);
        using Stream decoder = reply.Header("Content-Encoding") switch
        {
            "gzip" => new GZipStream(input, CompressionMode.Decompress),
            "br" => new BrotliStream(input, CompressionMode.Decompress),
            _ => throw new InvalidOperationException("not compressed")
        };
        using var output = new MemoryStream();
        decoder.CopyTo(output);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    [Fact]
    public async Task Disabled_ByDefault()
    {
        var reply = await Reply(Off, "/big", "gzip, br");

        Assert.Null(reply.Header("Content-Encoding"));
        Assert.Equal(Big, reply.Body);
    }

    [Theory]
    [InlineData("gzip", "gzip")]
    [InlineData("br", "br")]
    [InlineData("gzip, br", "br")]
    [InlineData("gzip;q=1.0, br;q=0.5", "gzip")]
    [InlineData("br;q=0, gzip", "gzip")]
    [InlineData("*", "br")]
    [InlineData("deflate, GZIP", "gzip")]
    public async Task Negotiation_PicksTheBestAcceptedCoding(string acceptEncoding, string expected)
    {
        var reply = await Reply(On, "/big", acceptEncoding);

        Assert.Equal(expected, reply.Header("Content-Encoding"));
        Assert.Equal("Accept-Encoding", reply.Header("Vary"));
        Assert.Equal(reply.BodyBytes.Length.ToString(), reply.Header("Content-Length"));
        Assert.True(reply.BodyBytes.Length < Big.Length / 3, "the body was not really compressed");
        Assert.Equal(Big, Decode(reply));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("identity")]
    [InlineData("deflate")]
    [InlineData("gzip;q=0, br;q=0")]
    [InlineData("*;q=0")]
    public async Task ClientsThatDoNotAcceptACoding_GetThePlainBody_ButStillVary(string? acceptEncoding)
    {
        var reply = await Reply(On, "/big", acceptEncoding);

        Assert.Null(reply.Header("Content-Encoding"));
        Assert.Equal("Accept-Encoding", reply.Header("Vary"));
        Assert.Equal(Big, reply.Body);
    }

    [Fact]
    public async Task SmallBodies_AndOtherMediaTypes_AreLeftAlone()
    {
        var small = await Reply(On, "/small", "gzip");
        var image = await Reply(On, "/image", "gzip");

        Assert.Null(small.Header("Content-Encoding"));
        Assert.Equal("tiny", small.Body);
        Assert.Null(image.Header("Content-Encoding"));
        Assert.Equal(4000, image.BodyBytes.Length);
    }

    [Fact]
    public async Task StreamingResponses_AreNeverCompressed()
    {
        var reply = await Reply(On, "/stream", "gzip");

        Assert.Null(reply.Header("Content-Encoding"));
        Assert.Equal(Big, reply.Body);
    }

    [Fact]
    public async Task CompressedResponses_KeepThePersistentConnectionInSync()
    {
        using var client = await HttpTestClient.ConnectAsync(On.Port);
        var request = "GET /big HTTP/1.1\r\nHost: x\r\nAccept-Encoding: gzip\r\n\r\n";

        await client.SendAsync(request + request + "GET /small HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(Big, Decode((await client.ReadReplyAsync())!));
        Assert.Equal(Big, Decode((await client.ReadReplyAsync())!));
        Assert.Equal("tiny", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task Head_DeclaresTheCompressedLength_WithoutABody()
    {
        using var client = await HttpTestClient.ConnectAsync(On.Port);
        await client.SendAsync("HEAD /big HTTP/1.1\r\nHost: x\r\nAccept-Encoding: gzip\r\n\r\nGET /small HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);
        var get = await Reply(On, "/big", "gzip");

        Assert.Equal("gzip", head!.Header("Content-Encoding"));
        Assert.Equal(get.Header("Content-Length"), head.Header("Content-Length"));
        Assert.Equal("tiny", (await client.ReadReplyAsync())!.Body);
    }

    // ---- static files ---------------------------------------------------------------------------

    [Fact]
    public async Task StaticTextFile_IsCompressed_WithAValidatorPerCoding()
    {
        var gzip = await Reply(On, "/app.js", "gzip");
        var brotli = await Reply(On, "/app.js", "br");
        var plain = await Reply(On, "/app.js", null);

        Assert.Equal("gzip", gzip.Header("Content-Encoding"));
        Assert.Equal("br", brotli.Header("Content-Encoding"));
        Assert.Null(plain.Header("Content-Encoding"));
        Assert.EndsWith("-gzip\"", gzip.Header("ETag"));
        Assert.EndsWith("-br\"", brotli.Header("ETag"));
        Assert.NotEqual(gzip.Header("ETag"), plain.Header("ETag"));
        Assert.Equal(plain.Body, Decode(gzip));
    }

    [Fact]
    public async Task StaticCompressedFile_AnswersConditionalRequests()
    {
        var first = await Reply(On, "/app.js", "gzip");

        var again = await Reply(On, "/app.js", "gzip", $"If-None-Match: {first.Header("ETag")}");

        Assert.Equal(304, again.Status);
        Assert.Equal("Accept-Encoding", again.Header("Vary"));
    }

    [Fact]
    public async Task RangeRequests_AreServedUncompressed()
    {
        var reply = await Reply(On, "/app.js", "gzip", "Range: bytes=0-9");

        Assert.Equal(206, reply.Status);
        Assert.Null(reply.Header("Content-Encoding"));
        Assert.Equal("function h", reply.Body);
    }

    [Fact]
    public async Task TinyAndBinaryStaticFiles_AreNotCompressed()
    {
        Assert.Null((await Reply(On, "/tiny.js", "gzip")).Header("Content-Encoding"));
        Assert.Null((await Reply(On, "/pic.png", "gzip")).Header("Content-Encoding"));
    }
}
