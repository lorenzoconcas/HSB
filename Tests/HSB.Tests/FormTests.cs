// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using HSB.Components;
using Xunit;

namespace HSB.Tests;

public sealed class FormTests
{
    [Fact]
    public void ParsesNamesAndValues_WithPercentDecoding()
    {
        var form = new Form("name=Ada+Lovelace&city=New%20York&token=abc%3D%3D");

        Assert.Equal("Ada Lovelace", form.Get("name"));
        Assert.Equal("New York", form.Get("city"));
        Assert.Equal("abc==", form.Get("token"));
    }

    [Fact]
    public void ValuesMayContainEqualsSigns()
    {
        Assert.Equal("a=b=c", new Form("v=a=b=c").Get("v"));
    }

    [Theory]
    [InlineData("a=1&b")]
    [InlineData("a=1&&b=2&")]
    [InlineData("=orphan&a=1")]
    [InlineData("")]
    [InlineData("a=%zz")]
    public void MalformedBodies_DoNotThrow(string body)
    {
        var form = new Form(body);

        Assert.Equal("", form.Get("missing"));
    }

    [Fact]
    public void FieldWithoutAValue_IsEmpty_AndTheFirstDuplicateWins()
    {
        var form = new Form("flag&a=1&a=2");

        Assert.True(form.TryGet("flag", out var flag));
        Assert.Equal("", flag);
        Assert.Equal("1", form.Get("a"));
        Assert.Equal(["flag", "a"], form.Keys);
    }

    [Fact]
    public async Task AFormPost_WithAKeyOnly_IsNotRejectedAsABadRequest()
    {
        var server = TestServer.Start(config => config.Post("/form", (Request req, Response res) =>
            res.Send(req.GetFormData().Get("name") + "|" + req.GetFormData().Get("flag"))));
        var body = "name=Ada+B&flag";

        var response = await server.SendRawAsync(
            $"POST /form HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}");

        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.EndsWith("Ada B|", response);
    }
}

public sealed class RequestCookieTests
{
    [Fact]
    public async Task RequestCookies_AreReadable_WithTheirFullValue()
    {
        var server = TestServer.Start(config => config.Get("/c", (Request req, Response res) =>
            res.Send(string.Join("|", req.Cookies.OrderBy(c => c.Key).Select(c => c.Key + "=" + c.Value)))));

        var response = await server.SendRawAsync("GET /c HTTP/1.1\r\nHost: x\r\nCookie: theme=dark; token=abc==; Flag; empty=\r\n\r\n");

        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.EndsWith("empty=|theme=dark|token=abc==", response);
    }
}
