// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace HSB.Tests;

public sealed class HeaderInjectionTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        // A typical application mistake: reflecting user input into a redirect / header.
        config.Get("/redir", (Request req, Response res) => res.Redirect(req.Parameters["to"]));
        config.Get("/hdr", (Request req, Response res) =>
        {
            res.SetHeader("X-Reflect", req.Parameters["v"]);
            res.Send("ok");
        });
        config.Get("/cookie", (Request req, Response res) =>
        {
            res.AddCookie("a=" + req.Parameters["v"]);
            res.Send("ok");
        });
    });

    private const string Payload = "%0d%0aSet-Cookie:%20evil=1%0d%0aX-Injected:%20yes";

    [Theory]
    [InlineData("/redir?to=/x" + Payload)]
    [InlineData("/hdr?v=a" + Payload)]
    [InlineData("/cookie?v=a" + Payload)]
    public async Task CrLfInUserInput_NeverInjectsHeaders(string target)
    {
        var response = await Server.SendRawAsync($"GET {target} HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = response.Split("\r\n\r\n", 2)[0];

        Assert.DoesNotContain("\r\nX-Injected:", head);
        Assert.DoesNotContain("\r\nSet-Cookie: evil=1", head);
        Assert.DoesNotContain("evil=1\r\n", head);
    }
}

public sealed class HttpDateTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
        config.Get("/now", (Request req, Response res) => res.Send("ok")));

    [Theory]
    [InlineData("Date")]
    [InlineData("Last-Modified")]
    public async Task DatesOfAResponse_AreInUtc(string header)
    {
        var response = await Server.SendRawAsync("GET /now HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        var value = Regex.Match(response, $"\r\n{header}: ([^\r]*)\r\n").Groups[1].Value;

        // "R" is the HTTP date format; it says GMT, so the time has to be GMT whatever the zone of the machine
        var date = DateTime.ParseExact(value, "R", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        Assert.InRange(date, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }
}

public sealed class SessionTests
{
    private static Session Live() => new(DateTimeOffset.UtcNow.AddHours(1));
    private static Session Expired() => new(DateTimeOffset.UtcNow.AddHours(-1));

    [Fact]
    public void Token_IsRandom128BitHex()
    {
        var manager = new SessionManager();
        var tokens = Enumerable.Range(0, 200).Select(_ => manager.CreateSession(Live())).ToList();

        Assert.All(tokens, t => Assert.Matches("^[0-9a-f]{32}$", t));
        Assert.Equal(tokens.Count, tokens.Distinct().Count());
    }

    [Fact]
    public void ExpiredSession_IsNotValid_AndIsDropped()
    {
        var manager = new SessionManager();
        var token = manager.CreateSession(Expired());

        Assert.False(manager.IsValidSession(token));
        Assert.Equal(0, manager.Count);
        Assert.Throws<KeyNotFoundException>(() => manager.GetSession(token));
    }

    [Fact]
    public void Store_IsBounded()
    {
        var manager = new SessionManager { MaxSessions = 3 };

        for (var i = 0; i < 3; i++)
        {
            Assert.True(manager.TryCreateSession(Live(), out _));
        }

        Assert.False(manager.TryCreateSession(Live(), out var token));
        Assert.Equal(string.Empty, token);
        Assert.Equal(3, manager.Count);
    }

    [Fact]
    public void FullStore_ReclaimsExpiredSessions()
    {
        var manager = new SessionManager { MaxSessions = 2 };
        manager.CreateSession(Expired());
        manager.CreateSession(Expired());

        Assert.True(manager.TryCreateSession(Live(), out _));
    }

    [Fact]
    public void FullStore_DoesNotRescanOnEveryNewVisitor()
    {
        var manager = new SessionManager { MaxSessions = 50_000 };
        for (var i = 0; i < 50_000; i++) manager.CreateSession(Live());

        var started = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 3_000; i++) Assert.False(manager.TryCreateSession(Live(), out _));
        started.Stop();

        // Scanning 50,000 entries per call would take many seconds; rate-limited purges keep this near-instant.
        Assert.True(started.ElapsedMilliseconds < 1500, $"3000 refused sessions took {started.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void ConcurrentCreation_DoesNotCorruptTheStore()
    {
        var manager = new SessionManager { MaxSessions = int.MaxValue };

        Parallel.For(0, 20_000, _ => manager.CreateSession(Live()));

        Assert.Equal(20_000, manager.Count);
    }

    [Fact]
    public void Attributes_AreSafeToUse()
    {
        var session = Live();
        Assert.Null(session.GetAttribute<string>("missing"));
        session.SetAttribute("k", "v1");
        session.SetAttribute("k", "v2"); // used to throw on the second call
        Assert.Equal("v2", session.GetAttribute<string>("k"));
    }
}

public sealed class SessionCookieTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Get("/session", (Request req, Response res) =>
        {
            req.GetSession(); // sessions are created on first use, before the response is sent
            res.Send("pong");
        });
    });

    [Fact]
    public async Task RequestsThatNeverUseASession_GetNoCookie()
    {
        // (the global session store is shared with tests running in parallel, so its size cannot be asserted here)
        var response = await Server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.DoesNotContain("Set-Cookie: hsbst=", response);
    }

    [Fact]
    public async Task SessionCookie_IsHttpOnly_AndSameSite()
    {
        var response = await Server.SendRawAsync("GET /session HTTP/1.1\r\nHost: x\r\n\r\n");
        var cookie = response.Split("\r\n").First(l => l.StartsWith("Set-Cookie: hsbst=", StringComparison.Ordinal));

        Assert.Contains("HttpOnly", cookie);
        Assert.Contains("SameSite=Lax", cookie);
        Assert.Matches("hsbst=[0-9a-f]{32}", cookie);
    }

    [Fact]
    public async Task ValidSessionCookie_IsNotReissued()
    {
        var first = await Server.SendRawAsync("GET /session HTTP/1.1\r\nHost: x\r\n\r\n");
        var token = Regex.Match(first, "hsbst=([0-9a-f]{32})").Groups[1].Value;

        var second = await Server.SendRawAsync($"GET /session HTTP/1.1\r\nHost: x\r\nCookie: hsbst={token}\r\n\r\n");
        Assert.DoesNotContain("Set-Cookie: hsbst=", second);
    }

    [Fact]
    public void CookieExpires_IsInvariantGmt_AndFlagsOnlyWhenTrue()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("it-IT");
            var cookie = new Cookie("a", "b")
            {
                Expires = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                HttpOnly = false,
                Secure = false
            };

            var text = cookie.ToString();
            Assert.Contains("Expires=Wed, 02 Jan 2030 03:04:05 GMT", text);
            Assert.DoesNotContain("HttpOnly", text);
            Assert.DoesNotContain("Secure", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}

public sealed class ErrorPageTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Get("/boom", (Request req, Response res) =>
        {
            Fail("<script>alert('xss')</script> secret-internal-detail");
        });
    });

    private static void Fail(string message) => throw new InvalidOperationException(message);

    [Fact]
    public async Task InternalError_DoesNotLeakExceptionDetailsOrStackTrace()
    {
        var response = await Server.SendRawAsync("GET /boom HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(500, TestServer.StatusOf(response));
        Assert.DoesNotContain("secret-internal-detail", response);
        Assert.DoesNotContain("<script>alert", response);
        Assert.DoesNotContain("InvalidOperationException", response);
        Assert.DoesNotContain("   at ", response);
    }

    [Theory]
    [InlineData("//etc/passwd")]
    [InlineData("/\\etc\\passwd")]
    [InlineData("///etc/passwd")]
    public void AbsoluteLookingPaths_AreResolvedInsideTheRoot(string requestPath)
    {
        var root = Path.Combine(Path.GetTempPath(), "hsb-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (Utils.PathUtils.TryResolveUnderRoot(root, requestPath, out var resolved))
            {
                Assert.StartsWith(Path.GetFullPath(root), resolved, StringComparison.Ordinal);
                Assert.NotEqual("/etc/passwd", resolved);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void TryResolveUnderRoot_AllowsTheRootItself()
    {
        var root = Path.Combine(Path.GetTempPath(), "hsb-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.True(Utils.PathUtils.TryResolveUnderRoot(root, "/", out var resolved));
            Assert.Equal(Path.GetFullPath(root), resolved);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

public sealed class VersionDisclosureTests
{
    private static readonly TestServer Server = TestServer.Start(_ => { });

    [Fact]
    public async Task ErrorPage_DoesNotAnnounceTheExactVersion()
    {
        var response = await Server.SendRawAsync("GET /nope HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(404, TestServer.StatusOf(response));
        Assert.DoesNotMatch(@"HSB v?\d+\.\d+\.\d+", response);
    }
}

public sealed class CookieSafetyTests
{
    [Theory]
    [InlineData("a;b", "v")]
    [InlineData("a b", "v")]
    [InlineData("a=b", "v")]
    [InlineData("", "v")]
    [InlineData("name", "x; Domain=evil.example")]
    [InlineData("name", "line\r\nbreak")]
    public void NamesAndValues_ThatCouldAddAttributesOrLines_AreRefused(string name, string value)
    {
        Assert.Throws<ArgumentException>(() => new Cookie(name, value).ToString());
    }

    [Fact]
    public void EncodedValues_AndBase64_AreAccepted()
    {
        Assert.Equal("t=abc==", new Cookie("t", "abc==").ToString());
        Assert.Equal("n=" + Uri.EscapeDataString("a b;c"), new Cookie("n", Uri.EscapeDataString("a b;c")).ToString());
    }
}

public sealed class SessionRenewalTests
{
    private static readonly TaskCompletionSource<Exception?> LateRenewal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.DiscoverControllers = false;
        config.Get("/remember", (Request req, Response res) =>
        {
            req.GetSession().SetAttribute("cart", "pen");
            res.Send("ok");
        });
        config.Get("/read", (Request req, Response res) => res.Send(req.GetSession().GetAttribute<string>("cart") ?? "nothing"));
        config.Get("/renew", (Request req, Response res) =>
        {
            var before = req.GetSession();
            var after = req.RegenerateSession();
            res.Send($"{!ReferenceEquals(before, after)} {ReferenceEquals(after, req.GetSession())} {after.GetAttribute<string>("cart") ?? "nothing"}");
        });
        config.Get("/end", (Request req, Response res) =>
        {
            req.DestroySession();
            res.Send("bye");
        });
        config.Get("/create-and-end", (Request req, Response res) =>
        {
            req.GetSession();
            req.DestroySession();
            res.Send("bye");
        });
        config.Get("/late", (Request req, Response res) =>
        {
            res.Send("sent");
            LateRenewal.TrySetResult(Record.Exception(() => req.RegenerateSession()));
        });
    });

    private static Task<string> Get(string path, string? cookie = null) => Server.SendRawAsync(
        $"GET {path} HTTP/1.1\r\nHost: x\r\nConnection: close\r\n{(cookie == null ? "" : $"Cookie: {cookie}\r\n")}\r\n");

    private static string[] SessionCookies(string response) =>
        response.Split("\r\n").Where(l => l.StartsWith("Set-Cookie: hsbst=")).ToArray();

    private static string CookieOf(string response) => Assert.Single(SessionCookies(response)).Split(' ')[1].TrimEnd(';');

    [Fact]
    public async Task Regenerate_GivesANewId_KeepsTheAttributes_AndRefusesTheOldOne()
    {
        var old = CookieOf(await Get("/remember"));

        var renewed = await Get("/renew", old);
        var fresh = CookieOf(renewed);

        Assert.EndsWith("True True pen", renewed);
        Assert.NotEqual(old, fresh);
        Assert.EndsWith("pen", await Get("/read", fresh));
        Assert.EndsWith("nothing", await Get("/read", old));
    }

    [Fact]
    public async Task Regenerate_WithoutASession_SendsOneCookie()
    {
        var response = await Get("/renew"); // creates a session and replaces it in the same request

        Assert.EndsWith("nothing", await Get("/read", CookieOf(response)));
    }

    [Fact]
    public async Task Destroy_RemovesTheSession_AndExpiresTheCookie()
    {
        var cookie = CookieOf(await Get("/remember"));

        var ended = await Get("/end", cookie);

        var expired = Assert.Single(SessionCookies(ended));
        Assert.StartsWith("Set-Cookie: hsbst=; Expires=Thu, 01 Jan 1970", expired);
        Assert.EndsWith("nothing", await Get("/read", cookie));
    }

    [Fact]
    public async Task Destroy_WithoutACookieFromTheClient_SendsNone()
    {
        Assert.Empty(SessionCookies(await Get("/end")));
        Assert.Empty(SessionCookies(await Get("/create-and-end")));
    }

    [Fact]
    public async Task Regenerate_AfterTheResponse_Throws()
    {
        await Get("/late");

        Assert.IsType<InvalidOperationException>(await LateRenewal.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}

