// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using HSB.Constants.TLS;
using Xunit;

namespace HSB.Tests;

/// <summary>A client that stops reading a response must not keep the handler (and the connection) forever.</summary>
public sealed class WriteTimeoutTests
{
    private const int Megabytes = 48; // far more than socket buffers and flow-control windows hold

    private static (TestServer Server, Task Finished) StartServer(Action<Configuration>? extra = null)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var megabyte = new string('x', 1024 * 1024);
        var server = TestServer.Start(config =>
        {
            config.Http.WriteTimeoutSeconds = 1;
            // Windows can take a whole blocking write into its buffers at once: the response then counts as sent, and the
            // connection is released by the idle timeout instead of the write timeout.
            config.Http.KeepAliveTimeoutSeconds = 5;
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
            config.Http.AllowCleartextHttp2 = true;
            config.Get("/sync", (Request req, Response res) =>
            {
                try { res.Send(new string('x', Megabytes * 1024 * 1024)); }
                finally { finished.TrySetResult(); }
            });
            config.Get("/async", async (Request req, Response res) =>
            {
                try
                {
                    await res.InitStream();
                    for (var i = 0; i < Megabytes; i++)
                    {
                        await res.AddStreamChunk(megabyte);
                    }

                    await res.EndStream();
                }
                finally { finished.TrySetResult(); }
            });
            extra?.Invoke(config);
        });
        return (server, finished.Task);
    }

    private static async Task<Socket> ConnectAsync(TestServer server, byte[] request)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveBufferSize = 4096 };
        await socket.ConnectAsync(IPAddress.Loopback, server.Port);
        await socket.SendAsync(request, SocketFlags.None);
        return socket;
    }

    private static async Task AssertReleased(Task finished, TestServer? server = null)
    {
        Assert.Same(finished, await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(20))));
        if (server == null)
        {
            return;
        }

        var waiting = Stopwatch.StartNew();
        while (server.Server.OpenConnections > 0 && waiting.Elapsed < TimeSpan.FromSeconds(20))
        {
            await Task.Delay(100);
        }

        Assert.Equal(0, server.Server.OpenConnections);
    }

    [Theory]
    [InlineData("/sync")]
    [InlineData("/async")]
    public async Task Http11_ClientThatNeverReads_IsDropped(string path)
    {
        var (server, finished) = StartServer();
        using var socket = await ConnectAsync(server, Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: x\r\n\r\n"));
        await AssertReleased(finished, server);
    }

    [Theory]
    [InlineData("/sync")]
    [InlineData("/async")]
    public async Task Http2_ClientThatNeverReads_IsDropped(string path)
    {
        var (server, finished) = StartServer();
        using var socket = await ConnectAsync(server, Http2Get(path, hugeWindow: true));
        await AssertReleased(finished, server);
    }

    [Fact]
    public async Task Http2_ClientThatGrantsNoWindow_HasItsStreamReset()
    {
        var (server, finished) = StartServer();
        using var socket = await ConnectAsync(server, Http2Get("/async", hugeWindow: false));
        _ = Task.Run(async () =>
        {
            // reads everything, so the connection is healthy, but never sends WINDOW_UPDATE
            var buffer = new byte[64 * 1024];
            try
            {
                while (await socket.ReceiveAsync(buffer, SocketFlags.None) > 0)
                {
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
            }
        });
        await AssertReleased(finished);
    }

    [Http3Fact]
    public async Task Http3_ClientThatNeverReads_HasItsStreamReset()
    {
        var sslPort = 0;
        var (server, finished) = StartServer(config =>
        {
            sslPort = TestServer.GetFreePort();
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http3;
            config.Ssl = new SslConfiguration
            {
                UseDebugCertificate = true,
                CheckCertificateRevocation = false,
                PortMode = SslPortMode.DualPort,
                SslPort = (ushort) sslPort
            };
        });
        using var client = new HttpClient(new SocketsHttpHandler
        {
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
        });
        var request = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, $"https://localhost:{sslPort}/async")
        {
            Version = HttpVersion.Version30, VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await AssertReleased(finished);
        GC.KeepAlive(server);
    }

    [Fact]
    public async Task SlowReader_ThatKeepsReading_GetsTheWholeResponse()
    {
        var (server, finished) = StartServer();
        using var socket = await ConnectAsync(server,
            Encoding.ASCII.GetBytes("GET /async HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        var buffer = new byte[256 * 1024];
        long total = 0;
        var pauses = 0;
        int read;
        while ((read = await socket.ReceiveAsync(buffer, SocketFlags.None)) > 0)
        {
            total += read;
            // several pauses, each shorter than the limit, adding up to more than it
            if (total > (pauses + 1) * 8L * 1024 * 1024)
            {
                pauses++;
                await Task.Delay(400);
            }
        }

        Assert.True(total > Megabytes * 1024L * 1024L, $"received {total} bytes");
        await finished;
    }

    /// <summary>The preface, SETTINGS and one GET on stream 1, optionally opening the flow-control windows fully.</summary>
    private static byte[] Http2Get(string path, bool hugeWindow)
    {
        var bytes = new MemoryStream();
        bytes.Write("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8);
        bytes.Write(Frame(4, 0, 0, hugeWindow ? [0, 4, 0x7f, 0xff, 0xff, 0xff] : []));
        if (hugeWindow)
        {
            bytes.Write(Frame(8, 0, 0, [0x7f, 0, 0, 0]));
        }

        // :method GET, :scheme http, :path and :authority as literals
        byte[] block = [0x82, 0x86, 0x04, (byte) path.Length, .. Encoding.ASCII.GetBytes(path), 0x01, 1, (byte) 'x'];
        bytes.Write(Frame(1, 5, 1, block));
        return bytes.ToArray();
    }

    private static byte[] Frame(byte type, byte flags, int stream, byte[] payload)
    {
        var frame = new byte[9 + payload.Length];
        frame[1] = (byte) (payload.Length >> 8);
        frame[2] = (byte) payload.Length;
        frame[3] = type;
        frame[4] = flags;
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(5), stream);
        payload.CopyTo(frame, 9);
        return frame;
    }
}
