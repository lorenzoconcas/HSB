// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

public sealed class BodyTimeoutTests
{
    [Fact]
    public async Task AStalledBody_IsAnswered408_AfterTheBodyReadTimeout()
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.Http.HeaderReadTimeoutSeconds = 2;      // the body timeout is never shorter than the head one
            config.Http.BodyReadTimeoutSeconds = 2;
            config.Post("/stall", (Request req, Response res) => res.Send("received"));
        });

        // the head promises ten bytes, only three arrive
        var reply = await server.SendRawAsync("POST /stall HTTP/1.1\r\nHost: x\r\nContent-Length: 10\r\n\r\nabc", 8000);

        Assert.Equal(408, TestServer.StatusOf(reply));
    }

    [Theory]
    [InlineData("Transfer-Encoding: chunked", "3\r\nabc\r\n")]
    [InlineData("Content-Type: multipart/form-data; boundary=x\r\nContent-Length: 500", "--x\r\n")]
    public async Task AStalledChunkedOrMultipartBody_IsAlsoCutOff(string headers, string start)
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.Http.HeaderReadTimeoutSeconds = 2;      // the body timeout is never shorter than the head one
            config.Http.BodyReadTimeoutSeconds = 2;
            config.Upload.TimeoutSeconds = 5;
            config.Post("/stall", (Request req, Response res) => res.Send("received"));
        });

        var reply = await server.SendRawAsync($"POST /stall HTTP/1.1\r\nHost: x\r\n{headers}\r\n\r\n{start}", 12000);

        Assert.Equal(408, TestServer.StatusOf(reply));
    }
}
