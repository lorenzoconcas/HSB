// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using Xunit;

namespace HSB.Tests;

/// <summary>
/// Deterministic mutation fuzzing of the request parser: whatever garbage arrives, the server must answer
/// with a clean 4xx/5xx-free reply or just close the connection, never an internal error, and must stay alive.
/// </summary>
public sealed class FuzzTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Post("/echo", (Request req, Response res) => res.Send(req.Body));
    });

    private static readonly string[] Seeds =
    [
        "GET /ping HTTP/1.1\r\nHost: x\r\nUser-Agent: fuzz\r\nCookie: a=b; c=d\r\n\r\n",
        "POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: 7\r\n\r\na=1&b=2",
        "POST /echo HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n5\r\nhello\r\n0\r\n\r\n",
        "GET /ping?x=1&y=%41%42&z HTTP/1.1\r\nHost: x\r\nAuthorization: Basic dXNlcjpwdw==\r\nAccept: */*\r\n\r\n",
    ];

    private static string Mutate(string seed, Random rng)
    {
        var chars = seed.ToCharArray().ToList();
        var interesting = new[] { '\r', '\n', '\0', ':', ';', ' ', '%', '&', '=', '/', '\\', '"', '\'', '<', '>', '\u00e9', '\u20ac', '\u007f', '\t' };

        for (var n = rng.Next(1, 6); n > 0; n--)
        {
            var pos = chars.Count == 0 ? 0 : rng.Next(chars.Count);
            switch (rng.Next(6))
            {
                case 0: if (chars.Count > 0) chars.RemoveAt(pos); break;
                case 1: chars.Insert(pos, interesting[rng.Next(interesting.Length)]); break;
                case 2: if (chars.Count > 0) chars[pos] = interesting[rng.Next(interesting.Length)]; break;
                case 3: chars.Insert(pos, (char)rng.Next(0x20, 0x7F)); break;
                case 4: chars.RemoveRange(pos, Math.Min(chars.Count - pos, rng.Next(1, 20))); break;
                default: chars.InsertRange(pos, new string((char)rng.Next(0x41, 0x5B), rng.Next(1, 300))); break;
            }
        }

        return new string(chars.ToArray());
    }

    [Fact]
    public async Task MutatedRequests_NeverCauseInternalErrorsOrKillTheServer()
    {
        var rng = new Random(1337);
        var internalErrors = new List<string>();

        for (var i = 0; i < 150; i++)
        {
            var request = Mutate(Seeds[i % Seeds.Length], rng);
            var response = await SendLatin1Async(request);
            var status = TestServer.StatusOf(response);
            if (status >= 500 && status != 501 && status != 505)
            {
                internalErrors.Add($"{status} for {Escape(request)}");
            }
        }

        Assert.True(internalErrors.Count == 0, "Internal errors on malformed input:\n" + string.Join("\n", internalErrors.Take(10)));

        var alive = await Server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(alive));
    }

    private async Task<string> SendLatin1Async(string request)
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);
        await client.SendAsync(request);
        return (await client.ReadReplyAsync(300))?.Text ?? "";
    }

    private static string Escape(string s) => s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\0", "\\0");
}
