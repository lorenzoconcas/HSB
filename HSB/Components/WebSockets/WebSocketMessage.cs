// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace HSB.Components.WebSockets;

public class WebSocketMessage
{
    public WebSocketMessage(byte[] raw, bool isText)
    {
        Raw = raw;
        IsText = isText;
        IsBinary = !isText;
        Text = isText ? Encoding.UTF8.GetString(raw) : "";
    }

    internal WebSocketMessage(Frame frame)
        : this(frame.GetPayload(), frame.GetOpcode() == Constants.WebSocket.Opcode.TEXT)
    {
    }

    public string Text { get; }
    public byte[] Raw { get; }
    public bool IsText { get; }
    public bool IsBinary { get; }
}
