// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace HSB.Constants.TLS;

internal class TlsConnection
{
    private readonly X509Certificate2 _serverCertificate;
    private readonly SslProtocols _sslProtocols;
    private readonly bool _checkCertificateRevocation;
    private readonly bool _clientCertificateRequired;

    public TlsConnection(
        X509Certificate2 serverCertificate, 
        SslProtocols sslProtocols, 
        bool checkCertificateRevocation = true, 
        bool clientCertificateRequired = false)
    {
        _serverCertificate = serverCertificate;
        _sslProtocols = sslProtocols;
        _checkCertificateRevocation = checkCertificateRevocation;
        _clientCertificateRequired = clientCertificateRequired;
    }

    /// <summary>Application protocols offered with ALPN, in order of preference (empty: no ALPN).</summary>
    public List<SslApplicationProtocol> ApplicationProtocols { get; } = [];

    /// <summary>
    /// Establishes an SSL connection on the given socket.
    /// </summary>
    /// <param name="socket">The client socket.</param>
    /// <param name="leaveInnerStreamOpen">Whether to leave the inner stream open.</param>
    /// <returns>Authenticaded SslStream or null if authentication fails.</returns>
    public SslStream? EstablishSsl(Socket socket, bool leaveInnerStreamOpen = true)
    {
        var netStream = new NetworkStream(socket, false); // We handle closing manually if needed, or via SslStream
        var sslStream = new SslStream(netStream, leaveInnerStreamOpen);

        try
        {
            sslStream.AuthenticateAsServer(new SslServerAuthenticationOptions
            {
                ServerCertificate = _serverCertificate,
                ClientCertificateRequired = _clientCertificateRequired,
                EnabledSslProtocols = _sslProtocols,
                CertificateRevocationCheckMode = _checkCertificateRevocation
                    ? X509RevocationMode.Online
                    : X509RevocationMode.NoCheck,
                ApplicationProtocols = ApplicationProtocols.Count > 0 ? ApplicationProtocols : null
            });
            return sslStream;
        }
        catch (Exception)
        {
            sslStream.Dispose();
            // netStream.Dispose(); // NetworkStream owns the socket if ownsSocket is true, but we passed false. 
            // However, we want to return null to indicate failure so the caller can decide (e.g. redirect or close).
            return null;
        }
    }
}
