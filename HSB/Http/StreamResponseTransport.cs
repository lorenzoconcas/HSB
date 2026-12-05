// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace HSB.Http;

/// <summary>What a protocol must offer so the response of one request stream can be written to it.</summary>
internal interface IStreamResponseSink
{
    bool IsReset { get; }
    bool ResponseEnded { get; }
    bool ResponseHeadersSent { get; }

    /// <summary>The peer has finished sending the request.</summary>
    bool RequestEnded { get; }

    Task SendHeadersAsync(IReadOnlyList<(string Name, string Value)> headers, bool endStream);
    Task SendDataAsync(ReadOnlyMemory<byte> data, bool endStream);

    /// <summary>Tells a peer that waits for it to send the request body.</summary>
    Task SendContinueAsync() => Task.CompletedTask;

    /// <summary>Abandons the stream because the response cannot be completed.</summary>
    Task ResetAsync();

    /// <summary>The response is complete but the request is not: ask the peer to stop sending.</summary>
    Task StopRequestAsync();
}



/// <summary>
/// The <see cref="IResponseTransport"/> of a multiplexed stream (HTTP/2 or HTTP/3). <see cref="Response"/> still produces an HTTP/1.1 style
/// byte stream (status line, headers, then a body that is sized, chunked or ends when the stream closes); this class
/// translates it on the fly into a header block, body pieces that respect flow control, and the end of the stream.
/// Connection-specific headers are dropped on the way, as HTTP/2 and HTTP/3 forbid them.
/// </summary>
internal sealed class StreamResponseTransport : IResponseTransport
{
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal)
    {
        "connection", "keep-alive", "proxy-connection", "transfer-encoding", "upgrade"
    };

    private const int MaxHeadBytes = 64 * 1024;

    private enum Phase { Head, Sized, Chunked, UntilClose, Done }

    private enum ChunkState { Size, SizeExtension, SizeLf, Data, DataCr, DataLf, TrailerLine, TrailerLf, End }

    private readonly IStreamResponseSink sink;
    private readonly bool headRequest;
    private readonly MemoryStream head = new();
    private readonly SemaphoreSlim sync = new(1, 1);

    private Phase phase = Phase.Head;
    private long remaining;
    private ChunkState chunk = ChunkState.Size;
    private long chunkRemaining;
    private int chunkSizeDigits;
    private bool trailerLineEmpty = true;

    public StreamResponseTransport(IStreamResponseSink sink, bool headRequest)
    {
        this.sink = sink;
        this.headRequest = headRequest;
    }

    // Synchronous writes (Response.Send and friends) are queued and sent by a pump task, so a handler does not hold a
    // thread while it waits for the client's flow-control window. Beyond QueueCap bytes the writer waits (backpressure).
    private const long QueueCap = 8 * 1024 * 1024;

    private readonly object queueLock = new();
    private readonly Queue<byte[]> queue = new();
    private long queuedBytes;
    private Task pump = Task.CompletedTask;
    private bool pumpRunning;
    private Exception? pumpError;

    public void Write(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        lock (queueLock)
        {
            if (pumpError != null)
            {
                throw new IOException("The HTTP/2 stream failed", pumpError);
            }

            queue.Enqueue(data.ToArray()); // the caller may reuse its buffer
            queuedBytes += data.Length;
            if (!pumpRunning)
            {
                pumpRunning = true;
                pump = Task.Run(PumpAsync);
            }

            while (queuedBytes > QueueCap && pumpError == null && !sink.IsReset)
            {
                Monitor.Wait(queueLock, 100);
            }
        }
    }

    private async Task PumpAsync()
    {
        while (true)
        {
            byte[] next;
            lock (queueLock)
            {
                if (queue.Count == 0 || pumpError != null)
                {
                    pumpRunning = false;
                    Monitor.PulseAll(queueLock);
                    return;
                }

                next = queue.Dequeue();
            }

            try
            {
                await WriteCoreAsync(next);
            }
            catch (Exception e)
            {
                lock (queueLock)
                {
                    pumpError = e;
                    queue.Clear();
                    queuedBytes = 0;
                    pumpRunning = false;
                    Monitor.PulseAll(queueLock);
                }

                return;
            }

            lock (queueLock)
            {
                queuedBytes -= next.Length;
                Monitor.PulseAll(queueLock);
            }
        }
    }

    /// <summary>Waits until everything queued by synchronous writes has been sent (or has failed).</summary>
    private async Task DrainAsync()
    {
        Task current;
        lock (queueLock)
        {
            current = pump;
        }

        await current;
        lock (queueLock)
        {
            if (pumpError != null)
            {
                throw new IOException("The HTTP/2 stream failed", pumpError);
            }
        }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data)
    {
        await DrainAsync();
        await WriteCoreAsync(data);
    }

    private async ValueTask WriteCoreAsync(ReadOnlyMemory<byte> data)
    {
        await sync.WaitAsync();
        try
        {
            while (data.Length > 0 && phase != Phase.Done)
            {
                data = phase switch
                {
                    Phase.Head => await ConsumeHeadAsync(data),
                    Phase.Sized => await ConsumeSizedAsync(data),
                    Phase.Chunked => await ConsumeChunkedAsync(data),
                    _ => await ConsumeUntilCloseAsync(data)
                };
            }
        }
        finally
        {
            sync.Release();
        }
    }

    private async ValueTask<ReadOnlyMemory<byte>> ConsumeHeadAsync(ReadOnlyMemory<byte> data)
    {
        // append byte by byte only up to the end of the head, so the body bytes that follow are not copied twice
        var span = data.Span;
        var consumed = 0;
        while (consumed < span.Length)
        {
            head.WriteByte(span[consumed++]);
            if (head.Length > MaxHeadBytes)
            {
                throw new IOException("response head too large");
            }

            if (head.Length >= 4)
            {
                var buffer = head.GetBuffer();
                var n = (int) head.Length;
                if (buffer[n - 4] == '\r' && buffer[n - 3] == '\n' && buffer[n - 2] == '\r' && buffer[n - 1] == '\n')
                {
                    await HeadCompleteAsync();
                    break;
                }
            }
        }

        return data[consumed..];
    }

    private async Task HeadCompleteAsync()
    {
        var text = Encoding.Latin1.GetString(head.GetBuffer(), 0, (int) head.Length);
        head.SetLength(0);
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var statusParts = lines[0].Split(' ', 3);
        if (statusParts.Length < 2 || !int.TryParse(statusParts[1], out var status))
        {
            throw new IOException("invalid response status line");
        }

        if (status is >= 100 and < 200)
        {
            // Only "100 Continue" is passed on, and only while a body is still expected; the next head is the real one.
            if (status == 100 && !sink.RequestEnded)
            {
                await sink.SendContinueAsync();
            }

            return;
        }

        var headers = new List<(string Name, string Value)> { (":status", status.ToString()) };
        long? contentLength = null;
        var chunked = false;
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var name = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();
            if (name == "transfer-encoding" && value.Contains("chunked", StringComparison.OrdinalIgnoreCase))
            {
                chunked = true;
            }

            if (Dropped.Contains(name))
            {
                continue;
            }

            if (name == "content-length" && long.TryParse(value, out var parsed))
            {
                contentLength = parsed;
            }

            headers.Add((name, value));
        }

        var noBody = headRequest || status is 204 or 304;
        if (noBody)
        {
            phase = Phase.Done;
        }
        else if (chunked)
        {
            phase = Phase.Chunked;
        }
        else if (contentLength.HasValue)
        {
            remaining = contentLength.Value;
            phase = remaining == 0 ? Phase.Done : Phase.Sized;
        }
        else
        {
            phase = Phase.UntilClose;
        }

        await sink.SendHeadersAsync(headers, phase == Phase.Done);
    }

    private async ValueTask<ReadOnlyMemory<byte>> ConsumeSizedAsync(ReadOnlyMemory<byte> data)
    {
        var take = (int) Math.Min(data.Length, remaining);
        remaining -= take;
        var last = remaining == 0;
        await sink.SendDataAsync(data[..take], last);
        if (last)
        {
            phase = Phase.Done;
        }

        return data[take..];
    }

    private async ValueTask<ReadOnlyMemory<byte>> ConsumeUntilCloseAsync(ReadOnlyMemory<byte> data)
    {
        await sink.SendDataAsync(data, false);
        return ReadOnlyMemory<byte>.Empty;
    }

    private async ValueTask<ReadOnlyMemory<byte>> ConsumeChunkedAsync(ReadOnlyMemory<byte> data)
    {
        var position = 0;
        while (position < data.Length && chunk != ChunkState.End)
        {
            var b = data.Span[position];
            switch (chunk)
            {
                case ChunkState.Size:
                    if (b == ';') { chunk = ChunkState.SizeExtension; position++; }
                    else if (b == '\r') { chunk = ChunkState.SizeLf; position++; }
                    else
                    {
                        var digit = b >= '0' && b <= '9' ? b - '0' : b >= 'a' && b <= 'f' ? b - 'a' + 10 : b >= 'A' && b <= 'F' ? b - 'A' + 10 : -1;
                        if (digit < 0 || ++chunkSizeDigits > 15) throw new IOException("invalid chunk size");
                        chunkRemaining = chunkRemaining * 16 + digit;
                        position++;
                    }

                    break;
                case ChunkState.SizeExtension:
                    if (b == '\r') chunk = ChunkState.SizeLf;
                    position++;
                    break;
                case ChunkState.SizeLf:
                    if (b != '\n') throw new IOException("invalid chunk framing");
                    position++;
                    chunkSizeDigits = 0;
                    if (chunkRemaining == 0)
                    {
                        chunk = ChunkState.TrailerLine;
                        trailerLineEmpty = true;
                    }
                    else
                    {
                        chunk = ChunkState.Data;
                    }

                    break;
                case ChunkState.Data:
                {
                    var take = (int) Math.Min(data.Length - position, chunkRemaining);
                    await sink.SendDataAsync(data.Slice(position, take), false);
                    position += take;
                    chunkRemaining -= take;
                    if (chunkRemaining == 0) chunk = ChunkState.DataCr;
                    break;
                }
                case ChunkState.DataCr:
                    if (b != '\r') throw new IOException("invalid chunk framing");
                    chunk = ChunkState.DataLf;
                    position++;
                    break;
                case ChunkState.DataLf:
                    if (b != '\n') throw new IOException("invalid chunk framing");
                    chunk = ChunkState.Size;
                    position++;
                    break;
                case ChunkState.TrailerLine:
                    if (b == '\r') { chunk = ChunkState.TrailerLf; }
                    else trailerLineEmpty = false;
                    position++;
                    break;
                case ChunkState.TrailerLf:
                    if (b != '\n') throw new IOException("invalid chunk framing");
                    position++;
                    if (trailerLineEmpty)
                    {
                        chunk = ChunkState.End;
                    }
                    else
                    {
                        chunk = ChunkState.TrailerLine;
                        trailerLineEmpty = true;
                    }

                    break;
            }
        }

        if (chunk == ChunkState.End)
        {
            await sink.SendDataAsync(ReadOnlyMemory<byte>.Empty, true);
            phase = Phase.Done;
        }

        return data[position..];
    }

    /// <summary>Called when the handler is finished: ends the stream properly or answers 500 if nothing was sent.</summary>
    public async Task CompleteAsync()
    {
        try
        {
            await DrainAsync();
        }
        catch (IOException)
        {
            // the stream failed while sending: handled below as an incomplete response
        }

        await sync.WaitAsync();
        try
        {
            if (sink.IsReset || sink.ResponseEnded)
            {
                await FinishRequestSideAsync();
                return;
            }

            if (phase == Phase.Head)
            {
                await sink.SendHeadersAsync([(":status", "500"), ("content-length", "0")], true);
            }
            else if (phase == Phase.UntilClose)
            {
                await sink.SendDataAsync(ReadOnlyMemory<byte>.Empty, true);
            }
            else if (!sink.ResponseEnded)
            {
                // the body promised more than it delivered
                await sink.ResetAsync();
            }

            await FinishRequestSideAsync();
        }
        finally
        {
            sync.Release();
        }
    }

    private async Task FinishRequestSideAsync()
    {
        if (!sink.RequestEnded && !sink.IsReset)
        {
            // the response is complete while the request is not: ask the client to stop sending
            await sink.StopRequestAsync();
        }
    }

    public async Task AbortAsync()
    {
        if (sink.IsReset || sink.ResponseEnded)
        {
            return;
        }

        if (!sink.ResponseHeadersSent)
        {
            await sink.SendHeadersAsync([(":status", "500"), ("content-length", "0")], true);
            await FinishRequestSideAsync();
        }
        else
        {
            await sink.ResetAsync();
        }
    }

    // A WebSocket cannot be upgraded over an HTTP/2 stream: these are never reached.
    public int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("HTTP/2 streams cannot be upgraded");

    public ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        throw new NotSupportedException("HTTP/2 streams cannot be upgraded");

    public void SetReadTimeout(int milliseconds)
    {
    }

    public void SetWriteTimeout(int milliseconds)
    {
    }

    /// <summary>The response is over: a close-delimited body ends here.</summary>
    public void Close()
    {
        try
        {
            DrainAsync().GetAwaiter().GetResult();
            if (phase == Phase.UntilClose && !sink.ResponseEnded && !sink.IsReset)
            {
                sync.Wait();
                try
                {
                    sink.SendDataAsync(ReadOnlyMemory<byte>.Empty, true).GetAwaiter().GetResult();
                    phase = Phase.Done;
                }
                finally
                {
                    sync.Release();
                }
            }
        }
        catch (IOException)
        {
        }
    }
}
