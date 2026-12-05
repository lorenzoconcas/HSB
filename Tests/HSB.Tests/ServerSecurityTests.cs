// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace HSB.Tests;

/// <summary>
/// Black-box security regressions against a real server: static-file path traversal,
/// strict request-head parsing, chunked-body limits, header deadline and connection cap.
/// </summary>
public sealed class ServerSecurityTests : IDisposable
{
    private const string SecretMarker = "TOP-SECRET-OUTSIDE-STATIC-ROOT";

    private readonly string sandbox;
    private readonly TestServer server;

    public ServerSecurityTests()
    {
        sandbox = Path.Combine(Path.GetTempPath(), "hsb-tests-" + Guid.NewGuid().ToString("N"));
        var www = Path.Combine(sandbox, "www");
        Directory.CreateDirectory(www);
        File.WriteAllText(Path.Combine(www, "hello.txt"), "hello-public");
        File.WriteAllText(Path.Combine(sandbox, "secret.txt"), SecretMarker);

        server = TestServer.Start(config =>
        {
            config.StaticFolderPath = www;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
            config.Post("/echo", (Request req, Response res) => res.Send(req.Body));
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(sandbox, true); } catch { /* best effort */ }
    }

    // ---- static files / path traversal ------------------------------------------------------

    [Fact]
    public async Task StaticFile_InsideRoot_IsServed()
    {
        var response = await server.SendRawAsync("GET /hello.txt HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("hello-public", response);
    }

    [Theory]
    [InlineData("/../secret.txt")]
    [InlineData("/a/../../secret.txt")]
    [InlineData("/..%2fsecret.txt")]
    [InlineData("/%2e%2e/secret.txt")]
    [InlineData("/%2E%2E%2Fsecret.txt")]
    [InlineData("/..\\secret.txt")]
    [InlineData("/..%5csecret.txt")]
    [InlineData("/./../secret.txt")]
    public async Task StaticFile_Traversal_NeverLeaksFilesOutsideRoot(string target)
    {
        var response = await server.SendRawAsync($"GET {target} HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.DoesNotContain(SecretMarker, response);
        Assert.NotEqual(200, TestServer.StatusOf(response));
    }

    [Theory]
    [InlineData("/../etc/passwd", true)]
    [InlineData("/a/../b", true)]
    [InlineData("\\..\\x", true)]
    [InlineData("/%2e%2e/x", true)]
    [InlineData("/ok/file..txt", false)]
    [InlineData("/ok/..hidden/file", false)]
    [InlineData("/", false)]
    public void IsUnsafePath_DetectsParentSegmentsOnly(string path, bool expected)
    {
        Assert.Equal(expected, Utils.PathUtils.IsUnsafePath(path));
    }

    [Fact]
    public void TryResolveUnderRoot_RejectsSiblingFolderWithSamePrefix()
    {
        var root = Path.Combine(sandbox, "www");
        Directory.CreateDirectory(Path.Combine(sandbox, "www-evil"));
        Assert.False(Utils.PathUtils.TryResolveUnderRoot(root, "/../www-evil/x.txt", out _));
        Assert.True(Utils.PathUtils.TryResolveUnderRoot(root, "/hello.txt", out var resolved));
        Assert.Equal(Path.Combine(root, "hello.txt"), resolved);
    }

    // ---- request head parsing ---------------------------------------------------------------

    [Fact]
    public async Task ValidRequest_StillWorks()
    {
        var response = await server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("pong", response);
    }

    [Fact]
    public async Task Http10_WithoutHost_IsAccepted()
    {
        var response = await server.SendRawAsync("GET /ping HTTP/1.0\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task Http11_WithoutHost_IsRejected()
    {
        var response = await server.SendRawAsync("GET /ping HTTP/1.1\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task UnknownHttpVersion_IsRejectedWith505()
    {
        var response = await server.SendRawAsync("GET /ping FOO/9.9\r\nHost: x\r\n\r\n");
        Assert.Equal(505, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task WhitespaceBeforeColon_IsRejected()
    {
        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding : chunked\r\n\r\n0\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ObsoleteLineFolding_IsRejected()
    {
        var response = await server.SendRawAsync(
            "GET /ping HTTP/1.1\r\nHost: x\r\nX-A: b\r\n  X-B: c\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task BareLineFeedInHeaders_IsRejected()
    {
        var response = await server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\nX-A: b\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Theory]
    [InlineData("+5")]
    [InlineData("-1")]
    [InlineData("5 5")]
    [InlineData("0x5")]
    [InlineData("")]
    public async Task InvalidContentLength_IsRejected(string value)
    {
        var response = await server.SendRawAsync(
            $"POST /echo HTTP/1.1\r\nHost: x\r\nContent-Length: {value}\r\n\r\nhello");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Theory]
    [InlineData("chunked, gzip")]
    [InlineData("gzip, chunked")]
    [InlineData("gzip")]
    [InlineData("xchunked")]
    public async Task UnsupportedTransferEncoding_IsRejectedWith501(string value)
    {
        var response = await server.SendRawAsync(
            $"POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: {value}\r\n\r\n0\r\n\r\n");
        Assert.Equal(501, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ChunkedPlusContentLength_IsRejected()
    {
        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\nContent-Length: 5\r\n\r\n0\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ChunkedBody_IsDecoded()
    {
        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n5\r\nhello\r\n6\r\n world\r\n0\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("hello world", response);
    }

    // ---- chunked limits ---------------------------------------------------------------------

    [Fact]
    public async Task ChunkSizeLine_TooLong_IsRejected()
    {
        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n" +
            new string('a', 20_000) + "\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ChunkedTrailers_TooMany_AreRejected()
    {
        var trailers = new StringBuilder();
        for (var i = 0; i < 500; i++) trailers.Append("X-T: v\r\n");

        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n" + trailers + "\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ChunkedBody_BlankLineWhereSizeIsExpected_IsRejected()
    {
        var response = await server.SendRawAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n\r\n\r\n\r\n5\r\nhello\r\n0\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    // ---- slow clients and connection cap ----------------------------------------------------

    [Fact]
    public async Task TricklingHeaders_AreCutOffByTotalDeadline()
    {
        var slow = TestServer.Start(config =>
        {
            config.Http.HeaderReadTimeoutSeconds = 1;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, slow.Port);
        var stream = client.GetStream();

        var started = DateTime.UtcNow;
        var payload = Encoding.ASCII.GetBytes("GET /ping HTTP/1.1\r\nHost: x\r\nX-Slow: " + new string('a', 200));
        var closed = false;

        // One byte every 300 ms: each single read stays well below a per-read timeout of 1 s,
        // so only a total deadline can end this.
        for (var i = 0; i < payload.Length && DateTime.UtcNow - started < TimeSpan.FromSeconds(8); i++)
        {
            try
            {
                await stream.WriteAsync(payload.AsMemory(i, 1));
                await Task.Delay(300);
                if (client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0)
                {
                    closed = true;
                    break;
                }

                if (client.Client.Available > 0)
                {
                    closed = true; // server answered (408) before the headers were complete
                    break;
                }
            }
            catch (IOException)
            {
                closed = true;
                break;
            }
        }

        Assert.True(closed, "server kept a trickling client connected past the header deadline");
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task ConnectionCap_DropsConnectionsOverTheLimit()
    {
        var capped = TestServer.Start(config =>
        {
            config.Http.MaxConcurrentConnections = 2;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        // The probe TestServer used to see that the server listens may still hold one of the two slots. Connections are
        // accepted in order, so once a request is answered the probe has been accepted: then wait for it to be released.
        using var first = await HttpTestClient.ConnectAsync(capped.Port);
        await first.SendAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, (await first.ReadReplyAsync())!.Status);
        await WaitForConnections(1);

        using var second = new TcpClient();
        await second.ConnectAsync(IPAddress.Loopback, capped.Port);
        await WaitForConnections(2);

        using var third = new TcpClient();
        await third.ConnectAsync(IPAddress.Loopback, capped.Port);
        var thirdStream = third.GetStream();

        using var cts = new CancellationTokenSource(3000);
        var read = 0;
        try
        {
            read = await thirdStream.ReadAsync(new byte[16], cts.Token);
        }
        catch (IOException)
        {
            read = 0; // reset also counts as dropped
        }

        Assert.Equal(0, read);

        // polled: a loaded CI machine can take longer than any fixed delay
        async Task WaitForConnections(int expected)
        {
            for (var i = 0; i < 100 && capped.Server.OpenConnections != expected; i++)
            {
                await Task.Delay(50);
            }

            Assert.Equal(expected, capped.Server.OpenConnections);
        }
    }
}
