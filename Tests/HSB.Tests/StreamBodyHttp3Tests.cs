// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Quic;
using System.Security.Cryptography;
using HSB.Routing;
using HSB.Constants.TLS;
using HSB.Http.Http3;
using HSB.Auth;
using Xunit;

namespace HSB.Tests;

public sealed class StreamBodyHttp3Tests
{
    private sealed class Probe
    {
        public readonly TaskCompletionSource Start = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static TestServer Start(Probe probe) => TestServer.Start(config =>
    {
        var sslPort = TestServer.GetFreePort();
        config.HideBranding = true;
        config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http3;
        config.Http.MaxBodySizeBytes = 200_000;
        config.Http.HeaderReadTimeoutSeconds = 2;
        config.Http.BodyReadTimeoutSeconds = 2;
        config.Ssl = new SslConfiguration
        {
            UseDebugCertificate = true,
            CheckCertificateRevocation = false,
            PortMode = SslPortMode.DualPort,
            SslPort = (ushort) sslPort
        };
        config.Post("/sum", [StreamBody(MaxBytes = 200_000_000)] async (Request req, Response res) =>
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
        config.Post("/ignore", [StreamBody(MaxBytes = 200_000_000)] (Request req, Response res) => res.Send("ignored", statusCode: 202));
        config.Post("/protected", [StreamBody] [RequireAuth] (Request req, Response res) => res.Send("never"));
        config.Post("/watched", [StreamBody(MaxBytes = 200_000_000)] async (Request req, Response res) =>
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
        config.Post("/held", [StreamBody(MaxBytes = 200_000_000)] async (Request req, Response res) =>
        {
            await probe.Release.Task;
            res.Send($"{await StreamBodyTests.CountAsync(req.BodyStream)}");
        });
    });

    private static HttpClient Client() => new(new SocketsHttpHandler
    {
        SslOptions = {RemoteCertificateValidationCallback = (_, _, _, _) => true},
        Expect100ContinueTimeout = TimeSpan.FromSeconds(30)
    });

    private static int PortOf(TestServer server) => server.Config.Ssl.SslPort;

    private static HttpRequestMessage Post(TestServer server, string path, HttpContent content) =>
        new(HttpMethod.Post, $"https://localhost:{PortOf(server)}{path}")
        {
            Content = content,
            Version = HttpVersion.Version30,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };

    [Http3Fact]
    public async Task ConcurrentUploads_ArriveIntact()
    {
        var server = Start(new Probe());
        using var client = Client();

        var uploads = Enumerable.Range(0, 6).Select(async _ =>
        {
            var data = RandomNumberGenerator.GetBytes(3_000_000);
            var response = await client.SendAsync(Post(server, "/sum", new ByteArrayContent(data)));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), await response.Content.ReadAsStringAsync());
        });

        await Task.WhenAll(uploads).WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Http3Fact]
    public async Task AnUnreadUpload_HoldsTheSenderBack()
    {
        var probe = new Probe();
        var server = Start(probe);
        using var client = Client();
        var content = new Counting(100_000_000);
        var response = client.SendAsync(Post(server, "/held", content));

        await Task.Delay(1500);
        Assert.InRange(content.Sent, 0, 50_000_000);

        probe.Release.SetResult();
        Assert.Equal("100000000", await (await response.WaitAsync(TimeSpan.FromSeconds(30))).Content.ReadAsStringAsync());
    }

    [Http3Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABodyOverTheLimit_Is413(bool declared)
    {
        var server = Start(new Probe());
        using var client = Client();
        HttpContent content = declared ? new ByteArrayContent(new byte[300_000]) : new Counting(300_000, declare: false);

        var response = await client.SendAsync(Post(server, "/small", content));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Http3Fact]
    public async Task ABodyOfUnknownLength_IsStreamed()
    {
        var server = Start(new Probe());
        using var client = Client();

        var response = await client.SendAsync(Post(server, "/small", new Counting(150_000, declare: false)));

        Assert.Equal("150000", await response.Content.ReadAsStringAsync());
    }

    [Http3Fact]
    public async Task AnUnreadBody_StillGetsTheResponse_AndTheConnectionStaysUsable()
    {
        var server = Start(new Probe());
        using var client = Client();

        for (var i = 0; i < 3; i++)
        {
            var response = await client.SendAsync(Post(server, "/ignore", new ByteArrayContent(new byte[2_000_000])));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        var sum = await client.SendAsync(Post(server, "/small", new ByteArrayContent(new byte[1000])));
        Assert.Equal("1000", await sum.Content.ReadAsStringAsync());
    }

    [Http3Fact]
    public async Task ExpectContinue_AndAuthenticationBeforeTheBody()
    {
        var server = Start(new Probe());
        using var client = Client();

        var accepted = Post(server, "/small", new ByteArrayContent(new byte[1000]));
        accepted.Headers.ExpectContinue = true;
        var response = await client.SendAsync(accepted).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("1000", await response.Content.ReadAsStringAsync());

        var refused = Post(server, "/protected", new ByteArrayContent(new byte[100_000]));
        refused.Headers.ExpectContinue = true;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(refused).WaitAsync(TimeSpan.FromSeconds(10))).StatusCode);
    }

    // ---- frame by frame --------------------------------------------------------------------------------

    private static byte[] Upload(string path, params (string, string)[] more) => RawH3Client.Headers(
        [(":method", "POST"), (":scheme", "https"), (":path", path), (":authority", "localhost"), .. more]);

    private static byte[] Data(int length) => Varint.Frame(Http3FrameType.Data, new byte[length]);

    [Http3Fact]
    public async Task AnAbortedStream_FailsTheHandlersRead()
    {
        var probe = new Probe();
        var server = Start(probe);
        await using var client = await RawH3Client.ConnectAsync(PortOf(server));
        var stream = await client.RequestAsync([.. Upload("/watched"), .. Data(100)], complete: false);
        await probe.Start.Task.WaitAsync(TimeSpan.FromSeconds(5));

        stream.Abort(QuicAbortDirection.Write, Http3Error.RequestCancelled);

        Assert.Contains("cut short", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Http3Fact]
    public async Task AStalledBody_TimesOut()
    {
        var probe = new Probe();
        var server = Start(probe);
        await using var client = await RawH3Client.ConnectAsync(PortOf(server));
        await using var stream = await client.RequestAsync(Upload("/watched"), complete: false); // kept alive until the end

        Assert.Equal("Body receive timeout", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(8)));

        // giving up on the request must not take the response with it
        using var deadline = new CancellationTokenSource(5000);
        var reader = new Http3StreamReader(stream);
        Assert.Equal(Http3FrameType.Headers, await reader.ReadVarintAsync(deadline.Token));
        var block = new byte[(int) (await reader.ReadVarintAsync(deadline.Token))!];
        await reader.ReadExactAsync(block, deadline.Token);
        Assert.Contains((":status", "408"), Qpack.Decode(block, 65536, 65536));
    }

    [Http3Theory]
    [InlineData("5")]
    [InlineData("50")]
    public async Task ABodyThatContradictsContentLength_IsAnError(string declared)
    {
        var probe = new Probe();
        var server = Start(probe);
        await using var client = await RawH3Client.ConnectAsync(PortOf(server));
        await client.RequestAsync([.. Upload("/watched", ("content-length", declared)), .. Data(10)]);

        Assert.Contains("Content-Length", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Http3Fact]
    public async Task TrailersEndAStreamedBody()
    {
        var probe = new Probe();
        var server = Start(probe);
        await using var client = await RawH3Client.ConnectAsync(PortOf(server));
        await client.RequestAsync([.. Upload("/watched"), .. Data(100), .. RawH3Client.Headers(("x-checksum", "1"))]);

        Assert.Equal("complete 100", await probe.Outcome.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class Counting(int length, bool declare = true) : HttpContent
    {
        private long sent;
        public long Sent => Interlocked.Read(ref sent);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var piece = new byte[16 * 1024];
            for (var left = length; left > 0; left -= Math.Min(left, piece.Length))
            {
                var size = Math.Min(left, piece.Length);
                await stream.WriteAsync(piece.AsMemory(0, size));
                Interlocked.Add(ref sent, size);
            }
        }

        protected override bool TryComputeLength(out long computed)
        {
            computed = length;
            return declare;
        }
    }
}

/// <summary>A theory that is skipped where .NET has no QUIC.</summary>
public sealed class Http3TheoryAttribute : TheoryAttribute
{
    public Http3TheoryAttribute()
    {
        if (!QuicListener.IsSupported)
        {
            Skip = "QUIC is not available on this platform";
        }
    }
}
