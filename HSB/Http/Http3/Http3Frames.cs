// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Http.Http3;

internal static class Http3FrameType
{
    public const long Data = 0x00, Headers = 0x01, CancelPush = 0x03, Settings = 0x04, PushPromise = 0x05, GoAway = 0x07,
        MaxPushId = 0x0D;
}

internal static class Http3StreamType
{
    public const long Control = 0x00, Push = 0x01, QpackEncoder = 0x02, QpackDecoder = 0x03;
}

internal static class Http3Setting
{
    public const long QpackMaxTableCapacity = 0x01, MaxFieldSectionSize = 0x06, QpackBlockedStreams = 0x07;
}

internal static class Http3Error
{
    public const long NoError = 0x100, GeneralProtocolError = 0x101, InternalError = 0x102, StreamCreationError = 0x103,
        ClosedCriticalStream = 0x104, FrameUnexpected = 0x105, FrameError = 0x106, ExcessiveLoad = 0x107, IdError = 0x108,
        SettingsError = 0x109, MissingSettings = 0x10A, RequestRejected = 0x10B, RequestCancelled = 0x10C,
        RequestIncomplete = 0x10D, MessageError = 0x10E, ConnectError = 0x10F, VersionFallback = 0x110,
        QpackDecompressionFailed = 0x200, QpackEncoderStreamError = 0x201, QpackDecoderStreamError = 0x202;
}

/// <summary>A violation that ends the whole HTTP/3 connection.</summary>
internal sealed class Http3ConnectionException(long error, string message) : Exception(message)
{
    public long Error { get; } = error;
}

/// <summary>A violation confined to one request stream.</summary>
internal sealed class Http3StreamException(long error, string message) : Exception(message)
{
    public long Error { get; } = error;
}

/// <summary>QUIC variable-length integers (RFC 9000 section 16).</summary>
internal static class Varint
{
    public static int SizeOf(long value) => value < 1L << 6 ? 1 : value < 1L << 14 ? 2 : value < 1L << 30 ? 4 : 8;

    public static void Write(Stream output, long value)
    {
        switch (SizeOf(value))
        {
            case 1:
                output.WriteByte((byte) value);
                break;
            case 2:
                output.WriteByte((byte) (0x40 | value >> 8));
                output.WriteByte((byte) value);
                break;
            case 4:
                output.WriteByte((byte) (0x80 | value >> 24));
                output.WriteByte((byte) (value >> 16));
                output.WriteByte((byte) (value >> 8));
                output.WriteByte((byte) value);
                break;
            default:
                output.WriteByte((byte) (0xC0 | value >> 56));
                for (var shift = 48; shift >= 0; shift -= 8)
                {
                    output.WriteByte((byte) (value >> shift));
                }

                break;
        }
    }

    public static byte[] Frame(long type, ReadOnlySpan<byte> payload)
    {
        using var output = new MemoryStream(payload.Length + 16);
        Write(output, type);
        Write(output, payload.Length);
        output.Write(payload);
        return output.ToArray();
    }

    /// <summary>Parses a varint from a span (used for the contents of SETTINGS); false when truncated.</summary>
    public static bool TryRead(ReadOnlySpan<byte> data, ref int position, out long value)
    {
        value = 0;
        if (position >= data.Length)
        {
            return false;
        }

        var length = 1 << (data[position] >> 6);
        if (position + length > data.Length)
        {
            return false;
        }

        value = data[position] & 0x3F;
        for (var i = 1; i < length; i++)
        {
            value = value << 8 | data[position + i];
        }

        position += length;
        return true;
    }
}

/// <summary>Buffered reader of HTTP/3 frames from a QUIC stream.</summary>
internal sealed class Http3StreamReader(Stream stream)
{
    private readonly byte[] buffer = new byte[8192];
    private int position;
    private int count;

    private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
    {
        position = 0;
        count = await stream.ReadAsync(buffer, cancellationToken);
        return count > 0;
    }

    /// <summary>The next byte, or -1 at the end of the stream.</summary>
    public async ValueTask<int> ReadByteAsync(CancellationToken cancellationToken)
    {
        if (position >= count && !await FillAsync(cancellationToken))
        {
            return -1;
        }

        return buffer[position++];
    }

    /// <summary>A varint; null if the stream ended cleanly before it, an exception if it ended inside it.</summary>
    public async ValueTask<long?> ReadVarintAsync(CancellationToken cancellationToken)
    {
        var first = await ReadByteAsync(cancellationToken);
        if (first < 0)
        {
            return null;
        }

        var length = 1 << (first >> 6);
        long value = first & 0x3F;
        for (var i = 1; i < length; i++)
        {
            var next = await ReadByteAsync(cancellationToken);
            if (next < 0)
            {
                throw new EndOfStreamException("The stream ended inside an integer");
            }

            value = value << 8 | (uint) next;
        }

        return value;
    }

    /// <summary>Whatever is available, up to the size of <paramref name="destination"/>; 0 at the end of the stream.</summary>
    public async ValueTask<int> ReadSomeAsync(Memory<byte> destination, CancellationToken cancellationToken)
    {
        if (position >= count)
        {
            // large reads skip the small buffer
            if (destination.Length >= buffer.Length)
            {
                return await stream.ReadAsync(destination, cancellationToken);
            }

            if (!await FillAsync(cancellationToken))
            {
                return 0;
            }
        }

        var n = Math.Min(destination.Length, count - position);
        buffer.AsMemory(position, n).CopyTo(destination);
        position += n;
        return n;
    }

    public async ValueTask ReadExactAsync(Memory<byte> destination, CancellationToken cancellationToken)
    {
        var done = 0;
        while (done < destination.Length)
        {
            if (position >= count && !await FillAsync(cancellationToken))
            {
                throw new EndOfStreamException("The stream ended inside a frame");
            }

            var n = Math.Min(destination.Length - done, count - position);
            buffer.AsMemory(position, n).CopyTo(destination[done..]);
            position += n;
            done += n;
        }
    }

    public async ValueTask SkipAsync(long length, CancellationToken cancellationToken)
    {
        var scratch = new byte[Math.Min(length, 4096)];
        while (length > 0)
        {
            var n = (int) Math.Min(length, scratch.Length);
            await ReadExactAsync(scratch.AsMemory(0, n), cancellationToken);
            length -= n;
        }
    }
}
