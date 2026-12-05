// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;

namespace HSB.Http;

internal interface ITransportConnection : IDisposable
{
    /// <summary>The underlying socket; null for transports that are not a socket (a synthetic request, QUIC).</summary>
    Socket? Socket { get; }
    EndPoint? RemoteEndPoint { get; }
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default);
    ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default);
    void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds);
    void Close();
}
