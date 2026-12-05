// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;

namespace HSB.Http;

/// <summary>
/// Wraps a transport so bytes that were read but belong to the NEXT request (HTTP pipelining, or the first byte
/// that was awaited while the connection was idle) can be handed back and are served before new data.
/// </summary>
internal sealed class PushbackTransportConnection(ITransportConnection inner) : ITransportConnection
{
    private byte[] pending = [];
    private int offset;

    public Socket? Socket => inner.Socket;
    public EndPoint? RemoteEndPoint => inner.RemoteEndPoint;

    public bool HasPendingData => offset < pending.Length;

    /// <summary>Puts bytes back in front of whatever is still pending.</summary>
    public void Unread(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return;
        }

        var remaining = pending.Length - offset;
        var combined = new byte[bytes.Length + remaining];
        bytes.CopyTo(combined);
        pending.AsSpan(offset).CopyTo(combined.AsSpan(bytes.Length));
        pending = combined;
        offset = 0;
    }

    /// <summary>
    /// Waits for the first byte of the next request on an idle persistent connection.
    /// Returns false when the peer closed the connection or the idle time ran out.
    /// </summary>
    public async Task<bool> WaitForDataAsync(TimeSpan idleTimeout, CancellationToken cancellationToken = default)
    {
        if (HasPendingData)
        {
            return true;
        }

        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(idleTimeout);

        var buffer = new byte[4096];
        int read;
        try
        {
            read = await inner.ReadAsync(buffer, idle.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            return false;
        }

        if (read <= 0)
        {
            return false;
        }

        Unread(buffer.AsSpan(0, read));
        return true;
    }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (HasPendingData)
        {
            var count = Math.Min(buffer.Length, pending.Length - offset);
            pending.AsMemory(offset, count).CopyTo(buffer);
            offset += count;
            return ValueTask.FromResult(count);
        }

        return inner.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return inner.WriteAsync(buffer, cancellationToken);
    }

    public void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds)
    {
        inner.SetTimeouts(receiveTimeoutMilliseconds, sendTimeoutMilliseconds);
    }

    public void Close() => inner.Close();

    public void Dispose() => inner.Dispose();
}
