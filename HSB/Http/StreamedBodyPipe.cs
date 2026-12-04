namespace HSB.Http;

/// <summary>
/// The body of a streamed request on a multiplexed stream: the protocol pushes what arrives, the handler pulls it.
/// Nothing here limits how much is buffered; flow control does, because the peer only gets new credit for the bytes
/// the reader has taken (reported through <c>consumed</c>).
/// </summary>
internal sealed class StreamedBodyPipe(long? declaredLength, TimeSpan idleTimeout, Func<int, ValueTask> consumed) : Stream
{
    private readonly Lock gate = new();
    private readonly Queue<byte[]> pieces = new();
    private int pieceOffset;
    private int buffered;
    private bool completed;
    private HttpRequestRejectedException? failure;
    private TaskCompletionSource arrival = NewSignal();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public long? DeclaredLength => declaredLength;

    /// <summary>Bytes received and not yet taken by the reader.</summary>
    public int Buffered
    {
        get { lock (gate) return buffered; }
    }

    /// <summary>The whole body arrived and was read.</summary>
    public bool IsComplete
    {
        get { lock (gate) return completed && buffered == 0 && failure == null; }
    }

    /// <summary>Adds received bytes; false when they are discarded because the body was already abandoned.</summary>
    public bool Push(ReadOnlySpan<byte> data)
    {
        lock (gate)
        {
            if (failure != null || completed)
            {
                return false;
            }

            if (data.Length > 0)
            {
                pieces.Enqueue(data.ToArray());
                buffered += data.Length;
                arrival.TrySetResult();
            }

            return true;
        }
    }

    /// <summary>The peer finished sending.</summary>
    public void Complete()
    {
        lock (gate)
        {
            completed = true;
            arrival.TrySetResult();
        }
    }

    /// <summary>Abandons the body: reads fail with <paramref name="reason"/>. Returns how many buffered bytes were dropped.</summary>
    public int Fail(HttpRequestRejectedException reason)
    {
        lock (gate)
        {
            if (completed && buffered == 0)
            {
                return 0; // nothing left to take away from the reader
            }

            failure ??= reason;
            var dropped = buffered;
            pieces.Clear();
            pieceOffset = 0;
            buffered = 0;
            arrival.TrySetResult();
            return dropped;
        }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var taken = 0;
            Task wait;
            lock (gate)
            {
                if (failure != null)
                {
                    throw failure;
                }

                while (taken < destination.Length && pieces.TryPeek(out var piece))
                {
                    var count = Math.Min(destination.Length - taken, piece.Length - pieceOffset);
                    piece.AsMemory(pieceOffset, count).CopyTo(destination[taken..]);
                    taken += count;
                    pieceOffset += count;
                    if (pieceOffset == piece.Length)
                    {
                        pieces.Dequeue();
                        pieceOffset = 0;
                    }
                }

                buffered -= taken;
                if (taken == 0 && (completed || destination.IsEmpty))
                {
                    return 0;
                }

                if (taken == 0 && arrival.Task.IsCompleted)
                {
                    arrival = NewSignal();
                }

                wait = arrival.Task;
            }

            if (taken > 0)
            {
                await consumed(taken);
                return taken;
            }

            try
            {
                await wait.WaitAsync(idleTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                // data may have arrived just as the time ran out
                if (!wait.IsCompleted)
                {
                    Fail(HttpRequestRejectedException.RequestTimeout("Body receive timeout"));
                }
            }
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => declaredLength ?? throw new NotSupportedException("The length of this body is not known in advance");

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
