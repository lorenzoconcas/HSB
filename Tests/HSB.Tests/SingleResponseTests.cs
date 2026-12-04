using Xunit;

namespace HSB.Tests;

/// <summary>One request gets one response: anything more would be read as the answer to the next request.</summary>
public sealed class SingleResponseTests
{
    private static async Task<HttpReply> Get(HttpTestClient client, string path)
    {
        await client.SendAsync($"GET {path} HTTP/1.1\r\nHost: x\r\n\r\n");
        var reply = await client.ReadReplyAsync(3000);
        Assert.NotNull(reply);
        return reply;
    }

    [Theory]
    [InlineData("/twice")]
    [InlineData("/code-after")]
    [InlineData("/file-after")]
    [InlineData("/throws-after")]
    public async Task ASecondResponse_DoesNotReachTheNextRequest(string path)
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "SECOND");
        var server = TestServer.Start(config =>
        {
            config.Get("/twice", (Response res) => { res.Send("FIRST"); res.Send("SECOND"); });
            config.Get("/code-after", (Response res) => { res.Send("FIRST"); res.SendCode(500); });
            config.Get("/file-after", (Response res) => { res.Send("FIRST"); res.SendFile(file); });
            config.Get("/throws-after", (Response res) =>
            {
                res.Send("FIRST");
                throw new InvalidOperationException("after the response");
            });
            config.Get("/next", (Response res) => res.Send("NEXT"));
        });
        using var client = await HttpTestClient.ConnectAsync(server.Port);

        Assert.Equal("FIRST", (await Get(client, path)).Body);
        Assert.Equal("NEXT", (await Get(client, "/next")).Body);
        Assert.Equal("NEXT", (await Get(client, "/next")).Body);
    }

    [Fact]
    public async Task FileListing_ListsDownloadsAndKeepsTheConnectionClean()
    {
        var root = Directory.CreateTempSubdirectory("hsb-list").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sub dir", "deeper"));
            File.WriteAllText(Path.Combine(root, "sub dir", "inner file.txt"), "INNER");
            var server = TestServer.Start(config =>
            {
                config.ListFiles = true;
                config.StaticFolderPath = root;
            });
            using var client = await HttpTestClient.ConnectAsync(server.Port);

            Assert.Contains("<a href='/sub%20dir'>sub dir</a>", (await Get(client, "/")).Body);
            var folder = await Get(client, "/sub%20dir/deeper/");
            Assert.Equal(200, folder.Status);
            Assert.Contains("<a href='/sub%20dir/'>..</a>", folder.Body);
            Assert.Equal("INNER", (await Get(client, "/sub%20dir/inner%20file.txt")).Body);
            Assert.Equal(404, (await Get(client, "/missing")).Status);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
