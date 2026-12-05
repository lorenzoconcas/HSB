// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Security.Cryptography;
using HSB.Routing;
using HSB.Auth;
using Xunit;

namespace HSB.Tests;

[Controller("/streamed")]
public class StreamedController
{
    [Post("/count")]
    [StreamBody]
    public async Task Count(Request req, Response res) => res.Send($"{await StreamBodyTests.CountAsync(req.BodyStream)}");
}

public sealed class StreamBodyTests
{
    internal static async Task<long> CountAsync(Stream body)
    {
        var buffer = new byte[8 * 1024];
        long total = 0;
        int read;
        while ((read = await body.ReadAsync(buffer)) > 0)
        {
            total += read;
        }

        return total;
    }

    private static readonly TaskCompletionSource<string> FirstPiece = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly TaskCompletionSource<string> TruncationSeen = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static TestServer Start() => TestServer.Start(config =>
    {
        config.HideBranding = true;
        config.Http.MaxBodySizeBytes = 2000;
        config.Credentials.AddBearerToken("uploader");

        config.Post("/count", [StreamBody(MaxBytes = 5_000_000)] async (Request req, Response res) =>
            res.Send($"{await CountAsync(req.BodyStream)}"));
        config.Post("/default-limit", [StreamBody] async (Request req, Response res) => res.Send($"{await CountAsync(req.BodyStream)}"));
        config.Post("/ignore", [StreamBody(MaxBytes = 5_000_000)] (Request req, Response res) => res.Send("ignored", statusCode: 202));
        config.Post("/protected", [StreamBody] [RequireAuth(AuthType.Bearer)] async (Request req, Response res) =>
            res.Send($"{await CountAsync(req.BodyStream)}"));
        config.Post("/buffered-access", [StreamBody] (Request req, Response res) =>
        {
            try
            {
                res.Send(req.Body);
            }
            catch (InvalidOperationException e)
            {
                res.Send(e.Message, statusCode: 500);
            }
        });
        config.Post("/live", [StreamBody] async (Request req, Response res) =>
        {
            var buffer = new byte[100];
            var read = await req.BodyStream.ReadAsync(buffer);
            FirstPiece.TrySetResult(System.Text.Encoding.ASCII.GetString(buffer, 0, read));
            res.Send($"{read + await CountAsync(req.BodyStream)}");
        });
        config.Post("/truncated", [StreamBody] async (Request req, Response res) =>
        {
            try
            {
                await CountAsync(req.BodyStream);
                TruncationSeen.TrySetResult("complete");
            }
            catch (IOException)
            {
                TruncationSeen.TrySetResult("IOException");
            }
        });
        config.Post("/view", (Request req, Response res) => res.Send(new StreamReader(req.BodyStream).ReadToEnd()));
    });

    private static string Head(string path, string headers) => $"POST {path} HTTP/1.1\r\nHost: x\r\n{headers}\r\n";

    [Theory]
    [InlineData("/count")]
    [InlineData("/streamed/count")]
    public async Task ABodyIsReadFromTheStream_AndTheConnectionIsReused(string path)
    {
        var server = Start();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        var body = new string('a', 900);

        // two requests in one write: the second one must be found right after the first body
        var one = Head(path, $"Content-Length: {body.Length}\r\n") + body;
        await client.SendAsync(one + one);

        for (var i = 0; i < 2; i++)
        {
            var reply = await client.ReadReplyAsync();
            Assert.Equal(200, reply!.Status);
            Assert.Equal("900", reply.Body);
        }
    }

    [Fact]
    public async Task ARouteLimit_AllowsBodiesLargerThanTheServerLimit()
    {
        var server = Start();
        using var client = new HttpClient();

        var response = await client.PostAsync($"http://127.0.0.1:{server.Port}/count", new ByteArrayContent(RandomNumberGenerator.GetBytes(3_000_000)));

        Assert.Equal("3000000", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/count", "Content-Length: 5000001\r\n", "")]
    [InlineData("/default-limit", "Content-Length: 2001\r\n", "")]
    [InlineData("/default-limit", "Transfer-Encoding: chunked\r\n", "7d1\r\n")]
    public async Task ABodyOverTheLimit_Is413(string path, string headers, string start)
    {
        var server = Start();
        var payload = start.Length > 0 ? start + new string('a', 2001) + "\r\n0\r\n\r\n" : "";

        var reply = await server.SendRawAsync(Head(path, headers) + payload);

        Assert.Equal(413, TestServer.StatusOf(reply));
    }

    [Fact]
    public async Task ChunkedBodies_AreStreamed_AndTheConnectionIsReused()
    {
        var server = Start();
        using var client = await HttpTestClient.ConnectAsync(server.Port);

        for (var i = 0; i < 2; i++)
        {
            await client.SendAsync(Head("/count", "Transfer-Encoding: chunked\r\n") + "5\r\nhello\r\n6\r\n world\r\n0\r\n\r\n");
            Assert.Equal("11", (await client.ReadReplyAsync())!.Body);
        }
    }

    [Fact]
    public async Task TheHandlerSeesTheStartOfABody_BeforeTheEndIsSent()
    {
        var server = Start();
        using var client = await HttpTestClient.ConnectAsync(server.Port);

        await client.SendAsync(Head("/live", "Content-Length: 10\r\n") + "first");
        Assert.Equal("first", await FirstPiece.Task.WaitAsync(TimeSpan.FromSeconds(5)));

        await client.SendAsync("-last");
        Assert.Equal("10", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task ContinueIsSentOnlyWhenTheHandlerReads()
    {
        var server = Start();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync(Head("/protected", "Authorization: Bearer uploader\r\nExpect: 100-continue\r\nContent-Length: 4\r\n"));

        Assert.Equal(100, (await client.ReadReplyAsync())!.Status);
        await client.SendAsync("data");
        Assert.Equal("4", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task AnUploadCanBeRefused_BeforeItIsSent()
    {
        var server = Start();

        var reply = await server.SendRawAsync(Head("/protected", "Expect: 100-continue\r\nContent-Length: 900\r\n"));

        Assert.Equal(401, TestServer.StatusOf(reply));
        Assert.DoesNotContain("100 Continue", reply);
        Assert.Contains("Connection: Close", reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnUnreadBody_StillLetsTheResponseArrive_ThenTheConnectionCloses()
    {
        var server = Start();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync(Head("/ignore", "Content-Length: 600000\r\n"));
        await client.SendAsync(new byte[600_000]);

        var reply = await client.ReadReplyAsync();

        Assert.Equal(202, reply!.Status);
        Assert.Equal("ignored", reply.Body);
        Assert.Equal("close", reply.Header("Connection"), ignoreCase: true);
        Assert.Null(await client.ReadReplyAsync(3000));
    }

    [Fact]
    public async Task ATruncatedBody_IsAnErrorForTheHandler_NotAShortBody()
    {
        var server = Start();
        using (var client = await HttpTestClient.ConnectAsync(server.Port))
        {
            await client.SendAsync(Head("/truncated", "Content-Length: 100\r\n") + "only this");
        }

        Assert.Equal("IOException", await TruncationSeen.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Body_IsNotAvailableOnAStreamedRoute_AndBodyStreamWorksOnAnOrdinaryOne()
    {
        var server = Start();

        var streamed = await server.SendRawAsync(Head("/buffered-access", "Content-Length: 2\r\n") + "hi");
        Assert.Contains("BodyStream", streamed);

        var buffered = await server.SendRawAsync(Head("/view", "Content-Length: 2\r\n") + "hi");
        Assert.EndsWith("hi", buffered);
    }

    [Fact]
    public async Task AMultipartBody_ArrivesRaw()
    {
        var server = Start();
        const string body = "--b\r\nContent-Disposition: form-data; name=\"a\"\r\n\r\n1\r\n--b--\r\n";

        var reply = await server.SendRawAsync(Head("/count", $"Content-Type: multipart/form-data; boundary=b\r\nContent-Length: {body.Length}\r\n") + body);

        Assert.EndsWith($"\r\n\r\n{body.Length}", reply);
    }

    [Fact]
    public async Task OnHttp2_TheSameRouteWorks()
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
            config.Http.AllowCleartextHttp2 = true;
            config.Post("/count", [StreamBody] async (Request req, Response res) => res.Send($"{await CountAsync(req.BodyStream)}"));
        });
        using var client = new HttpClient();

        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{server.Port}/count")
        {
            Content = new ByteArrayContent(new byte[200_000]),
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact
        });

        Assert.Equal("200000", await response.Content.ReadAsStringAsync());
    }
}
