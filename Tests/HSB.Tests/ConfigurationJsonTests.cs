using HSB.Constants.TLS;
using Xunit;

namespace HSB.Tests;

public sealed class ConfigurationJsonTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "hsb-cfg-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() => File.Delete(path);

    [Fact]
    public void SaveThenLoad_PreservesTheValuesThatWereChanged()
    {
        var original = new Configuration { Port = 8123, HideBranding = true, StaticFolderPath = "./www", StaticCacheControl = "public, max-age=60" };
        original.Http.MaxBodySizeBytes = 5_000_000;
        original.Http.EnableKeepAlive = false;
        original.Http.MaxRequestsPerConnection = 7;
        original.Upload.MaxParts = 12;
        original.Compression.Enabled = true;
        original.Compression.MinSizeBytes = 2048;
        original.Security.RateLimit.Enabled = true;
        original.Security.RateLimit.PermitLimit = 77;
        original.Security.Headers.Enabled = false;
        original.WebSocketOptions.MaxMessagesPerSecond = 33;
        original.WebSocketOptions.AllowAnyOrigin = true;
        original.SslSettings.SslPort = 9443;
        original.SslSettings.PortMode = SSL_PORT_MODE.SINGLE_PORT;
        original.SslSettings.SslHandler = SslHandler.Hsb;
        original.SslSettings.AllowExperimentalHsbTls = true;
        original.SaveToJson(path);

        var loaded = Configuration.LoadFromJson(path);

        Assert.Equal(8123, loaded.Port);
        Assert.True(loaded.HideBranding);
        Assert.Equal("./www", loaded.StaticFolderPath);
        Assert.Equal("public, max-age=60", loaded.StaticCacheControl);
        Assert.Equal(5_000_000, loaded.Http.MaxBodySizeBytes);
        Assert.False(loaded.Http.EnableKeepAlive);
        Assert.Equal(7, loaded.Http.MaxRequestsPerConnection);
        Assert.Equal(12, loaded.Upload.MaxParts);
        Assert.True(loaded.Compression.Enabled);
        Assert.Equal(2048, loaded.Compression.MinSizeBytes);
        Assert.True(loaded.Security.RateLimit.Enabled);
        Assert.Equal(77, loaded.Security.RateLimit.PermitLimit);
        Assert.False(loaded.Security.Headers.Enabled);
        Assert.Equal(33, loaded.WebSocketOptions.MaxMessagesPerSecond);
        Assert.True(loaded.WebSocketOptions.AllowAnyOrigin);
        Assert.Equal(9443, loaded.SslSettings.SslPort);
        Assert.Equal(SSL_PORT_MODE.SINGLE_PORT, loaded.SslSettings.PortMode);
        Assert.Equal(SslHandler.Hsb, loaded.SslSettings.SslHandler);
        Assert.True(loaded.SslSettings.AllowExperimentalHsbTls);
    }

    [Fact]
    public void ALoadedConfiguration_HasNoCorsPolicyUnlessOneIsConfigured()
    {
        new Configuration().SaveToJson(path);

        Assert.Null(Configuration.LoadFromJson(path).GlobalCors);
    }

    [Fact]
    public void AJsonFileOnlyListsWhatItChanges()
    {
        var config = new Configuration(
            """{ "port": 9090, "http": { "maxBodySize": "2MB", "keepAliveTimeout": 12 }, "compression": { "enabled": true } }""");

        Assert.Equal(9090, config.Port);
        Assert.Equal(2 * 1024 * 1024, config.Http.MaxBodySizeBytes);
        Assert.Equal(12, config.Http.KeepAliveTimeoutSeconds);
        Assert.True(config.Compression.Enabled);
        // everything not mentioned keeps its default
        Assert.True(config.Http.EnableKeepAlive);
        Assert.Equal(new Configuration().Upload.MaxParts, config.Upload.MaxParts);
        Assert.True(config.Security.Headers.Enabled);
    }

    [Fact]
    public void KeysAreCaseInsensitive()
    {
        var config = new Configuration("""{ "PUBLICURL": "https://example.test", "StaticFolderPath": "./a", "hideBranding": true }""");

        Assert.Equal("https://example.test", config.PublicUrl);
        Assert.Equal("./a", config.StaticFolderPath);
        Assert.True(config.HideBranding);
    }

    [Fact]
    public void CorsKeysInTheRoot_ConfigureTheGlobalPolicy()
    {
        var config = new Configuration("""{ "allowedOrigins": ["https://a.example"], "allowedMethods": ["GET"] }""");

        Assert.NotNull(config.GlobalCors);
        Assert.True(config.GlobalCors!.IsOriginAllowed("https://a.example"));
        Assert.False(config.GlobalCors.IsOriginAllowed("https://b.example"));
    }

    [Fact]
    public void ABadFile_ThrowsAnExceptionInsteadOfEndingTheProcess()
    {
        var ex = Assert.Throws<InvalidDataException>(() => new Configuration("""{ "port": "not a number" }"""));
        Assert.Contains("Port", ex.Message);

        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new Configuration("{ not json"));
    }
}

public sealed class HttpVersionsOptionTests
{
    [Fact]
    public void Default_IsHttp11Only()
    {
        Assert.Equal(HttpVersions.Http11, new HttpOptions().Versions);
    }

    [Fact]
    public void Http11_CannotBeDisabled_AndHttp2CanBeEnabled()
    {
        var options = new HttpOptions();
        Assert.Throws<ArgumentException>(() => options.Versions = HttpVersions.Http2);
        options.Versions = HttpVersions.Http11 | HttpVersions.Http2;
        Assert.True(options.Versions.HasFlag(HttpVersions.Http2));
    }

    [Fact]
    public void Json_AcceptsNames_AndRejectsUnknownOnes()
    {
        using var ok = System.Text.Json.JsonDocument.Parse("""{ "Versions": ["http/1.1"] }""");
        Assert.Equal(HttpVersions.Http11, HttpOptions.FromJson(ok.RootElement).Versions);
        using var bad = System.Text.Json.JsonDocument.Parse("""{ "versions": ["spdy"] }""");
        Assert.Throws<InvalidDataException>(() => HttpOptions.FromJson(bad.RootElement));
    }
}
