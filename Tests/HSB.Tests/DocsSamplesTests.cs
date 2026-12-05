// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.Json;
using HSB.Tests.Samples;
using Xunit;

namespace HSB.Tests;

/// <summary>Runs the code shown in the developer documentation and checks what the pages say it does.</summary>
public sealed class DocsSamplesTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        CoreSamples.MinimalRoutes(config);
        CoreSamples.RequestAccess(config);
        CoreSamples.RequestBodies(config);
        CoreSamples.RequestForms(config);
        CoreSamples.ResponseKinds(config);
        CoreSamples.CookiesAndHeaders(config);
    });

    private static async Task<HttpReply> Send(string request)
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);
        await client.SendAsync(request);
        return (await client.ReadReplyAsync())!;
    }

    private static string Get(string path, string extra = "") => $"GET {path} HTTP/1.1\r\nHost: x\r\n{extra}\r\n";

    private static string PostJson(string path, string json, string contentType = "application/json") =>
        $"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: {contentType}\r\nContent-Length: {Encoding.UTF8.GetByteCount(json)}\r\n\r\n{json}";

    // ---- routing ---------------------------------------------------------------------------------

    [Fact]
    public async Task MinimalRoutes_BehaveAsDocumented()
    {
        var health = await Send(Get("/health"));
        Assert.Equal(200, health.Status);
        Assert.Equal("ok", JsonDocument.Parse(health.Body).RootElement.GetProperty("status").GetString());

        Assert.Equal(401, (await Send(PostJson("/login", "{\"user\":\"bob\"}"))).Status);
        Assert.Equal(200, (await Send(PostJson("/login", "{\"user\":\"admin\"}"))).Status);
        Assert.Equal("done", (await Send(Get("/slow"))).Body);
    }

    [Fact]
    public async Task Controller_RoutesAndRouteParameters()
    {
        var list = await Send(Get("/api/users/"));
        Assert.Equal(200, list.Status);
        Assert.Contains("Ada", list.Body);

        var one = await Send(Get("/api/users/2"));
        Assert.Equal("Grace", JsonDocument.Parse(one.Body).RootElement.GetProperty("name").GetString());

        Assert.Equal(404, (await Send(Get("/api/users/99"))).Status);
        Assert.Equal(201, (await Send("POST /api/users/ HTTP/1.1\r\nHost: x\r\nContent-Length: 0\r\n\r\n")).Status);
    }

    [Fact]
    public async Task Controller_TypedParametersAndFieldInjection()
    {
        var reply = await Send(Get("/api/reports/2024"));

        Assert.Equal(200, reply.Status);
        var json = JsonDocument.Parse(reply.Body).RootElement;
        Assert.Equal(2024, json.GetProperty("year").GetInt32());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("requestedFrom").GetString()));
    }

    [Fact]
    public async Task Controller_ValuesAsParameters()
    {
        var found = JsonDocument.Parse((await Send(Get("/api/search/books?page=2"))).Body).RootElement;
        Assert.Equal(("books", 2, 20), (found.GetProperty("category").GetString(), found.GetProperty("page").GetInt32(), found.GetProperty("size").GetInt32()));

        Assert.Equal(201, (await Send(PostJson("/api/search", "{\"text\":\"ada\",\"tags\":[\"a\"]}"))).Status);
        Assert.Equal(400, (await Send(PostJson("/api/search", "{}"))).Status);
    }

    // ---- requests ----------------------------------------------------------------------------------

    [Fact]
    public async Task RequestBasics_ExposeMethodPathQueryHeadersAndClient()
    {
        var reply = await Send(Get("/inspect?page=7", "User-Agent: docs-test\r\n"));

        var json = JsonDocument.Parse(reply.Body).RootElement;
        Assert.Equal("Get", json.GetProperty("method").GetString());
        Assert.Equal("/inspect", json.GetProperty("path").GetString());
        Assert.Equal("7", json.GetProperty("page").GetString());
        Assert.Equal("docs-test", json.GetProperty("agent").GetString());
        Assert.NotEmpty(json.GetProperty("from").GetString()!);

        Assert.Equal("1", JsonDocument.Parse((await Send(Get("/inspect"))).Body).RootElement.GetProperty("page").GetString());
    }

    [Fact]
    public async Task JsonBodies_AreValidatedAsDocumented()
    {
        var ok = await Send(PostJson("/orders", "{\"Product\":\"book\",\"Quantity\":3}"));
        Assert.Equal(201, ok.Status);
        Assert.Equal("book", JsonDocument.Parse(ok.Body).RootElement.GetProperty("accepted").GetString());

        Assert.Equal(400, (await Send(PostJson("/orders", "{\"Product\":\"book\",\"Quantity\":0}"))).Status);
        Assert.Equal(415, (await Send(PostJson("/orders", "x", "text/plain"))).Status);
    }

    [Fact]
    public async Task FormsAndCookies_AreReadAsDocumented()
    {
        var body = "name=Ada+Lovelace";
        var reply = await Send($"POST /contact HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-www-form-urlencoded\r\nCookie: theme=dark\r\nContent-Length: {body.Length}\r\n\r\n{body}");

        Assert.Equal("Hello Ada Lovelace (dark)", reply.Body);
    }

    // ---- responses ----------------------------------------------------------------------------------

    [Fact]
    public async Task ResponseKinds_ProduceTheDocumentedStatusAndHeaders()
    {
        Assert.Equal("plain text", (await Send(Get("/text"))).Body);
        Assert.Contains("<h1>Hello</h1>", (await Send(Get("/html"))).Body);

        var created = await Send(Get("/created"));
        Assert.Equal(201, created.Status);
        Assert.Equal("/items/42", created.Header("Location"));

        var moved = await Send(Get("/old"));
        Assert.Equal(301, moved.Status);
        Assert.Equal("/new", moved.Header("Location"));

        Assert.Equal(204, (await Send(Get("/nothing"))).Status);
    }

    [Fact]
    public async Task Cookies_AreWrittenWithTheirAttributes()
    {
        var reply = await Send(Get("/preferences"));

        var setCookie = reply.Head.Split("\r\n").Single(l => l.StartsWith("Set-Cookie: theme=", StringComparison.Ordinal));
        Assert.Contains("HttpOnly", setCookie);
        Assert.Contains("Secure", setCookie);
        Assert.Contains("SameSite=Lax", setCookie);
        Assert.Equal("no-store", reply.Header("Cache-Control"));
    }

    // ---- configuration -------------------------------------------------------------------------------

    [Fact]
    public void ConfigurationJson_RoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), "hsb-docs-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new Configuration { Port = 8123 }.SaveToJson(path);

            var loaded = Configuration.LoadFromJson(path);

            Assert.Equal(8123, loaded.Port);
            Assert.True(loaded.Http.EnableKeepAlive);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConfigurationInCode_SampleCompilesAndRuns()
    {
        CoreSamples.ConfigurationInCode();
    }
}
