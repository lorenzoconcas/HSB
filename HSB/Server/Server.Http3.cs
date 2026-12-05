// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Quic;
using System.Net.Security;
using HSB.Constants.TLS;
using HSB.Http;
using HSB.Http.Http3;

namespace HSB;

// HTTP/3: the QUIC listener, one task per connection, and the Alt-Svc advertisement.
public partial class Server
{
    private QuicListener? _quicListener;
    private readonly ConcurrentDictionary<long, Http3Connection> _http3Connections = new();
    private long _http3ConnectionIds;
    private int _http3Port;

    /// <summary>The UDP port HTTP/3 listens on, or 0 when HTTP/3 is not running.</summary>
    public int Http3Port => Volatile.Read(ref _http3Port);

    private bool Http3Requested => (_config.Http.Versions & HttpVersions.Http3) != 0;

    private void StartHttp3()
    {
        if (!Http3Requested)
        {
            return;
        }

        if (_serverCertificate == null)
        {
            _config.Log.Warning("HTTP/3 is enabled but TLS is not: HTTP/3 needs a certificate, so it is not started");
            return;
        }

        if (!QuicListener.IsSupported)
        {
            _config.Log.Warning("HTTP/3 is enabled but this platform has no QUIC support for .NET (Linux needs libmsquic, " +
                                  "Windows 11 or Server 2022; on macOS see the HTTP/3 guide): HTTP/3 is not started");
            return;
        }

        try
        {
            var sslSettings = _config.Ssl;
            var port = sslSettings.PortMode == SslPortMode.DualPort ? sslSettings.SslPort : _config.Port;
            var options = _config.Http.Http3;
            var certificate = _serverCertificate;
            var http3Protocol = new SslApplicationProtocol("h3");
            _quicListener = QuicListener.ListenAsync(new QuicListenerOptions
            {
                ListenEndPoint = new IPEndPoint(_ipAddress!, port),
                ApplicationProtocols = [http3Protocol],
                ConnectionOptionsCallback = (_, _, _) => ValueTask.FromResult(new QuicServerConnectionOptions
                {
                    DefaultStreamErrorCode = Http3Error.InternalError,
                    DefaultCloseErrorCode = Http3Error.NoError,
                    MaxInboundBidirectionalStreams = options.MaxConcurrentStreams,
                    MaxInboundUnidirectionalStreams = 16,
                    IdleTimeout = TimeSpan.FromSeconds(options.IdleTimeoutSeconds),
                    ServerAuthenticationOptions = new SslServerAuthenticationOptions
                    {
                        ApplicationProtocols = [http3Protocol],
                        ServerCertificate = certificate
                    }
                })
            }).AsTask().GetAwaiter().GetResult();
            Volatile.Write(ref _http3Port, port);
            _config.Log.Info($"HTTP/3 is listening on udp {port}");
            var listener = _quicListener;
            _ = Task.Run(() => AcceptHttp3Async(listener));
        }
        catch (Exception e)
        {
            _config.Log.Warning($"HTTP/3 could not be started: {e.Message}");
            _quicListener = null;
        }
    }

    private async Task AcceptHttp3Async(QuicListener listener)
    {
        while (!_shutdown.IsCancellationRequested)
        {
            QuicConnection connection;
            try
            {
                connection = await listener.AcceptConnectionAsync(_shutdown.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (QuicException e) when (e.QuicError == QuicError.OperationAborted)
            {
                return;
            }
            catch (Exception e)
            {
                _config.Log.Warning($"HTTP/3 accept failed: {e.Message}");
                await Task.Delay(50);
                continue;
            }

            var id = Interlocked.Increment(ref _http3ConnectionIds);
            var remote = connection.RemoteEndPoint;
            var h3 = new Http3Connection(connection, _config.Http,
                (request, transport) => ServeMultiplexedRequestAsync(request, transport, null, remote, sslMode: true),
                _shutdown.Token, StreamedBodyLimit);
            _http3Connections[id] = h3;
            _ = Task.Run(async () =>
            {
                try
                {
                    await h3.RunAsync();
                }
                catch (Exception e)
                {
                    _config.Log.Debug(e);
                }
                finally
                {
                    _http3Connections.TryRemove(id, out _);
                }
            });
        }
    }

    private void StopHttp3()
    {
        var listener = _quicListener;
        _quicListener = null;
        Volatile.Write(ref _http3Port, 0);
        try
        {
            listener?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch
        {
            // ignored
        }
    }

    /// <summary>Tells clients that arrive over TLS (HTTP/1.1 or HTTP/2) that the same site also speaks HTTP/3.</summary>
    private ValueTask AdvertiseHttp3Async(RequestContext context, MiddlewareNext next)
    {
        var port = Http3Port;
        if (port != 0 && context.Request.IsTls && _config.Http.Http3.AdvertiseAltSvc)
        {
            context.Response.SetHeader("Alt-Svc", $"h3=\":{port}\"; ma={_config.Http.Http3.AltSvcMaxAgeSeconds}");
        }

        return next();
    }
}
