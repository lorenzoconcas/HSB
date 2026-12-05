// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using HSB.Components;
using HSB.Http;
using HSB.Http.Http2;

namespace HSB;

// HTTP/2: detection (ALPN or the cleartext preface) and the bridge between a stream and the request pipeline.
public partial class Server
{
    private bool Http2Enabled => (_config.Http.Versions & HttpVersions.Http2) != 0;

    /// <summary>Serves the connection with HTTP/2 when it negotiated or announced it; false means "use HTTP/1.1".</summary>
    private async Task<bool> TryServeHttp2Async(PushbackTransportConnection transport, Socket socket, SslStream? sslStream,
        bool sslMode)
    {
        if (!Http2Enabled)
        {
            return false;
        }

        var prefaceConsumed = false;
        if (sslStream != null)
        {
            if (sslStream.NegotiatedApplicationProtocol != SslApplicationProtocol.Http2)
            {
                return false;
            }
        }
        else if (_config.Http.AllowCleartextHttp2)
        {
            switch (await DetectCleartextHttp2Async(transport))
            {
                case null: return true; // the client went away
                case false: return false;
                default: prefaceConsumed = true; break;
            }
        }
        else
        {
            return false;
        }

        var connection = new Http2Connection(transport, _config.Http,
            (request, responseTransport) => ServeMultiplexedRequestAsync(request, responseTransport, socket, socket.RemoteEndPoint, sslMode),
            _shutdown.Token, prefaceConsumed, StreamedBodyLimit);
        await connection.RunAsync();
        return true;
    }

    /// <summary>Looks at the first bytes of a cleartext connection: true = HTTP/2 preface (consumed), false = something else (given back).</summary>
    private async Task<bool?> DetectCleartextHttp2Async(PushbackTransportConnection transport)
    {
        var preface = Http2FrameIO.ClientPreface;
        var buffer = new byte[preface.Length];
        var read = 0;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(_config.Http.HeaderReadTimeoutSeconds));
        try
        {
            while (read < buffer.Length)
            {
                var n = await transport.ReadAsync(buffer.AsMemory(read), timeout.Token);
                if (n <= 0)
                {
                    return null;
                }

                read += n;
                if (!buffer.AsSpan(0, read).SequenceEqual(preface.AsSpan(0, read)))
                {
                    transport.Unread(buffer[..read]);
                    return false;
                }
            }

            return true;
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>Runs one request received on an HTTP/2 or HTTP/3 stream through the same pipeline as HTTP/1.1.</summary>
    internal async Task ServeMultiplexedRequestAsync(Http2Request h2, StreamResponseTransport responseTransport, Socket? socket,
        EndPoint? remoteEndPoint, bool sslMode)
    {
        using var requestTransport = new SyntheticRequestTransport(socket, remoteEndPoint, BuildHttp11Request(h2), responseTransport)
            {LiveBody = h2.LiveBody};
        RequestEnvelope? envelope = null;
        Request? req = null;
        try
        {
            envelope = await ReadRequestEnvelopeAsync(requestTransport);
            if (envelope == null)
            {
                return;
            }

            req = new Request(
                envelope.HeaderBytes,
                envelope.BodyBytes,
                envelope.BodyTempFilePath,
                socket,
                _config,
                sslMode,
                envelope.MultipartFormData,
                remoteEndPoint,
                envelope.StreamedBody);
            // framing is declared by the response itself; the transport turns it into HTTP/2 frames
            Response res = new(responseTransport, req, _config) { KeepAlive = true };

            foreach (var cookie in req.ResponseCookies)
            {
                res.AddCookie(cookie.ToString());
            }

            req.Reply = res;

            if (!req.IsValidRequest)
            {
                new Error(res, _config, req.InvalidReason, req.InvalidStatusCode).Throw();
                return;
            }

            await ProcessRequestAsync(req, res);
        }
        finally
        {
            req?.Dispose();
            envelope?.Dispose();
        }
    }

    /// <summary>The body limit of the route a request head addresses when that route streams its body, otherwise null.</summary>
    private long? StreamedBodyLimit(string method, string target) =>
        FindStreamBody(method, target) is { } streaming
            ? streaming.MaxBytes > 0 ? streaming.MaxBytes : _config.Http.MaxBodySizeBytes
            : null;

    /// <summary>The HTTP/1.1 form of an HTTP/2 request, so the whole existing pipeline (limits, parsing, routing) applies unchanged.</summary>
    private static byte[] BuildHttp11Request(Http2Request request)
    {
        var head = new StringBuilder();
        head.Append(request.Method).Append(' ').Append(request.Path).Append(" HTTP/1.1\r\n");
        head.Append("Host: ").Append(request.Authority.Length > 0 ? request.Authority : "localhost").Append("\r\n");
        foreach (var (name, value) in request.Headers)
        {
            head.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        if (request.LiveBody != null)
        {
            if (request.LiveBody.DeclaredLength is { } declared)
            {
                head.Append("Content-Length: ").Append(declared).Append("\r\n");
            }
        }
        else if (request.Body.Length > 0 || request.Method is "POST" or "PUT" or "PATCH")
        {
            head.Append("Content-Length: ").Append(request.Body.Length).Append("\r\n");
        }

        head.Append("\r\n");
        var headBytes = Encoding.Latin1.GetBytes(head.ToString());
        var all = new byte[headBytes.Length + request.Body.Length];
        headBytes.CopyTo(all, 0);
        request.Body.CopyTo(all, headBytes.Length);
        return all;
    }
}

/// <summary>Feeds the HTTP/1.1 form of a request to the request reader; whatever the reader writes (errors, 100-continue) goes to the stream.</summary>
internal sealed class SyntheticRequestTransport(Socket? socket, EndPoint? remoteEndPoint, byte[] request, IResponseTransport response) : ITransportConnection
{
    private int offset;

    public Socket? Socket => socket;

    /// <summary>The body of a streamed request, still arriving; <c>request</c> then holds the head only.</summary>
    public LiveRequestBody? LiveBody { get; init; }
    public EndPoint? RemoteEndPoint => remoteEndPoint;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var count = Math.Min(buffer.Length, request.Length - offset);
        request.AsMemory(offset, count).CopyTo(buffer);
        offset += count;
        return new ValueTask<int>(count);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        response.WriteAsync(buffer);

    public void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds)
    {
    }

    public void Close()
    {
    }

    public void Dispose()
    {
    }
}
