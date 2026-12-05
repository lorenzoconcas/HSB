// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Components.WebSockets;

namespace Runner;

[Controller("")]
public class WebSocketController
{
    [Ws("/websocket")]
    private void Echo(WebSocketConnection socket)
    {
        socket.OnOpen(() => Terminal.Info("New websocket connection opened"));

        socket.OnMessage(msg =>
        {
            Terminal.Debug($"Got message : {msg.Text}");
            socket.Send(msg.Text);
        });

        socket.OnClose(() => Terminal.Info("Websocket disconnected"));
    }
}
