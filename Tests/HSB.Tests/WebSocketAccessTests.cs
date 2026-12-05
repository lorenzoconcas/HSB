// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Auth;
using HSB.Components.WebSockets;
using Xunit;

namespace HSB.Tests;

public sealed class MinimalWebSocketAuthTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.DiscoverControllers = false;
        config.Credentials.AddBearerToken("reader", "bob", ["reader"]);
        config.Credentials.AddBearerToken("boss", "ada", ["admin"]);
        config.WebSocket("/private", [RequireAuth(AuthType.Bearer, Roles = ["admin"])] (WebSocketConnection socket) =>
            socket.OnOpen(() => socket.Send("welcome")));
        config.WebSocket("/private-async", [RequireAuth(AuthType.Bearer)] async (WebSocketConnection socket) =>
        {
            await Task.Yield();
            socket.OnOpen(() => socket.Send("welcome"));
        });
    });

    [Theory]
    [InlineData("/private", "", 401)]
    [InlineData("/private", "Authorization: Bearer reader\r\n", 403)]
    [InlineData("/private", "Authorization: Bearer boss\r\n", 101)]
    [InlineData("/private-async", "", 401)]
    [InlineData("/private-async", "Authorization: Bearer reader\r\n", 101)]
    public async Task RequireAuthOnTheHandler_GuardsTheHandshake(string path, string header, int status)
    {
        var response = await Server.SendRawAsync(
            $"GET {path} HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\n" +
            $"Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n{header}\r\n");

        Assert.StartsWith($"HTTP/1.1 {status}", response);
    }

    [Fact]
    public void GetWebSocketEndpoint_FindsTheMappedPath()
    {
        var config = new Configuration();
        var endpoint = config.WebSocket("/feed", _ => { });

        Assert.Same(endpoint, config.GetWebSocketEndpoint("feed/"));
        Assert.Null(config.GetWebSocketEndpoint("/other"));
    }
}
