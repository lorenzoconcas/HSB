// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using HSB.Routing;
using HSB.Constants.TLS;
using HSB.Http.Http2;
using HSB.Auth;
using Xunit;

namespace HSB.Tests;

public sealed class StreamBodyHttp2Tests
{
    private sealed class Probe
    {
        public readonly TaskCompletionSource Start = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static TestServer Start(Probe probe, Action<Configuration>? extra = null) => TestServer.Start(config =>
    {
        config.HideBranding = true;
        config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
        config.Http.AllowCleartextHttp2 = true;
        config.Http.MaxBodySizeBytes = 200_000;
        config.Http.HeaderReadTimeoutSeconds = 2;
        config.Http.BodyReadTimeoutSeconds = 2;
        config.Post("/sum", [StreamBody(MaxBytes = 100_000_000)] async (Request req, Response res) =>
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[7000];
            int read;
            while ((read = await req.BodyStream.ReadAsync(buffer)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }

            res.Send(Convert.ToHexString(hash.GetHashAndReset()));
        });
        config.Post("/small", [StreamBody] async (Request req, Response res) => res.Send($"{await StreamBodyTests.CountAsync(req.BodyStream)}"));
        config.Post("/ignore", [StreamBody(MaxBytes = 100_000_000)] (Request req, Response res) => res.Send("ignored", statusCode: 202));
        config.Post("/protected", [StreamBody] [RequireAuth] (Request req, Response res) => res.Send("never"));
        config.Post("/watched", [StreamBody(MaxBytes = 100_000_000)] async (Request req, Response res) =>
        {
            probe.Start.TrySetResult();
            try
            {
                var total = await StreamBodyTests.CountAsync(req.BodyStream);
                probe.Outcome.TrySetResult($"complete {total}");
                res.Send($"{total}");
            }
            catch (IOException e)
            {
                probe.Outcome.TrySetResult(e.Message);
                throw;
            }
        });
        config.Post("/held", [StreamBody(MaxBytes = 100_000_000)] async (Request req, Response res) =>
        {
            await probe.Release.Task;
            res.Send($"{await StreamBodyTests.CountAsync(req.BodyStream)}");
        });
        config.Get("/hello", (Request req, Response res) => res.Send("hello"));
        extra?.Invoke(config);
    });

    private static HttpRequestMessage Post(TestServer server, string path, HttpContent content) =>
        new(HttpMethod.Post, $"http://127.0.0.1:{server.Port}{path}")
        {
            Content = content,
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };

    [Theory]
    [InlineData(65535, 65535)]
    [InlineData(1024 * 1024, 4 * 1024 * 1024)]
    public async Task ConcurrentUploads_LargerThanEveryWindow_ArriveIntact(int streamWindow, int connectionWindow)
    {
        var server = Start(new Probe(), c =>
        {
            c.Http.Http2.InitialStreamWindowSizeBytes = streamWindow;
            c.Http.Http2.ConnectionWindowSizeBytes = connectionWindow;
        });
        using var client = new HttpClient();

        var uploads = Enumerable.Range(0, 6).Select(async _ =>
        {
            var data = RandomNumberGenerator.GetBytes(3_000_000);
            var response = await client.SendAsync(Post(server, "/sum", new ByteArrayContent(data)));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), await response.Content.ReadAsStringAsync());
        });

        await Task.WhenAll(uploads).WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ABodyOfUnknownLength_IsStreamed()
    {
        var server = Start(new Probe());
        using var client = new HttpClient();

        var response = await client.SendAsync(Post(server, "/small", new StreamContent(new Unsized(new byte[150_000]))));

        Assert.Equal("150000", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABodyOverTheLimit_Is413(bool declared)
    {
        var server = Start(new Probe());
        using var client = new HttpClient();
        HttpContent content = declared ? new ByteArrayContent(new byte[300_000]) : new StreamContent(new Unsized(new byte[300_000]));

        var response = await client.SendAsync(Post(server, "/small", content));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task AnUnreadBody_StillGetsTheResponse_AndTheConnectionStaysUsable()
    {
        var server = Start(new Probe(), c => c.Http.Http2.ConnectionWindowSizeBytes = 65535);
        using var client = new HttpClient();

        for (var i = 0; i < 5; i++)
        {
            var response = await client.SendAsync(Post(server, "/ignore", new ByteArrayContent(new byte[500_000])));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        // the connection window was given back: a body that has to cross it still gets through
        var data = new byte[500_000];
        var sum = await client.SendAsync(Post(server, "/sum", new ByteArrayContent(data))).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), await sum.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ExpectContinue_IsAnsweredWhenTheHandlerReads()
    {
        var server = Start(new Probe());
        using var client = new HttpClient(new SocketsHttpHandler {Expect100ContinueTimeout = TimeSpan.FromSeconds(30)});
        var request = Post(server, "/small", new ByteArrayContent(new byte[1000]));
        request.Headers.ExpectContinue = true;

        var response = await client.SendAsync(request).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("1000", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AuthenticationRunsBeforeTheBodyIsSent()
    {
        var server = Start(new Probe());
        using var client = new HttpClient(new SocketsHttpHandler {Expect100ContinueTimeout = TimeSpan.FromSeconds(30)});
        var request = Post(server, "/protected", new ByteArrayContent(new byte[100_000]));
        request.Headers.ExpectContinue = true;

        var response = await client.SendAsync(request).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---- frame by frame --------------------------------------------------------------------------------

    private static byte[] Upload(string path) =>
        RawH2Client.Block((":method", "POST"), (":scheme", "http"), (":path", path), (":authority", "localhost"));

    [Fact]
    public async Task CreditIsReturnedOnlyAsTheHandlerReads()
    {
        var probe = new Probe();
        var server = Start(probe, c => c.Http.Http2.InitialStreamWindowSizeBytes = 65535);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload("/held"), endStream: false);
        for (var sent = 0; sent < 65535; sent += 13107)
        {
            await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[13107]);
        }

        // nothing was read yet: no credit for the stream
        while (await client.ReadAsync(700) is { } frame)
        {
            Assert.False(frame.Type == Http2FrameType.WindowUpdate && frame.StreamId == 1, "credit returned before the body was read");
        }

        probe.Release.SetResult();
        long credit = 0;
        while (credit < 32767)
        {
            var update = await client.ReadUntilAsync(Http2FrameType.WindowUpdate);
            Assert.NotNull(update);
            if (update.Value.StreamId == 1) credit += BinaryPrimitives.ReadUInt32BigEndian(update.Value.Payload);
        }
    }

    [Fact]
    public async Task SendingBeyondTheWindow_ResetsTheStream()
    {
        var server = Start(new Probe(), c => c.Http.Http2.InitialStreamWindowSizeBytes = 65535);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload("/held"), endStream: false);
        for (var i = 0; i < 6; i++)
        {
            await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[13107]);
        }

        var reset = await client.ReadUntilAsync(Http2FrameType.RstStream);

        Assert.Equal(Http2Error.FlowControlError, RawH2Client.ResetOf(reset!.Value));
    }

    [Fact]
    public async Task AResetStream_FailsTheHandlersRead()
    {
        var probe = new Probe();
        var server = Start(probe);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload("/watched"), endStream: false);
        await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[100]);
        await probe.Start.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await client.SendAsync(Http2FrameType.RstStream, 0, 1, [0, 0, 0, 8]);

        Assert.Contains("cut short", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task ADroppedConnection_FailsTheHandlersRead()
    {
        var probe = new Probe();
        var server = Start(probe);
        using (var client = await RawH2Client.ConnectAsync(server.Port))
        {
            await client.SendHeadersAsync(1, Upload("/watched"), endStream: false);
            await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[100]);
            await probe.Start.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Contains("cut short", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task AStalledBody_TimesOut()
    {
        var probe = new Probe();
        var server = Start(probe);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload("/watched"), endStream: false);

        Assert.Equal("Body receive timeout", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(8)));
        var headers = await client.ReadUntilAsync(Http2FrameType.Headers);
        Assert.Equal("408", new HpackDecoder(4096, 65536, 65536).Decode(headers!.Value.Payload).Single(h => h.Name == ":status").Value);
    }

    [Fact]
    public async Task TrailersEndAStreamedBody()
    {
        var probe = new Probe();
        var server = Start(probe);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload("/watched"), endStream: false);
        await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[100]);
        await client.SendHeadersAsync(1, RawH2Client.Block(("x-checksum", "1")));

        Assert.Equal("complete 100", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData("/ignore")]
    [InlineData("/small")]
    public async Task TrailersSentAfterAnEarlyAnswer_AreIgnored(string path)
    {
        var server = Start(new Probe());
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, Upload(path), endStream: false);
        if (path == "/small")
        {
            // past the limit: the server answers 413 while the request is still open
            for (var i = 0; i < 20; i++)
            {
                await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[13107]);
            }
        }

        Assert.NotNull(await client.ReadUntilAsync(Http2FrameType.RstStream));
        await client.SendHeadersAsync(1, RawH2Client.Block(("x-checksum", "1")));
        await client.SendHeadersAsync(3, RawH2Client.GetRequest());

        Http2Frame? answer;
        do
        {
            answer = await client.ReadAsync();
            Assert.NotNull(answer);
            Assert.NotEqual(Http2FrameType.GoAway, answer.Value.Type);
        } while (answer.Value.StreamId != 3);
    }

    private sealed class Unsized(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
