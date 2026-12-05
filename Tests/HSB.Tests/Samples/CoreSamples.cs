// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB;
using HSB.Routing;

namespace HSB.Tests.Samples;

public static class CoreSamples
{
    public static void ConfigurationInCode()
    {
        #region docs:config-code
        var config = new Configuration
        {
            Port = 8080,
            StaticFolderPath = "./www",     // files served when no route matches
            HideBranding = true             // no logo at startup
        };

        config.Http.MaxBodySizeBytes = 8 * Configuration.MEGABYTE;
        config.Http.KeepAliveTimeoutSeconds = 30;
        config.Upload.MaxParts = 100;
        config.Compression.Enabled = true;
        config.WebSockets.MaxMessagesPerSecond = 100;
        config.Security.RateLimit.Enabled = true;
        config.Security.RateLimit.PermitLimit = 300;

        config.AddCustomGlobalHeader("X-Powered-By", "my-app");   // added to every response
        #endregion
    }

    public static void ConfigurationFromJson()
    {
        #region docs:config-json
        // 1. write a complete file with the current defaults, 2. edit it, 3. load it
        new Configuration { Port = 8080 }.SaveToJson("hsb.json");

        var config = Configuration.LoadFromJson("hsb.json");
        #endregion
    }

    public static void MinimalRoutes(Configuration config)
    {
        #region docs:routing-minimal
        config.Get("/health", (Request req, Response res) =>
        {
            res.Json(new { status = "ok", uptime = Environment.TickCount64 });
        });

        config.Post("/login", (Request req, Response res) =>
        {
            if (!req.Body.Contains("admin"))
            {
                res.Json(new { error = "invalid_credentials" }, 401);
                return;
            }

            res.Json(new { token = Guid.NewGuid() });
        });

        // an async handler: return a Task and await freely
        config.Get("/slow", async (Request req, Response res) =>
        {
            await Task.Delay(100);
            res.Send("done");
        });
        #endregion
    }

    public static void RouteParameters(Configuration config)
    {
        #region docs:routing-parameters
        // the value is in req.Parameters...
        config.Get("/users/:id", (Request req, Response res) => res.Send($"User {req.Parameters["id"]}"));

        // ...or arrives typed: /orders/abc is answered with 400 before the handler runs
        config.Delete("/orders/:id", ([NamedParameter("id")] int id, Response res) => res.Send($"Order {id} deleted"));
        #endregion
    }

    public static void RequestAccess(Configuration config)
    {
        #region docs:request-basics
        config.Get("/inspect", (Request req, Response res) =>
        {
            var method = req.Method;                          // HttpMethod.Get
            var path = req.Path;                              // "/inspect"
            var page = req.Parameters.GetValueOrDefault("page", "1");     // ?page=2
            var agent = req.Headers.GetValueOrDefault("User-Agent", "");
            var from = req.ClientIp;

            res.Json(new { method = method.ToString(), path, page, agent, from });
        });
        #endregion
    }

    public static void RequestBodies(Configuration config)
    {
        #region docs:request-body
        config.Post("/orders", (Request req, Response res) =>
        {
            if (!req.IsJson())
            {
                res.Json(new { error = "expected application/json" }, 415);
                return;
            }

            var order = JsonSerializer.Deserialize<OrderDto>(req.Body);
            if (order is null || order.Quantity <= 0)
            {
                res.Json(new { error = "quantity must be positive" }, 400);
                return;
            }

            res.Json(new { accepted = order.Product, order.Quantity }, 201);
        });
        #endregion
    }

    public static void RequestForms(Configuration config)
    {
        #region docs:request-form
        config.Post("/contact", (Request req, Response res) =>
        {
            var form = req.GetFormData();                       // application/x-www-form-urlencoded
            var name = form.Get("name");                        // decoded; "" when the field is absent
            var theme = req.Cookies.GetValueOrDefault("theme", "light");

            res.Send($"Hello {name} ({theme})");
        });
        #endregion
    }

    public sealed record OrderDto(string Product, int Quantity);

    public static void ResponseKinds(Configuration config)
    {
        #region docs:response-kinds
        config.Get("/text", (Request req, Response res) => res.Send("plain text"));

        config.Get("/html", (Request req, Response res) => res.SendHtmlContent("<h1>Hello</h1>"));

        config.Get("/created", (Request req, Response res) =>
        {
            res.SetHeader("Location", "/items/42");
            res.Json(new { id = 42 }, 201);
        });

        config.Get("/old", (Request req, Response res) => res.Redirect("/new", 301));

        config.Get("/nothing", (Request req, Response res) => res.SendCode(204));

        config.Get("/download", (Request req, Response res) =>
        {
            // ETag, Last-Modified, Range and If-None-Match are handled for you
            res.SendFile("/var/data/report.pdf");
        });
        #endregion
    }

    public static void CookiesAndHeaders(Configuration config)
    {
        #region docs:response-cookies
        config.Get("/preferences", (Request req, Response res) =>
        {
            var cookie = new Cookie("theme", "dark")
            {
                Path = "/",
                HttpOnly = true,
                Secure = true,
                SameSitePolicy = Cookie.SameSite.Lax,
                Expires = DateTime.UtcNow.AddDays(30)
            };

            res.AddCookie(cookie.ToString());
            res.SetHeader("Cache-Control", "no-store");
            res.Send("saved");
        });
        #endregion
    }
}

#region docs:controller-basic
[Controller("/api/users")]
public class UsersController
{
    private static readonly Dictionary<int, string> Users = new() { [1] = "Ada", [2] = "Grace" };

    [Get("/")]
    public void List(Request req, Response res) => res.Json(Users);

    [Get("/:id")]
    public void GetById(Request req, Response res)
    {
        var id = int.Parse(req.Parameters["id"]);          // route parameter
        if (!Users.TryGetValue(id, out var name))
        {
            res.Json(new { error = "not found" }, 404);
            return;
        }

        res.Json(new { id, name });
    }

    [Post("/")]
    public void Create(Request req, Response res) => res.Json(new { created = true }, 201);
}
#endregion

#region docs:controller-values
[Controller("/api/search")]
public class SearchController : IDisposable
{
    // GET /api/search/books?page=2        -> category "books", page 2, size 20
    [Get("/:category")]
    public void Find(Response res,
        [NamedParameter("category")] string category,
        [NamedParameter("page")] int page = 1,
        [NamedParameter("size")] int? size = null) =>
        res.Json(new { category, page, size = size ?? 20 });

    // POST /api/search  {"text":"ada","tags":["a","b"]}
    [Post("/")]
    public void Save(Response res,
        [NamedParameter("text", required: true, body: true)] string text,
        [NamedParameter("tags", body: true)] string[]? tags = null) =>
        res.Json(new { text, tags = tags ?? [] }, 201);

    // a disposable controller is disposed when its request is over
    public void Dispose()
    {
    }
}
#endregion

#region docs:controller-injection
[Controller("/api/reports")]
public class ReportsController
{
    // Request and Response can also be injected into fields...
    private Request req = null!;
    private Response res = null!;

    // ...and typed route parameters into the method signature
    [Get("/:year")]
    public void ForYear([NamedParameter("year", required: true)] int year)
    {
        res.Json(new { year, requestedFrom = req.ClientIp });
    }
}
#endregion
