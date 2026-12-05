// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using HSB;
using HSB.Auth;
using HSB.Components.WebSockets;
using HSB.OpenApi.Attributes;
using HSB.Routing;

namespace HSB.Tests.Samples;

// Each example in both routing styles: StyleSamplesTests checks that the two behave the same.

public sealed record Stock(string Code, int Quantity);

public static class MinimalStyleSamples
{
    public static void Hello(Configuration config)
    {
        #region docs:hello-minimal
        config.Get("/hello", (Request req, Response res) =>
        {
            var name = req.Parameters.GetValueOrDefault("name", "world");
            res.Send($"Hello, {name}");
        });
        #endregion
    }

    public static void Crud(Configuration config)
    {
        #region docs:crud-minimal
        var notes = new ConcurrentDictionary<int, string>();
        var lastId = 0;

        config.Get("/notes", (Response res) => res.Json(notes));

        config.Get("/notes/:id", ([NamedParameter("id")] int id, Response res) =>
        {
            if (notes.TryGetValue(id, out var text)) res.Json(new { id, text });
            else res.Json(new { error = "not found" }, 404);
        });

        config.Post("/notes", ([NamedParameter("text", required: true, body: true)] string text, Response res) =>
        {
            var id = Interlocked.Increment(ref lastId);
            notes[id] = text;
            res.SetHeader("Location", $"/notes/{id}");
            res.Json(new { id, text }, 201);
        });

        config.Put("/notes/:id", ([NamedParameter("id")] int id,
            [NamedParameter("text", required: true, body: true)] string text, Response res) =>
        {
            if (!notes.ContainsKey(id)) res.Json(new { error = "not found" }, 404);
            else res.Json(new { id, text = notes[id] = text });
        });

        config.Delete("/notes/:id", ([NamedParameter("id")] int id, Response res) =>
            res.SendCode(notes.TryRemove(id, out _) ? 204 : 404));
        #endregion
    }

    public static void Query(Configuration config)
    {
        #region docs:query-minimal
        // GET /catalog?search=pen&page=2&inStock=true
        config.Get("/catalog", ([NamedParameter("search", required: true)] string search,
            [NamedParameter("page")] int page = 1,
            [NamedParameter("inStock")] bool? inStock = null,
            Response res = null!) =>
        {
            res.Json(new { search, page, inStock });
        });
        #endregion
    }

    public static void Headers(Configuration config)
    {
        #region docs:headers-minimal
        config.Get("/client", (Request req, Response res) =>
        {
            var language = req.Headers.GetValueOrDefault("Accept-Language", "en");
            var theme = req.Cookies.GetValueOrDefault("theme", "light");

            res.SetHeader("Cache-Control", "no-store");
            res.Json(new { language, theme });
        });
        #endregion
    }

    public static void Redirect(Configuration config)
    {
        #region docs:redirect-minimal
        config.Get("/shop/old", (Response res) => res.Redirect("/shop/new", 301));

        config.Get("/shop/new", (Response res) => res.SendHtmlContent("<h1>The new shop</h1>"));

        config.Get("/shop/export", (Response res) =>
        {
            var csv = "id,name\n1,pen\n"u8.ToArray();
            res.SendFile(csv, "text/csv", customHeaders: new Dictionary<string, string>
            {
                ["Content-Disposition"] = "attachment; filename=\"products.csv\""
            });
        });
        #endregion
    }

    public static void Roles(Configuration config)
    {
        #region docs:roles-minimal
        config.Get("/office/profile", [RequireAuth] (Request req, Response res) =>
        {
            var caller = req.GetAuthContext()!;
            res.Json(new { caller.Username, caller.Roles });
        });

        config.Delete("/office/archive", [RequireAuth(AuthType.Bearer, Roles = ["admin"])] (Response res) =>
        {
            res.SendCode(204);
        });
        #endregion
    }

    public static void Login(Configuration config)
    {
        #region docs:login-minimal
        config.Post("/account/login", ([NamedParameter("username", required: true, body: true)] string username,
            [NamedParameter("password", required: true, body: true)] string password, Request req, Response res) =>
        {
            if (!MyUsers.PasswordIsRight(username, password))          // your own check
            {
                res.Json(new { error = "wrong user name or password" }, 401);
                return;
            }

            var session = req.RegenerateSession();                     // a new id for who has just logged in
            session.SetAttribute("user", username);
            res.Json(new { username });
        });

        config.Get("/account/me", [RequireAuth(AuthType.Custom)] (Request req, Response res) =>
            res.Json(new { username = req.GetAuthContext()!.Username }));

        config.Post("/account/logout", (Request req, Response res) =>
        {
            req.DestroySession();
            res.SendCode(204);
        });
        #endregion
    }

    public static void Cart(Configuration config)
    {
        #region docs:cart-minimal
        config.Post("/cart", ([NamedParameter("item", required: true, body: true)] string item, Request req, Response res) =>
        {
            var session = req.GetSession();
            var items = session.GetAttribute<List<string>>("items") ?? [];
            items = [.. items, item];                       // a new list: two requests may run at once
            session.SetAttribute("items", items);
            res.Json(items);
        });

        config.Get("/cart", (Request req, Response res) =>
            res.Json(req.GetSession().GetAttribute<List<string>>("items") ?? []));
        #endregion
    }

    public static void RawUpload(Configuration config)
    {
        #region docs:raw-upload-minimal
        config.Put("/incoming/:name", [StreamBody(MaxBytes = 100 * 1024 * 1024)] async (Request req, Response res) =>
        {
            // never build a path from the client's name: here it is only reported back
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            await using var file = File.Create(path);
            await req.BodyStream.CopyToAsync(file);
            res.Json(new { name = req.Parameters["name"], bytes = file.Length }, 201);
        });
        #endregion
    }

    public static void Progress(Configuration config)
    {
        #region docs:progress-minimal
        config.Get("/report", async (Response res) =>
        {
            await res.InitStream("text/plain");
            for (var step = 1; step <= 3; step++)
            {
                await res.AddStreamChunk($"step {step} of 3\n");
                await Task.Delay(100);                      // the slow work
            }

            await res.EndStream();
        });
        #endregion
    }

    public static void Room(Configuration config)
    {
        #region docs:room-minimal
        config.WebSocket("/room/live", socket =>
        {
            socket.OnOpen(() => socket.Send("welcome"));
            socket.OnMessage(message => socket.Broadcast($"said: {message.Text}"));
        });
        #endregion
    }

    public static void Documented(Configuration config)
    {
        #region docs:documented-minimal
        config.Get("/stock/:code",
            [ApiSummary("Stock of one product")]
            [ApiResponse(200, "The quantity available", typeof(Stock))]
            [ApiResponse(404, "Unknown product")]
            ([NamedParameter("code")] string code, Response res) =>
            {
                if (code == "pen") res.Json(new Stock(code, 12));
                else res.SendCode(404);
            });
        #endregion
    }
}

#region docs:hello-controller
[Controller("/hello")]
public class HelloController
{
    [Get("/")]
    public void Greet(Request req, Response res)
    {
        var name = req.Parameters.GetValueOrDefault("name", "world");
        res.Send($"Hello, {name}");
    }
}
#endregion

#region docs:crud-controller
[Controller("/notes")]
public class NotesController
{
    // a controller is created for every request: what must last is static (or lives in a service of yours)
    private static readonly ConcurrentDictionary<int, string> Notes = new();
    private static int lastId;

    [Get("/")]
    public void List(Response res) => res.Json(Notes);

    [Get("/:id")]
    public void Read([NamedParameter("id")] int id, Response res)
    {
        if (Notes.TryGetValue(id, out var text)) res.Json(new { id, text });
        else res.Json(new { error = "not found" }, 404);
    }

    [Post("/")]
    public void Create([NamedParameter("text", required: true, body: true)] string text, Response res)
    {
        var id = Interlocked.Increment(ref lastId);
        Notes[id] = text;
        res.SetHeader("Location", $"/notes/{id}");
        res.Json(new { id, text }, 201);
    }

    [Put("/:id")]
    public void Update([NamedParameter("id")] int id,
        [NamedParameter("text", required: true, body: true)] string text, Response res)
    {
        if (!Notes.ContainsKey(id)) res.Json(new { error = "not found" }, 404);
        else res.Json(new { id, text = Notes[id] = text });
    }

    [Delete("/:id")]
    public void Remove([NamedParameter("id")] int id, Response res) =>
        res.SendCode(Notes.TryRemove(id, out _) ? 204 : 404);
}
#endregion

#region docs:query-controller
[Controller("/catalog")]
public class CatalogController
{
    // GET /catalog?search=pen&page=2&inStock=true
    [Get("/")]
    public void Find(Response res,
        [NamedParameter("search", required: true)] string search,
        [NamedParameter("page")] int page = 1,
        [NamedParameter("inStock")] bool? inStock = null)
    {
        res.Json(new { search, page, inStock });
    }
}
#endregion

#region docs:headers-controller
[Controller("/client")]
public class ClientController
{
    [Get("/")]
    public void Describe(Request req, Response res)
    {
        var language = req.Headers.GetValueOrDefault("Accept-Language", "en");
        var theme = req.Cookies.GetValueOrDefault("theme", "light");

        res.SetHeader("Cache-Control", "no-store");
        res.Json(new { language, theme });
    }
}
#endregion

#region docs:redirect-controller
[Controller("/shop")]
public class ShopController
{
    [Get("/old")]
    public void Old(Response res) => res.Redirect("/shop/new", 301);

    [Get("/new")]
    public void New(Response res) => res.SendHtmlContent("<h1>The new shop</h1>");

    [Get("/export")]
    public void Export(Response res)
    {
        var csv = "id,name\n1,pen\n"u8.ToArray();
        res.SendFile(csv, "text/csv", customHeaders: new Dictionary<string, string>
        {
            ["Content-Disposition"] = "attachment; filename=\"products.csv\""
        });
    }
}
#endregion

#region docs:roles-controller
[Controller("/office")]
public class OfficeController
{
    [Get("/profile")]
    [RequireAuth]
    public void Profile(Request req, Response res)
    {
        var caller = req.GetAuthContext()!;
        res.Json(new { caller.Username, caller.Roles });
    }

    [Delete("/archive")]
    [RequireAuth(AuthType.Bearer, Roles = ["admin"])]
    public void EmptyArchive(Response res) => res.SendCode(204);
}
#endregion

#region docs:login-controller
[Controller("/account")]
public class AccountController
{
    [Post("/login")]
    public void Login([NamedParameter("username", required: true, body: true)] string username,
        [NamedParameter("password", required: true, body: true)] string password, Request req, Response res)
    {
        if (!MyUsers.PasswordIsRight(username, password))          // your own check
        {
            res.Json(new { error = "wrong user name or password" }, 401);
            return;
        }

        var session = req.RegenerateSession();                     // a new id for who has just logged in
        session.SetAttribute("user", username);
        res.Json(new { username });
    }

    [Get("/me")]
    [RequireAuth(AuthType.Custom)]
    public void Me(Request req, Response res) => res.Json(new { username = req.GetAuthContext()!.Username });

    [Post("/logout")]
    public void Logout(Request req, Response res)
    {
        req.DestroySession();
        res.SendCode(204);
    }
}
#endregion

/// <summary>Stands for the user store of the application in the login examples.</summary>
public static class MyUsers
{
    public static bool PasswordIsRight(string username, string password) => username == "ada" && password == "correct horse";
}

#region docs:cart-controller
[Controller("/cart")]
public class CartController
{
    [Post("/")]
    public void Add([NamedParameter("item", required: true, body: true)] string item, Request req, Response res)
    {
        var session = req.GetSession();
        var items = session.GetAttribute<List<string>>("items") ?? [];
        items = [.. items, item];                   // a new list: two requests may run at once
        session.SetAttribute("items", items);
        res.Json(items);
    }

    [Get("/")]
    public void Show(Request req, Response res) =>
        res.Json(req.GetSession().GetAttribute<List<string>>("items") ?? []);
}
#endregion

#region docs:raw-upload-controller
[Controller("/incoming")]
public class IncomingController
{
    [Put("/:name")]
    [StreamBody(MaxBytes = 100 * 1024 * 1024)]
    public async Task Receive(Request req, Response res)
    {
        // never build a path from the client's name: here it is only reported back
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await using var file = File.Create(path);
        await req.BodyStream.CopyToAsync(file);
        res.Json(new { name = req.Parameters["name"], bytes = file.Length }, 201);
    }
}
#endregion

#region docs:progress-controller
[Controller("/report")]
public class ReportStreamController
{
    [Get("/")]
    public async Task Build(Response res)
    {
        await res.InitStream("text/plain");
        for (var step = 1; step <= 3; step++)
        {
            await res.AddStreamChunk($"step {step} of 3\n");
            await Task.Delay(100);                  // the slow work
        }

        await res.EndStream();
    }
}
#endregion

#region docs:room-controller
[Controller("/room")]
public class RoomController
{
    [Ws("/live")]
    public void Live(WebSocketConnection socket)
    {
        socket.OnOpen(() => socket.Send("welcome"));
        socket.OnMessage(message => socket.Broadcast($"said: {message.Text}"));
    }
}
#endregion

#region docs:documented-controller
[Controller("/stock")]
public class StockController
{
    [Get("/:code")]
    [ApiSummary("Stock of one product")]
    [ApiResponse(200, "The quantity available", typeof(Stock))]
    [ApiResponse(404, "Unknown product")]
    public void Read([NamedParameter("code")] string code, Response res)
    {
        if (code == "pen") res.Json(new Stock(code, 12));
        else res.SendCode(404);
    }
}
#endregion
