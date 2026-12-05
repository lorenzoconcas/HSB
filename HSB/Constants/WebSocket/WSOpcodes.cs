// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Constants.WebSocket;

/// <summary>
/// The opcodes for the WebSocket protocol.
/// </summary>
/// <remarks> opcodes 3-7 are reserved for further non-control frames</remarks>
internal enum Opcode
{
    CONTINUATION = 0,
    TEXT = 1,
    BINARY = 2,
    CLOSE = 8,
    PING = 9,
    PONG = 10
}