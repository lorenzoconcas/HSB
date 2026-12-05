using Xunit;

namespace HSB.Tests;

/// <summary>The pages HSB builds itself: the home page and the error pages.</summary>
public sealed class BuiltInPageTests
{
    private static readonly TestServer Default = TestServer.Start(_ => { });
    private static readonly TestServer Renamed = TestServer.Start(config => config.CustomServerName = "My server");

    private static async Task<(int Status, string Body)> Get(TestServer server, string path)
    {
        using var client = new HttpClient();
        var reply = await client.GetAsync($"http://127.0.0.1:{server.Port}{path}");
        return ((int)reply.StatusCode, await reply.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnErrorPage_SaysWhatHappened()
    {
        var (status, body) = await Get(Default, "/nothing");

        Assert.Equal(404, status);
        Assert.Contains("<title>404 Not Found</title>", body);
        Assert.Contains("Page not found", body);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/nothing")]
    public async Task BuiltInPages_CarryTheIcon_UnlessTheServerHasItsOwnName(string path)
    {
        var (_, own) = await Get(Default, path);
        var (_, renamed) = await Get(Renamed, path);

        Assert.Contains("rel=\"icon\" type=\"image/svg+xml\" href=\"data:image/svg+xml,%3Csvg", own);
        Assert.DoesNotContain("rel=\"icon\"", renamed);
        Assert.DoesNotContain("#{", own);
        Assert.DoesNotContain("#{", renamed);
    }
}
