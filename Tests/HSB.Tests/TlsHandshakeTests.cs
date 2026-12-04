using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB.Constants.TLS;
using Xunit;

namespace HSB.Tests;

public sealed class TlsHandshakeTests
{
    [Fact]
    public async Task AFailedHandshake_NeverFallsBackToCleartextOnTheTlsPort()
    {
        var served = 0;
        var sslPort = 0;
        TestServer.Start(config =>
        {
            sslPort = TestServer.GetFreePort();
            config.HideBranding = true;
            config.SslSettings = new SslConfiguration
            {
                UseDebugCertificate = true,
                CheckCertificateRevocation = false,
                PortMode = SSL_PORT_MODE.DUAL_PORT,
                SslPort = (ushort) sslPort
            };
            config.Get("/secret", (Request req, Response res) =>
            {
                Interlocked.Increment(ref served);
                res.Send("secret");
            });
        });

        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, sslPort);
        var stream = client.GetStream();
        var reply = new StringBuilder();
        try
        {
            await stream.WriteAsync("not a tls record\r\n"u8.ToArray());
            await Task.Delay(300);
            await stream.WriteAsync("GET /secret HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"u8.ToArray());
            reply.Append(await TestServer.ReadToEndAsync(stream, 3000));
        }
        catch (IOException)
        {
            // the server closed the connection, which is what it must do
        }

        Assert.DoesNotContain("secret", reply.ToString());
        Assert.Equal(0, served);
    }
}
