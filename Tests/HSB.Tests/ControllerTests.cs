// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using HSB.Routing;
using HSB.Auth;
using Xunit;

namespace HSB.Tests;

[Controller("/ctl")]
public class BindingController
{
    [Get("/int/:id")]
    public void Int(Response res, [NamedParameter("id", true)] int id) => res.Send($"int {id}");

    [Get("/int/special")]
    public void Special(Response res) => res.Send("special");

    [Get("/optional")]
    public void Optional(Response res, [NamedParameter("page")] int page = 7, [NamedParameter("q")] string? q = null) =>
        res.Send($"{page} {q ?? "-"}");

    [Get("/typed")]
    public void Typed(Response res, [NamedParameter("d")] double d, [NamedParameter("g")] Guid? g, [NamedParameter("day")] DayOfWeek day) =>
        res.Send($"{d.ToString(CultureInfo.InvariantCulture)} {g?.ToString() ?? "-"} {day}");

    [Get("/name/:name")]
    public void Name(Response res, [NamedParameter("name")] string name) => res.Send(name);

    [Post("/body")]
    public void Body(Request req, [NamedParameter("name", true, true)] string name, [NamedParameter("age", body: true)] int age,
        Response res, [NamedParameter("tags", body: true)] string[]? tags = null) =>
        res.Send($"{name} {age} {string.Join('+', tags ?? [])}");

    [Get("/guarded")]
    [RequireAuth]
    public void Guarded(Response res, [NamedParameter("id", true)] int id) => res.Send("never");

    [Get("/both")]
    [Post("/both")]
    public void Both(Request req, Response res) => res.Send(req.Method.ToString());
}

public abstract class ControllerBase
{
    private Request request = null!;
    protected string Path => request.Path;
}

[Controller("rooted/")]
public sealed class InheritingController : ControllerBase, IDisposable
{
    public static int Disposed;
    private Response res = null!;

    [Get("who")]
    public void Who() => res.Send(Path);

    public void Dispose() => Interlocked.Increment(ref Disposed);
}

[Controller("/")]
public class RootController
{
    [Get("/root-level")]
    public void Level(Response res) => res.Send("root level");
}

[Controller("/shared")]
public class SharedOne
{
    [Get("/one")]
    public void One(Response res) => res.Send("one");
}

[Controller("/shared")]
public class SharedTwo
{
    [Get("/two")]
    public void Two(Response res) => res.Send("two");

    [Get("/")]
    public void Index(Response res) => res.Send("index");
}

[Controller("/disabled", false)]
public class DisabledController
{
    [Get("/")]
    public void Index(Response res) => res.Send("should not exist");
}

public sealed class ControllerTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.HideBranding = true;
        config.Get("/minimal", (Configuration c, Response res, [NamedParameter("n")] int n) => res.Send($"n={n} {c.Port > 0}"));
    });

    private static async Task<(int Status, string Body)> Send(string method, string target, string body = "")
    {
        var reply = await Server.SendRawAsync($"{method} {target} HTTP/1.1\r\nHost: x\r\nContent-Length: {body.Length}\r\n\r\n{body}");
        return (TestServer.StatusOf(reply), reply.Split("\r\n\r\n", 2).ElementAtOrDefault(1) ?? "");
    }

    [Theory]
    [InlineData("/ctl/int/5", "int 5")]
    [InlineData("/ctl/int/5/", "int 5")]
    [InlineData("/ctl/int/special", "special")]
    [InlineData("/ctl/optional", "7 -")]
    [InlineData("/ctl/optional?page=2&q=x", "2 x")]
    [InlineData("/ctl/typed?d=1.5&day=friday&g=0f8fad5b-d9cb-469f-a165-70867728950e", "1.5 0f8fad5b-d9cb-469f-a165-70867728950e Friday")]
    [InlineData("/ctl/typed", "0 - Sunday")]
    [InlineData("/ctl/name/John%20Doe", "John Doe")]
    [InlineData("/ctl/name/a%2Fb", "a%2Fb")]
    [InlineData("/rooted/who", "/rooted/who")]
    [InlineData("/root-level", "root level")]
    [InlineData("/shared/one", "one")]
    [InlineData("/shared/two", "two")]
    [InlineData("/shared", "index")]
    [InlineData("/ctl/both", "Get")]
    [InlineData("/minimal?n=4", "n=4 True")]
    public async Task Get_IsRoutedAndBound(string target, string expected)
    {
        var (status, body) = await Send("GET", target);

        Assert.Equal((200, expected), (status, body));
    }

    [Theory]
    [InlineData("/ctl/int/abc", 400)]
    [InlineData("/ctl/typed?day=9", 400)]
    [InlineData("/ctl/typed?d=1,5", 400)]
    [InlineData("/ctlx/int/5", 404)]
    [InlineData("/ctl//int/5", 404)]
    [InlineData("/disabled", 404)]
    [InlineData("/ctl/guarded", 401)]
    public async Task Get_IsRefused(string target, int expected) => Assert.Equal(expected, (await Send("GET", target)).Status);

    [Theory]
    [InlineData("{\"name\":\"ada\",\"age\":36,\"tags\":[\"a\",\"b\"]}", 200, "ada 36 a+b")]
    [InlineData("{\"name\":\"ada\",\"age\":\"36\"}", 200, "ada 36 ")]
    [InlineData("{\"name\":\"ada\"}", 200, "ada 0 ")]
    [InlineData("{\"age\":3}", 400, null)]
    [InlineData("{\"name\":\"ada\",\"age\":\"old\"}", 400, null)]
    [InlineData("{\"name\":5}", 400, null)]
    [InlineData("[1]", 400, null)]
    [InlineData("not json", 400, null)]
    [InlineData("", 400, null)]
    public async Task BodyValues_AreBoundFromJson(string json, int status, string? expected)
    {
        var reply = await Send("POST", "/ctl/body", json);

        Assert.Equal(status, reply.Status);
        if (expected != null) Assert.Equal(expected, reply.Body);
    }

    [Fact]
    public async Task ADisposableController_IsDisposedAfterTheRequest()
    {
        var before = InheritingController.Disposed;

        await Send("GET", "/rooted/who");

        for (var i = 0; i < 50 && InheritingController.Disposed == before; i++) await Task.Delay(20);
        Assert.True(InheritingController.Disposed > before);
    }
}

// Invalid on purpose: kept out of discovery, since one bad controller stops every server that finds it.
[Controller("/bad", AutoDiscover = false)]
public class UnsupportedParameterController
{
    [Get("/")]
    public void Index(int id) { }
}

[Controller("/bad", AutoDiscover = false)]
public class AsyncVoidController
{
    [Get("/")]
    public async void Index() => await Task.Yield();
}

[Controller("/bad", AutoDiscover = false)]
public class ReturningController
{
    [Get("/")]
    public string Index() => "ignored";
}

[Controller("/bad", AutoDiscover = false)]
public class StaticRouteController
{
    [Get("/")]
    public static void Index(Response res) { }
}

[Controller("/bad", AutoDiscover = false)]
public class NoConstructorController(string name)
{
    [Get("/")]
    public void Index(Response res) => res.Send(name);
}

[Controller("/bad", AutoDiscover = false)]
public class DuplicateRouteController
{
    [Get("/:id")]
    public void One(Response res) { }

    [Get("/:name/")]
    public void Two(Response res) { }
}

[Controller("/bad", AutoDiscover = false)]
public class StreamedBodyValueController
{
    [Post("/")]
    [StreamBody]
    public void Index([NamedParameter("a", body: true)] string a) { }
}

[Controller("/by-hand", AutoDiscover = false)]
public class AddedController
{
    [Get("/")]
    public void Index(Response res) => res.Send("added by hand");
}

public sealed class ControllerRegistrationTests
{
    [Theory]
    [InlineData(typeof(UnsupportedParameterController), "NamedParameter")]
    [InlineData(typeof(AsyncVoidController), "async void")]
    [InlineData(typeof(ReturningController), "void, Task or ValueTask")]
    [InlineData(typeof(StaticRouteController), "static")]
    [InlineData(typeof(NoConstructorController), "parameterless constructor")]
    [InlineData(typeof(DuplicateRouteController), "Two controller routes")]
    [InlineData(typeof(StreamedBodyValueController), "StreamBody")]
    public void AControllerThatCannotWork_StopsTheServerAtStart(Type controller, string reason)
    {
        var config = new Configuration {HideBranding = true, DiscoverControllers = false, Port = (ushort) TestServer.GetFreePort()};
        config.AddController(controller);

        var error = Assert.Throws<InvalidOperationException>(() => new Server(config));

        Assert.Contains(reason, error.Message);
        Assert.Contains(controller.Name, error.Message);
    }

    [Fact]
    public void ABadMinimalHandler_IsRefusedAtRegistration()
    {
        var config = new Configuration {HideBranding = true, DiscoverControllers = false, Port = (ushort) TestServer.GetFreePort()};
        config.Get("/x", (int id) => { });

        Assert.Throws<InvalidOperationException>(() => new Server(config));
    }

    [Fact]
    public async Task WithoutDiscovery_OnlyTheAddedControllersAreServed()
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.DiscoverControllers = false;
            config.AddController<AddedController>();
        });

        Assert.Contains("added by hand", await server.SendRawAsync("GET /by-hand HTTP/1.1\r\nHost: x\r\n\r\n"));
        Assert.Equal(404, TestServer.StatusOf(await server.SendRawAsync("GET /shared/one HTTP/1.1\r\nHost: x\r\n\r\n")));
    }

    [Fact]
    public void AddController_WantsAMarkedClass() => Assert.Throws<ArgumentException>(() => new Configuration().AddController<ControllerTests>());
}
