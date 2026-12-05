// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Security;
using System.Net.Sockets;

namespace HSB.Http;

/// <summary>
/// The send timeout of a socket applies to blocking writes only. This gives asynchronous writes the same limit: a client
/// that stops reading loses its connection instead of keeping it, and the handler, forever.
/// </summary>
internal static class StalledWrites
{
    // the limit is on each piece, so a slow client that keeps reading can receive a response of any size
    private const int PieceSize = 64 * 1024;

    public static async ValueTask WriteAsync(Socket socket, SslStream? sslStream, ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default)
    {
        while (!data.IsEmpty)
        {
            var piece = data[..Math.Min(data.Length, PieceSize)];
            var write = WritePieceAsync(socket, sslStream, piece, cancellationToken);
            if (!write.IsCompleted)
            {
                await WaitAsync(socket, write.AsTask());
            }
            else
            {
                await write;
            }

            data = data[piece.Length..];
        }
    }

    private static async ValueTask WritePieceAsync(Socket socket, SslStream? sslStream, ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        if (sslStream != null)
        {
            await sslStream.WriteAsync(data, cancellationToken);
            await sslStream.FlushAsync(cancellationToken);
            return;
        }

        while (!data.IsEmpty)
        {
            data = data[await socket.SendAsync(data, SocketFlags.None, cancellationToken)..];
        }
    }

    private static async Task WaitAsync(Socket socket, Task write)
    {
        var milliseconds = socket.SendTimeout;
        if (milliseconds <= 0)
        {
            await write;
            return;
        }

        try
        {
            await write.WaitAsync(TimeSpan.FromMilliseconds(milliseconds));
        }
        catch (TimeoutException)
        {
            // Closing the socket is what ends the pending write; part of the data is lost, so the connection is useless.
            socket.Close(0);
            _ = write.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw new IOException($"The client accepted no data for {milliseconds / 1000.0:0.#} seconds: the connection was closed");
        }
    }
}
