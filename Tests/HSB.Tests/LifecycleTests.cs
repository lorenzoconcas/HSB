// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;
using Xunit;

namespace HSB.Tests;

public sealed class LifecycleTests
{
    private const string Get = "GET /ping HTTP/1.1\r\nHost: x\r\n\r\n";

    private static TestServer StartServer(Action<Configuration>? tweak = null) => TestServer.Start(config =>
    {
        tweak?.Invoke(config);
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Get("/slow", async (Request req, Response res) =>
        {
            await Task.Delay(1000);
            res.Send("slow-done");
        });
        config.Get("/hang", async (Request req, Response res) =>
        {
            await Task.Delay(30_000);
            res.Send("never");
        });
        config.WebSocket("/ws", socket => socket.OnMessage(m => socket.Send(m.Text)));
    });

    [Fact]
    public async Task Stop_ReleasesThePort_AndRefusesNewConnections()
    {
        var server = StartServer();
        Assert.True(server.Server.IsRunning);
        Assert.Equal(200, TestServer.StatusOf(await server.SendRawAsync(Get)));

        await server.Server.StopAsync();

        Assert.False(server.Server.IsRunning);
        using var probe = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => probe.ConnectAsync(IPAddress.Loopback, server.Port));

        // The port is free again: another listener can take it.
        var listener = new TcpListener(IPAddress.Any, server.Port);
        listener.Start();
        listener.Stop();
    }

    [Fact]
    public async Task Stop_ClosesIdleKeepAliveConnectionsAtOnce()
    {
        var server = StartServer();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync(Get);
        Assert.Equal(200, (await client.ReadReplyAsync())!.Status);
        Assert.Equal(1, server.Server.OpenConnections);

        var stopping = server.Server.StopAsync();

        Assert.True(await client.ServerClosesWithinAsync(2000), "an idle persistent connection survived Stop");
        await stopping;
        Assert.Equal(0, server.Server.OpenConnections);
    }

    [Fact]
    public async Task Stop_LetsARequestInProgressFinish()
    {
        var server = StartServer();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync("GET /slow HTTP/1.1\r\nHost: x\r\n\r\n");
        await Task.Delay(200); // the handler is running

        var stopping = server.Server.StopAsync(TimeSpan.FromSeconds(5));
        var reply = await client.ReadReplyAsync();
        await stopping;

        Assert.Equal(200, reply!.Status);
        Assert.Equal("slow-done", reply.Body);
        Assert.Equal("close", reply.Header("Connection")?.ToLowerInvariant()); // no further requests are accepted on it
    }

    [Fact]
    public async Task Stop_ForceClosesWhatDoesNotFinishInTime()
    {
        var server = StartServer();
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync("GET /hang HTTP/1.1\r\nHost: x\r\n\r\n");
        await Task.Delay(200);

        var started = DateTime.UtcNow;
        await server.Server.StopAsync(TimeSpan.FromMilliseconds(300));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3), "Stop did not honour its drain timeout");
        Assert.True(await client.ServerClosesWithinAsync(2000), "the hung connection was not force-closed");
    }

    [Fact]
    public async Task Stop_ClosesWebSockets()
    {
        var server = StartServer();
        using var ws = await RawWsClient.ConnectAsync(server.Port);
        Assert.Equal(101, ws.HandshakeStatus);

        await server.Server.StopAsync(TimeSpan.FromSeconds(3));

        var closeCode = await ws.ReadCloseCodeAsync();
        Assert.True(closeCode is 1000 or null, $"unexpected close code {closeCode}");
        Assert.Equal(0, server.Server.OpenConnections);
    }

    [Fact]
    public async Task Stop_IsIdempotent_AndDisposeWorks()
    {
        var server = StartServer();

        await server.Server.StopAsync();
        await server.Server.StopAsync();
        server.Server.Dispose();

        Assert.False(server.Server.IsRunning);
    }

    [Fact]
    public async Task StoppedServer_CannotBeStartedAgain()
    {
        var server = StartServer();
        await server.Server.StopAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.Server.StartAsync());
    }

    [Fact]
    public async Task StartingTwice_IsRefused()
    {
        var server = StartServer();

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.Server.StartAsync());
        Assert.Equal(200, TestServer.StatusOf(await server.SendRawAsync(Get))); // the first start is unaffected
    }

    [Fact]
    public async Task PortAlreadyInUse_FailsStartAsyncCleanly()
    {
        var first = StartServer();
        var config = new Configuration { Port = (ushort)first.Port, HideBranding = true };
        var second = new Server(config);

        await Assert.ThrowsAnyAsync<Exception>(() => second.StartAsync());
        Assert.False(second.IsRunning);
        Assert.Equal(200, TestServer.StatusOf(await first.SendRawAsync(Get)));
    }

    [Fact]
    public async Task BlockingStart_ReturnsWhenTheServerIsStopped()
    {
        var port = ((IPEndPoint)new Func<EndPoint>(() =>
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var ep = l.LocalEndpoint;
            l.Stop();
            return ep;
        })()).Port;
        var server = new Server(new Configuration { Port = (ushort)port, HideBranding = true });

        var blocking = Task.Run(() => server.Start());
        for (var i = 0; i < 100 && !server.IsRunning; i++) await Task.Delay(20);
        Assert.True(server.IsRunning);
        Assert.False(blocking.IsCompleted, "Start() returned while the server was running");

        await server.StopAsync();

        Assert.Same(blocking, await Task.WhenAny(blocking, Task.Delay(3000)));
    }

    [Fact]
    public async Task ManyConnections_AreAllClosedByStop()
    {
        var server = StartServer();
        var clients = new List<HttpTestClient>();
        try
        {
            for (var i = 0; i < 100; i++)
            {
                var c = await HttpTestClient.ConnectAsync(server.Port);
                await c.SendAsync(Get);
                await c.ReadReplyAsync();
                clients.Add(c);
            }

            Assert.Equal(100, server.Server.OpenConnections);

            await server.Server.StopAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(0, server.Server.OpenConnections);
            foreach (var c in clients) Assert.True(await c.ServerClosesWithinAsync(2000));
        }
        finally
        {
            foreach (var c in clients) c.Dispose();
        }
    }
}
