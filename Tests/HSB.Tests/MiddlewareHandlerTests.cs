// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Auth;
using HSB.Routing;
using HSB.Constants;
using Xunit;

namespace HSB.Tests;

/// <summary>What replaced the module system: fixed steps for the built-in features, middleware for everything else.</summary>
public sealed class MiddlewareHandlerTests
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class Audited : Attribute;

    [Controller("/items", AutoDiscover = false)]
    public sealed class ItemsController
    {
        [Get("/:id")]
        [Audited]
        public void One(Response res) => res.Send("item");
    }

    private static string Get(string path) => $"GET {path} HTTP/1.1\r\nHost: x\r\n\r\n";

    [Fact]
    public async Task Middleware_SeesTheHandlerAndItsAttributes()
    {
        var server = TestServer.Start(config =>
        {
            config.Use(async (context, next) =>
            {
                var audited = context.Handler?.GetCustomAttributes(typeof(Audited), false).Length > 0;
                context.Response.SetHeader("X-Handler", context.Handler == null ? "none" : audited ? "audited" : "plain");
                context.Response.SetHeader("X-Id", context.Request.Parameters.GetValueOrDefault("id") ?? "-");
                await next();
            });
            config.AddController<ItemsController>();
            config.Get("/plain", (Response res) => res.Send("plain"));
        });

        var audited = await server.SendRawAsync(Get("/items/7"));
        Assert.Contains("X-Handler: audited", audited);
        Assert.Contains("X-Id: 7", audited);
        Assert.Contains("X-Handler: plain", await server.SendRawAsync(Get("/plain")));
        Assert.Contains("X-Handler: none", await server.SendRawAsync(Get("/missing")));
    }

    [Fact]
    public async Task RequireAuth_CannotBeSwitchedOffByAnOldConfigurationFile()
    {
        var server = TestServer.Start(config =>
        {
            Assert.NotNull(new Configuration("""{ "EnabledModules": [] }"""));
            config.Get("/secret", [RequireAuth] (Response res) => res.Send("SECRET"));
        });

        Assert.Equal(401, TestServer.StatusOf(await server.SendRawAsync(Get("/secret"))));
    }

    [Fact]
    public async Task ARefusedAddress_DoesNotReachTheMiddleware()
    {
        var reached = false;
        var server = TestServer.Start(config =>
        {
            config.BlockMode = BlockMode.BanList;
            config.PermanentIpList.Add("127.0.0.1");
            config.PermanentIpList.Add("::ffff:127.0.0.1");
            config.Use(async (_, next) =>
            {
                reached = true;
                await next();
            });
            config.Get("/ping", (Response res) => res.Send("pong"));
        });

        var response = await server.SendRawAsync(Get("/ping"));

        Assert.Equal(403, TestServer.StatusOf(response));
        Assert.Contains("X-Content-Type-Options: nosniff", response);
        Assert.False(reached);
    }
}
