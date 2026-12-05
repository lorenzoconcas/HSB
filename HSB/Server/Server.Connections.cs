// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Constants.TLS;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HSB.Routing;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Accepting connections, TLS setup per connection and low-level socket helpers.
public partial class Server
{
    private int _activeConnections;

    private async Task AcceptLoopAsync(Socket listener, bool sslMode)
    {
        while (!_shutdown.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptAsync(_shutdown.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException ||
                                      _shutdown.IsCancellationRequested ||
                                      e is SocketException { SocketErrorCode: SocketError.OperationAborted or SocketError.Interrupted })
            {
                break; // the server is stopping and the listener has been closed
            }
            catch (SocketException e)
            {
                // A transient accept failure (for example running out of file descriptors) must not end the server.
                _config.Log.Error($"Accept failed: {e.Message}");
                await Task.Delay(50);
                continue;
            }

            if (Interlocked.Increment(ref _activeConnections) > _config.Http.MaxConcurrentConnections)
            {
                Interlocked.Decrement(ref _activeConnections);
                _config.Log.Warning("Connection limit reached, dropping connection");
                socket.Close();
                continue;
            }

            var connectionId = Interlocked.Increment(ref _connectionIds);
            _openConnections[connectionId] = socket;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Process(socket, sslMode);
                }
                catch (Exception e)
                {
                    _config.Log.Error(e);

                    try
                    {
                        socket.Shutdown(SocketShutdown.Both);
                    }
                    catch
                    {
                        // ignored
                    }

                    socket.Close();
                }
                finally
                {
                    _openConnections.TryRemove(connectionId, out _);
                    Interlocked.Decrement(ref _activeConnections);
                }
            });
        }
    }

    private async Task Process(Socket socket, bool sslMode)
    {
        socket.NoDelay = true;
        socket.ReceiveTimeout = _config.Http.HeaderReadTimeoutSeconds * 1000;
        socket.SendTimeout = _config.Http.KeepAliveTimeoutSeconds * 1000;

        SslStream? sslStream = null;
        Request? req = null;
        RequestEnvelope? envelope = null;

        if (sslMode)
        {
            if (_tlsConnection == null)
            {
                _config.Log.Error("SSL Mode requested but TlsConnection is not initialized");

                try
                {
                    socket.Shutdown(SocketShutdown.Both);
                }
                catch
                {
                    // ignored
                }

                socket.Close();
                return;
            }

            sslStream = _tlsConnection.EstablishSsl(socket);

            // Never go on without TLS: the bytes that follow a failed handshake are not a request.
            if (sslStream == null)
            {
                _config.Log.Debug("TLS handshake failed, connection closed");
                CloseTransport(socket, sslStream);
                return;
            }
        }
        else if (_config.Ssl.IsEnabled() &&
                 _config.Ssl.UpgradeUnsecureRequests)
        {
            _config.Log.Warning("Unsecure request received, redirecting to SSL");

            Request rq = new([], socket, _config);
            Response res = new(new ConnectionResponseTransport(socket, null), rq, _config);

            var redirectEndpoint =
                _config.Ssl.PortMode == SslPortMode.DualPort
                    ? _sslLocalEndPoint!
                    : _localEndPoint;

            if (redirectEndpoint == null)
            {
                _config.Log.Warning("Cannot set redirect endpoint");
                CloseTransport(socket, sslStream);
                return;
            }

            res.Redirect("https://" + redirectEndpoint, HttpCodes.MOVED_PERMANENTLY);
            return;
        }

        try
        {
            using var rawTransport = TransportConnectionFactory.Create(socket, sslStream);
            var transport = new PushbackTransportConnection(rawTransport);
            if (await TryServeHttp2Async(transport, socket, sslStream, sslMode))
            {
                return;
            }

            var served = 0;

            // One iteration per request: with keep-alive the same connection (and TLS session) serves several.
            while (true)
            {
                if (served > 0 &&
                    !await transport.WaitForDataAsync(TimeSpan.FromSeconds(_config.Http.KeepAliveTimeoutSeconds), _shutdown.Token))
                {
                    return; // the peer closed the idle connection, or it stayed idle for too long
                }

                envelope = await ReadRequestEnvelopeAsync(transport);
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
                    streamedBody: envelope.StreamedBody);
                Response res = new(new ConnectionResponseTransport(socket, sslStream), req, _config);
                served++;
                // Reusable only if the request body was consumed completely (Leftover != null) and nothing about the
                // request, the response or the server policy asks for the connection to be closed.
                res.KeepAlive = req.IsValidRequest && (envelope.StreamedBody != null || envelope.Leftover != null) &&
                                ShouldKeepAlive(req, served);

                foreach (var cookie in req.ResponseCookies)
                {
                    res.AddCookie(cookie.ToString());
                }
                // Sessions are created on demand: their cookie goes straight onto this response.
                req.Reply = res;

                if (!req.IsValidRequest)
                {
                    new Error(res, _config, req.InvalidReason, req.InvalidStatusCode).Throw();
                    if (envelope.StreamedBody != null)
                    {
                        await LingeringCloseAsync(socket, sslStream);
                    }

                    return;
                }

                await ProcessRequestAsync(req, res);

                if (envelope.StreamedBody is {IsComplete: false})
                {
                    await LingeringCloseAsync(socket, sslStream);
                    return;
                }

                if (!res.CanReuseConnection)
                {
                    return;
                }

                // Hand the bytes that already belong to the next (pipelined) request back to the transport.
                transport.Unread(envelope.Leftover);
                req.Dispose();
                envelope.Dispose();
                req = null;
                envelope = null;
            }
        }
        finally
        {
            req?.Dispose();
            envelope?.Dispose();
        }
    }

    /// <summary>Decides whether the connection stays open after this request (RFC 9112 section 9.3).</summary>
    private bool ShouldKeepAlive(Request req, int requestsServedOnConnection)
    {
        var http = _config.Http;
        if (!http.EnableKeepAlive || _shutdown.IsCancellationRequested)
        {
            return false;
        }

        if (http.MaxRequestsPerConnection > 0 && requestsServedOnConnection >= http.MaxRequestsPerConnection)
        {
            return false;
        }

        // WebSocket upgrades take over the connection.
        if (req.IsWebSocket())
        {
            return false;
        }

        var tokens = req.Headers.TryGetValue("Connection", out var connection)
            ? connection.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];

        if (tokens.Contains("close", StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return req.Protocol == HttpProtocol.Http11 ||
               (req.Protocol == HttpProtocol.Http10 && tokens.Contains("keep-alive", StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Ends our side of a connection on which the client may still be sending, and discards a little of what arrives, so
    /// the response is delivered instead of being lost to a connection reset. The caller closes the socket afterwards.
    /// </summary>
    private static async Task LingeringCloseAsync(Socket socket, SslStream? sslStream)
    {
        try
        {
            if (sslStream != null)
            {
                await sslStream.ShutdownAsync();
            }

            socket.Shutdown(SocketShutdown.Send);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var buffer = new byte[16 * 1024];
            var discarded = 0;
            while (discarded < 1024 * 1024)
            {
                var read = await socket.ReceiveAsync(buffer, SocketFlags.None, deadline.Token);
                if (read <= 0)
                {
                    return;
                }

                discarded += read;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException
                                      or InvalidOperationException)
        {
            // the connection is going away anyway
        }
    }

    private static void CloseTransport(Socket socket, SslStream? sslStream)
    {
        try
        {
            sslStream?.Dispose();
        }
        catch
        {
            // ignored
        }

        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch
        {
            // ignored
        }

        try
        {
            socket.Close();
        }
        catch
        {
            // ignored
        }
    }

    private static bool IsExpectedDisconnect(Exception exception)
    {
        return exception switch
        {
            ObjectDisposedException => true,
            IOException {InnerException: SocketException inner} => IsExpectedSocketError(inner.SocketErrorCode),
            SocketException socketException => IsExpectedSocketError(socketException.SocketErrorCode),
            _ => false
        };
    }

    private static bool IsExpectedSocketError(SocketError socketError)
    {
        return socketError is
            SocketError.ConnectionAborted or
            SocketError.ConnectionReset or
            SocketError.Shutdown or
            SocketError.NotConnected or
            SocketError.OperationAborted or
            SocketError.TimedOut;
    }
}
