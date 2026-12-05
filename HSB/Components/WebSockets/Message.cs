// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.Json;
using HSB.Constants.WebSocket;

namespace HSB.Components.WebSockets;

[Obsolete("Use WebSocketMessage with WebSocketConnection endpoint handlers instead.", false)]
internal class Message
{
    private static readonly JsonSerializerOptions JsonSerializerOptions = new()
    {
        IncludeFields = true,
    };

    public byte[] data;
    public string _text;

    public Message(byte[]? data, string str)
    {
        this.data = data ?? Encoding.UTF8.GetBytes(str);
        _text = str;
    }

    public Message(Frame f)
    {
        data = f.GetPayload();
        _text = f.GetOpcode() == Opcode.TEXT ? Encoding.UTF8.GetString(f.GetPayload()) : "";
    }

    public string GetMessage()
    {
        return _text;
    }

    public string GetMessageBytes()
    {
        return Encoding.UTF8.GetString(data);
    }

    public object GetJSON()
    {
        return JsonSerializer.Deserialize<object>(_text, JsonSerializerOptions) ?? new object();
    }

    public void Dispose()
    {
        data = [];
        _text = "";
    }
}
