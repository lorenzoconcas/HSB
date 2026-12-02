using Xunit;

namespace HSB.Tests;

public class TlsOptInTests
{
    private static Configuration ConfigWith(SslHandler handler, bool allowExperimental) => new()
    {
        Port = 18443,
        HideBranding = true,
        SslSettings = new SslConfiguration
        {
            UseDebugCertificate = true,
            SslHandler = handler,
            AllowExperimentalHsbTls = allowExperimental
        }
    };

    [Fact]
    public void ExperimentalHsbTls_WithoutExplicitOptIn_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Server(ConfigWith(SslHandler.Hsb, false)));
        Assert.Contains("experimental", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NativeTls_DoesNotNeedAnyOptIn()
    {
        // Must not throw the opt-in error (certificate generation problems are a different matter).
        var ex = Record.Exception(() => new Server(ConfigWith(SslHandler.Native, false)));
        Assert.False(ex is InvalidOperationException ioe && ioe.Message.Contains("experimental", StringComparison.OrdinalIgnoreCase));
    }
}
