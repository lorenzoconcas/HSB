// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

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
}
