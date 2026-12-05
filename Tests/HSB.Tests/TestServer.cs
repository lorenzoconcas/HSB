// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB;

namespace HSB.Tests;

/// <summary>Starts a real HSB server on a free local port, in-process, for black-box tests.</summary>
internal sealed class TestServer
{
    public int Port { get; }

    /// <summary>The server under test, for lifecycle tests (Stop, OpenConnections, ...).</summary>
    public Server Server { get; }

    /// <summary>The configuration the server was started with.</summary>
    public Configuration Config { get; }

    private TestServer(int port, Server server, Configuration config)
    {
        Port = port;
        Server = server;
        Config = config;
    }

    public static TestServer Start(Action<Configuration> configure)
    {
        // The free port is only free until another test (running in parallel) takes it: retry on a bind failure.
        for (var attempt = 1; ; attempt++)
        {
            var port = GetFreePort();
            var config = new Configuration { Port = (ushort)port };
            configure(config);

            var server = new Server(config);
            try
            {
                server.StartAsync().GetAwaiter().GetResult();
            }
            catch (SocketException) when (attempt < 5)
            {
                continue;
            }

            WaitUntilListening(port);
            return new TestServer(port, server, config);
        }
    }

    /// <summary>
    /// Sends raw bytes and returns the first response (head + body). The response is delimited the way a real
    /// client does it (Content-Length, chunked, or end of stream), so it works on persistent connections too.
    /// </summary>
    public async Task<string> SendRawAsync(string request, int timeoutMs = 5000)
    {
        using var client = await HttpTestClient.ConnectAsync(Port);
        await client.SendAsync(request);
        var reply = await client.ReadReplyAsync(timeoutMs);
        return reply?.Text ?? "";
    }

    public static async Task<string> ReadToEndAsync(NetworkStream stream, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var buffer = new byte[16 * 1024];
        var sb = new StringBuilder();
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cts.Token);
                if (read <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }
        }
        catch (OperationCanceledException)
        {
            sb.Append("[[client-timeout]]");
        }
        catch (IOException)
        {
            // connection reset by the server: whatever was read so far is the answer
        }

        return sb.ToString();
    }

    public static int StatusOf(string response)
    {
        if (!response.StartsWith("HTTP/", StringComparison.Ordinal)) return 0;
        var parts = response.Split(' ', 3);
        return parts.Length > 1 && int.TryParse(parts[1], out var code) ? code : 0;
    }

    /// <summary>A port that is free both for TCP and for UDP: HTTP/3 listens on the UDP port with the same number.</summary>
    public static int GetFreePort()
    {
        while (true)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try
            {
                using var udp = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp) { DualMode = true };
                udp.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
                return port;
            }
            catch (SocketException)
            {
                // taken on UDP: ask for another one
            }
            finally
            {
                listener.Stop();
            }
        }
    }

    private static void WaitUntilListening(int port)
    {
        for (var i = 0; i < 100; i++)
        {
            try
            {
                using var probe = new TcpClient();
                probe.Connect(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException)
            {
                Thread.Sleep(50);
            }
        }

        throw new InvalidOperationException($"Test server did not start on port {port}");
    }
}


internal sealed record HttpReply(int Status, string Head, string Body, IReadOnlyDictionary<string, string> Headers, bool TimedOut)
{
    /// <summary>The body exactly as received (binary-safe, for compressed or non-text responses).</summary>
    public byte[] BodyBytes { get; init; } = [];

    public string Text => Head + "\r\n\r\n" + Body + (TimedOut ? "[[client-timeout]]" : "");
    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
}

/// <summary>A tiny HTTP/1.1 client that can reuse one connection for several requests and reads replies by their framing.</summary>
internal sealed class HttpTestClient : IDisposable
{
    private readonly TcpClient tcp = new();
    private NetworkStream stream = null!;
    private readonly List<byte> buffer = [];

    public static async Task<HttpTestClient> ConnectAsync(int port)
    {
        var client = new HttpTestClient();
        await client.tcp.ConnectAsync(IPAddress.Loopback, port);
        client.stream = client.tcp.GetStream();
        return client;
    }

    public async Task SendAsync(string raw) => await stream.WriteAsync(Encoding.UTF8.GetBytes(raw));

    public async Task SendAsync(byte[] raw) => await stream.WriteAsync(raw);

    /// <summary>Reads one reply, or null if the connection ended before a single byte arrived.</summary>
    /// <param name="headResponse">The reply answers a HEAD request: its Content-Length describes a body that is not sent.</param>
    public async Task<HttpReply?> ReadReplyAsync(int timeoutMs = 5000, bool headResponse = false)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var timedOut = false;

        async Task<bool> FillAsync()
        {
            var chunk = new byte[16 * 1024];
            try
            {
                var read = await stream.ReadAsync(chunk, cts.Token);
                if (read <= 0) return false;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                return true;
            }
            catch (OperationCanceledException)
            {
                timedOut = true;
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        int headEnd;
        while ((headEnd = IndexOf("\r\n\r\n")) < 0)
        {
            if (!await FillAsync())
            {
                if (buffer.Count == 0 && !timedOut) return null;
                var partial = Encoding.UTF8.GetString(buffer.ToArray());
                buffer.Clear();
                return new HttpReply(TestServer.StatusOf(partial), partial, "", new Dictionary<string, string>(), timedOut);
            }
        }

        var head = Encoding.UTF8.GetString(buffer.GetRange(0, headEnd).ToArray());
        buffer.RemoveRange(0, headEnd + 4);

        var lines = head.Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var i = line.IndexOf(':');
            if (i > 0) headers[line[..i].Trim()] = line[(i + 1)..].Trim();
        }

        var status = TestServer.StatusOf(head);
        byte[] body;
        if (headResponse || status is >= 100 and < 200 or 204 or 304)
        {
            body = [];
        }
        else if (headers.TryGetValue("Transfer-Encoding", out var te) && te.Contains("chunked", StringComparison.OrdinalIgnoreCase))
        {
            var decoded = new List<byte>();
            while (true)
            {
                int lineEnd;
                while ((lineEnd = IndexOf("\r\n")) < 0) { if (!await FillAsync()) goto done; }
                var size = Convert.ToInt32(Encoding.ASCII.GetString(buffer.GetRange(0, lineEnd).ToArray()).Split(';')[0].Trim(), 16);
                buffer.RemoveRange(0, lineEnd + 2);
                while (buffer.Count < size + 2) { if (!await FillAsync()) goto done; }
                decoded.AddRange(buffer.GetRange(0, size));
                buffer.RemoveRange(0, size + 2);
                if (size == 0) { break; }
            }
            done:
            body = decoded.ToArray();
        }
        else if (headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var length))
        {
            while (buffer.Count < length) { if (!await FillAsync()) break; }
            var take = Math.Min(length, buffer.Count);
            body = buffer.GetRange(0, take).ToArray();
            buffer.RemoveRange(0, take);
        }
        else
        {
            while (await FillAsync()) { }
            body = buffer.ToArray();
            buffer.Clear();
        }

        return new HttpReply(status, head, Encoding.UTF8.GetString(body), headers, timedOut) { BodyBytes = body };
    }

    /// <summary>True when the server closes (or has closed) the connection within the given time.</summary>
    public async Task<bool> ServerClosesWithinAsync(int ms)
    {
        if (buffer.Count > 0) return false;
        using var cts = new CancellationTokenSource(ms);
        var one = new byte[1];
        try
        {
            return await stream.ReadAsync(one, cts.Token) == 0;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private int IndexOf(string marker)
    {
        var m = Encoding.ASCII.GetBytes(marker);
        for (var i = 0; i + m.Length <= buffer.Count; i++)
        {
            var match = true;
            for (var j = 0; j < m.Length; j++)
            {
                if (buffer[i + j] != m[j]) { match = false; break; }
            }

            if (match) return i;
        }

        return -1;
    }

    public void Dispose() => tcp.Dispose();
}
