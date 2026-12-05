// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

public sealed class BodyHandlingTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Http.MaxBodySizeBytes = 8 * 1024 * 1024;
        config.Post("/len", (Request req, Response res) => res.Send(req.Body.Length.ToString()));
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(65535)]
    [InlineData(65536)]
    [InlineData(65537)]
    [InlineData(3 * 1024 * 1024 + 7)]
    public async Task FixedLengthBodies_AreReadCompletely(int size)
    {
        var body = new string('a', size);
        var response = await Server.SendRawAsync(
            $"POST /len HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: {size}\r\n\r\n{body}", timeoutMs: 15000);

        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.EndsWith(size.ToString(), response);
    }

    [Fact]
    public async Task DeclaredLengthOverTheLimit_IsRefusedBeforeAnyDataIsRead()
    {
        var response = await Server.SendRawAsync(
            "POST /len HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: 999999999\r\n\r\n");

        Assert.Equal(413, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ChunkedBody_OverTheLimit_IsRefused()
    {
        var chunk = new string('b', 1024 * 1024);
        var sb = new System.Text.StringBuilder("POST /len HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nTransfer-Encoding: chunked\r\n\r\n");
        for (var i = 0; i < 10; i++) sb.Append($"{chunk.Length:X}\r\n{chunk}\r\n");
        sb.Append("0\r\n\r\n");

        // The server may close the connection while the client is still sending; depending on the OS the
        // client then sees the 413 or a connection reset. Either way the body must not be accepted.
        string response;
        try
        {
            response = await Server.SendRawAsync(sb.ToString(), timeoutMs: 15000);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
        {
            return;
        }

        Assert.NotEqual(200, TestServer.StatusOf(response));
    }
}
