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
using HSB.Components.Attributes;
using HSB.Components.Controller;
using HSB.Constants.TLS.Manual;
using HSB.Exceptions;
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
        while (true)
        {
            var socket = await listener.AcceptAsync();

            if (Interlocked.Increment(ref _activeConnections) > _config.Http.MaxConcurrentConnections)
            {
                Interlocked.Decrement(ref _activeConnections);
                _config.Debug.WARNING("Connection limit reached, dropping connection");
                socket.Close();
                continue;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Process(socket, sslMode);
                }
                catch (Exception e)
                {
                    _config.Debug.ERROR(e);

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
        Tls12Handler? hsbTls = null;
        Request? req = null;
        RequestEnvelope? envelope = null;

        if (sslMode)
        {
            if (_config.SslSettings.SslHandler == SslHandler.Hsb)
            {
                try
                {
                    if (_serverCertificate == null)
                        throw new Exception("Server certificate is null");

                    hsbTls = new Tls12Handler(socket, _serverCertificate);
                    hsbTls.PerformHandshake();
                }
                catch (Exception e)
                {
                    _config.Debug.ERROR($"Manual TLS Handshake/Read Failed: {e.Message}");
                    CloseTransport(socket, sslStream);
                    return;
                }
            }
            else
            {
                if (_tlsConnection == null)
                {
                    _config.Debug.ERROR("SSL Mode requested but TlsConnection is not initialized");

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

                if (sslStream != null)
                {
                    try
                    {
                    }
                    catch (Exception e)
                    {
                        _config.Debug.DEBUG(e);
                        CloseTransport(socket, sslStream);
                        return;
                    }
                }
            }
        }
        else if (_config.SslSettings.IsEnabled() &&
                 _config.SslSettings.UpgradeUnsecureRequests)
        {
            _config.Debug.WARNING("Unsecure request received, redirecting to SSL");

            Request rq = new([], socket, _config);
            Response res = new(socket, rq, _config, null);

            var redirectEndpoint =
                _config.SslSettings.PortMode == SSL_PORT_MODE.DUAL_PORT
                    ? _sslLocalEndPoint!
                    : _localEndPoint;

            if (redirectEndpoint == null)
            {
                _config.Debug.WARNING("Cannot set redirect endpoint");
                CloseTransport(socket, sslStream);
                return;
            }

            res.Redirect("https://" + redirectEndpoint, HttpCodes.MOVED_PERMANENTLY);
            return;
        }

        try
        {
            using var transport = TransportConnectionFactory.Create(socket, sslStream, hsbTls);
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
                envelope.MultipartFormData);
            Response res = new(socket, req, _config, sslStream, hsbTls);

            foreach (var cookie in req.ResponseCookies)
            {
                res.AddCookie(cookie.ToString());
            }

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
