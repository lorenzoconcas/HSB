// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;

namespace HSB.Http.Http2;

internal static class Http2FrameType
{
    public const byte Data = 0, Headers = 1, Priority = 2, RstStream = 3, Settings = 4, PushPromise = 5, Ping = 6,
        GoAway = 7, WindowUpdate = 8, Continuation = 9;
}

internal static class Http2Flags
{
    public const byte EndStream = 0x1, Ack = 0x1, EndHeaders = 0x4, Padded = 0x8, Priority = 0x20;
}

internal static class Http2Setting
{
    public const ushort HeaderTableSize = 1, EnablePush = 2, MaxConcurrentStreams = 3, InitialWindowSize = 4,
        MaxFrameSize = 5, MaxHeaderListSize = 6;
}

internal enum Http2Error : uint
{
    NoError = 0, ProtocolError = 1, InternalError = 2, FlowControlError = 3, SettingsTimeout = 4, StreamClosed = 5,
    FrameSizeError = 6, RefusedStream = 7, Cancel = 8, CompressionError = 9, ConnectError = 10, EnhanceYourCalm = 11,
    InadequateSecurity = 12, Http11Required = 13
}

/// <summary>A violation that makes the whole connection unusable: it ends with a GOAWAY.</summary>
internal sealed class Http2ConnectionException(Http2Error error, string message) : Exception(message)
{
    public Http2Error Error { get; } = error;
}

/// <summary>A violation confined to one stream: it ends with a RST_STREAM.</summary>
internal sealed class Http2StreamException(int streamId, Http2Error error, string message) : Exception(message)
{
    public int StreamId { get; } = streamId;
    public Http2Error Error { get; } = error;
}

internal readonly record struct Http2Frame(byte Type, byte Flags, int StreamId, byte[] Payload);

internal static class Http2FrameIO
{
    public const int HeaderSize = 9;

    /// <summary>The client connection preface (RFC 9113 section 3.4).</summary>
    public static readonly byte[] ClientPreface = "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8.ToArray();

    /// <summary>Reads exactly <paramref name="buffer"/>.Length bytes; false when the peer closed before the first byte.</summary>
    public static async ValueTask<bool> ReadExactAsync(ITransportConnection transport, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await transport.ReadAsync(buffer[read..], cancellationToken);
            if (n <= 0)
            {
                if (read == 0)
                {
                    return false;
                }

                throw new EndOfStreamException("The connection closed in the middle of a frame");
            }

            read += n;
        }

        return true;
    }

    public static async ValueTask<Http2Frame?> ReadFrameAsync(ITransportConnection transport, int maxFrameSize, CancellationToken cancellationToken)
    {
        var header = new byte[HeaderSize];
        if (!await ReadExactAsync(transport, header, cancellationToken))
        {
            return null;
        }

        var length = header[0] << 16 | header[1] << 8 | header[2];
        if (length > maxFrameSize)
        {
            throw new Http2ConnectionException(Http2Error.FrameSizeError, $"frame of {length} bytes exceeds the maximum of {maxFrameSize}");
        }

        var streamId = (int) (BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(5)) & 0x7FFFFFFF);
        var payload = length == 0 ? [] : new byte[length];
        if (length > 0 && !await ReadExactAsync(transport, payload, cancellationToken))
        {
            throw new EndOfStreamException("The connection closed in the middle of a frame");
        }

        return new Http2Frame(header[3], header[4], streamId, payload);
    }

    public static byte[] Build(byte type, byte flags, int streamId, ReadOnlySpan<byte> payload)
    {
        var frame = new byte[HeaderSize + payload.Length];
        frame[0] = (byte) (payload.Length >> 16);
        frame[1] = (byte) (payload.Length >> 8);
        frame[2] = (byte) payload.Length;
        frame[3] = type;
        frame[4] = flags;
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(5), (uint) streamId & 0x7FFFFFFF);
        payload.CopyTo(frame.AsSpan(HeaderSize));
        return frame;
    }
}
