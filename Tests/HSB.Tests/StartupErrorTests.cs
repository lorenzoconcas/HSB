// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;
using Xunit;

namespace HSB.Tests;

public sealed class StartupErrorTests
{
    [Fact]
    public void AnAddressThatCannotBeResolved_IsAnException_NotTheEndOfTheProcess() =>
        Assert.ThrowsAny<Exception>(() => new Server(new Configuration {HideBranding = true, Address = "no-such-host.invalid"}));

    [Fact]
    public void Start_ThrowsWhenThePortIsTaken()
    {
        var listener = new TcpListener(IPAddress.Any, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint) listener.LocalEndpoint).Port;
            var server = new Server(new Configuration {HideBranding = true, Port = (ushort) port, ListeningMode = Constants.IpMode.Ipv4});

            Assert.Throws<SocketException>(() => server.Start());
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void TheOldBodyLimitKey_IsStillRead() =>
        Assert.Equal(100_000_000, new Configuration("""{ "RequestMaxSize": 100000000 }""").Http.MaxBodySizeBytes);
}
