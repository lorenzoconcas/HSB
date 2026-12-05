// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.WebSockets;
using System.Text;
using HSB.Tests.Samples;
using Xunit;

namespace HSB.Tests;

/// <summary>The documentation shows each of these examples as minimal routes and as a controller: both must behave alike.</summary>
public sealed class StyleSamplesTests
{
    private static TestServer Start(Action<Configuration> routes) => TestServer.Start(config =>
    {
        config.DiscoverControllers = false;
        config.Credentials.AddBearerToken("reader", "bob", ["reader"]);
        config.Credentials.AddBearerToken("boss", "ada", ["admin"]);
        routes(config);
    });

    /// <summary>Sends "METHOD path [body] [|Header: value]" one after the other, keeping cookies, and reports the answers.</summary>
    private static async Task<List<string>> Run(TestServer server, string[] requests)
    {
        using var handler = new HttpClientHandler {AllowAutoRedirect = false};
        using var client = new HttpClient(handler) {BaseAddress = new Uri($"http://127.0.0.1:{server.Port}")};
        var answers = new List<string>();
        foreach (var line in requests)
        {
            var parts = line.Split('|');
            var words = parts[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            using var request = new HttpRequestMessage(new HttpMethod(words[0]), words[1]);
            if (words.Length == 3) request.Content = new StringContent(words[2].Trim(), Encoding.UTF8, "application/json");
            foreach (var header in parts.Skip(1))
            {
                var pair = header.Split(':', 2);
                request.Headers.TryAddWithoutValidation(pair[0].Trim(), pair[1].Trim());
            }

            using var response = await client.SendAsync(request);
            var location = response.Headers.Location?.ToString();
            var disposition = response.Content.Headers.ContentDisposition?.ToString();
            answers.Add($"{(int) response.StatusCode} {location} {disposition} {await response.Content.ReadAsStringAsync()}");
        }

        return answers;
    }

    public static TheoryData<string, string[], int[]> Examples => new()
    {
        {"hello", ["GET /hello?name=Ada", "GET /hello"], [200, 200]},
        {
            "crud",
            [
                "POST /notes {\"text\":\"a\"}", "GET /notes/1", "PUT /notes/1 {\"text\":\"b\"}", "GET /notes",
                "POST /notes {}", "GET /notes/abc", "DELETE /notes/1", "GET /notes/1"
            ],
            [201, 200, 200, 200, 400, 400, 204, 404]
        },
        {"query", ["GET /catalog?search=pen&page=2&inStock=true", "GET /catalog?search=pen", "GET /catalog"], [200, 200, 400]},
        {"headers", ["GET /client|Accept-Language: it|Cookie: theme=dark"], [200]},
        {"redirect", ["GET /shop/old", "GET /shop/new", "GET /shop/export"], [301, 200, 200]},
        {
            "roles",
            [
                "GET /office/profile", "GET /office/profile|Authorization: Bearer reader",
                "DELETE /office/archive|Authorization: Bearer reader", "DELETE /office/archive|Authorization: Bearer boss"
            ],
            [401, 200, 403, 204]
        },
        {"cart", ["POST /cart {\"item\":\"pen\"}", "POST /cart {\"item\":\"ink\"}", "GET /cart"], [200, 200, 200]},
        {
            "login",
            [
                "GET /account/me", "POST /account/login {\"username\":\"ada\",\"password\":\"wrong\"}",
                "POST /account/login {\"username\":\"ada\",\"password\":\"correct horse\"}", "GET /account/me",
                "POST /account/logout", "GET /account/me"
            ],
            [401, 401, 200, 200, 204, 401]
        },
        {"raw-upload", ["PUT /incoming/a.txt hello"], [201]},
        {"progress", ["GET /report"], [200]},
        {"documented", ["GET /stock/pen", "GET /stock/ink"], [200, 404]}
    };

    private static (Action<Configuration> Minimal, Action<Configuration> Controller) Styles(string name) => name switch
    {
        "hello" => (MinimalStyleSamples.Hello, c => c.AddController<HelloController>()),
        "crud" => (MinimalStyleSamples.Crud, c => c.AddController<NotesController>()),
        "query" => (MinimalStyleSamples.Query, c => c.AddController<CatalogController>()),
        "headers" => (MinimalStyleSamples.Headers, c => c.AddController<ClientController>()),
        "redirect" => (MinimalStyleSamples.Redirect, c => c.AddController<ShopController>()),
        "roles" => (MinimalStyleSamples.Roles, c => c.AddController<OfficeController>()),
        "cart" => (MinimalStyleSamples.Cart, c => c.AddController<CartController>()),
        "login" => (c => { GuideSamples.AuthenticationSession(c); MinimalStyleSamples.Login(c); },
            c => { GuideSamples.AuthenticationSession(c); c.AddController<AccountController>(); }),
        "raw-upload" => (MinimalStyleSamples.RawUpload, c => c.AddController<IncomingController>()),
        "progress" => (MinimalStyleSamples.Progress, c => c.AddController<ReportStreamController>()),
        "documented" => (MinimalStyleSamples.Documented, c => c.AddController<StockController>()),
        "room" => (MinimalStyleSamples.Room, c => c.AddController<RoomController>()),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task BothStyles_AnswerTheSame(string name, string[] requests, int[] statuses)
    {
        var (minimal, controller) = Styles(name);

        var first = await Run(Start(minimal), requests);
        var second = await Run(Start(controller), requests);

        Assert.Equal(statuses, first.Select(answer => int.Parse(answer.Split(' ')[0])).ToArray());
        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRoom_WorksInBothStyles(bool minimal)
    {
        var styles = Styles("room");
        var server = Start(minimal ? styles.Minimal : styles.Controller);
        using var socket = new ClientWebSocket();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/room/live"), limit.Token);
        var buffer = new byte[256];

        async Task<string> Receive() =>
            Encoding.UTF8.GetString(buffer, 0, (await socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit.Token)).Count);

        Assert.Equal("welcome", await Receive());
        await socket.SendAsync("hi"u8.ToArray(), WebSocketMessageType.Text, true, limit.Token);
        Assert.Equal("said: hi", await Receive());
    }
}
