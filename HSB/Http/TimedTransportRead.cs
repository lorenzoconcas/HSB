// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Http;

internal static class TimedTransportRead
{
    /// <summary>
    /// One read of a request body with a limit on how long the client may stay silent. A socket's receive timeout only
    /// applies to blocking calls, so asynchronous reads need their own deadline.
    /// </summary>
    public static async ValueTask<int> ReadBodyAsync(this ITransportConnection transport, Memory<byte> buffer, TimeSpan idleTimeout,
        CancellationToken cancellationToken)
    {
        if (idleTimeout <= TimeSpan.Zero)
        {
            return await transport.ReadAsync(buffer, cancellationToken);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(idleTimeout);
        try
        {
            return await transport.ReadAsync(buffer, deadline.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw HttpRequestRejectedException.RequestTimeout("Body receive timeout");
        }
    }
}
