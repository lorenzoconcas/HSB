// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using HSB.Constants;

namespace HSB.Http;

internal sealed class HttpRequestReader(HttpOptions options)
{
    private static readonly byte[] HeaderDelimiter = "\r\n\r\n"u8.ToArray();
    private static readonly HashSet<string> NonRepeatableHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host",
        "Content-Length",
        "Connection",
        "Upgrade",
        "Sec-WebSocket-Key",
        "Sec-WebSocket-Version",
        "Transfer-Encoding"
    };

    public async Task<HttpRequestReadResult?> ReadAsync(ITransportConnection transport, CancellationToken cancellationToken = default)
    {
        transport.SetTimeouts(options.HeaderReadTimeoutSeconds * 1000, options.KeepAliveTimeoutSeconds * 1000);

        var pool = ArrayPool<byte>.Shared;
        var buffer = pool.Rent(options.ReadBufferSizeBytes);
        using var headerBuffer = new PooledByteBuffer(options.ReadBufferSizeBytes, pool);

        // The header timeout is a total deadline for the whole header block, not a per-read timeout:
        // a client trickling one byte at a time cannot keep the connection open past it.
        using var headerDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headerDeadline.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.HeaderReadTimeoutSeconds)));

        try
        {
            while (true)
            {
                int read;
                try
                {
                    read = await transport.ReadAsync(buffer.AsMemory(0, options.ReadBufferSizeBytes), headerDeadline.Token);
                }
                catch (OperationCanceledException) when (headerDeadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    throw HttpRequestRejectedException.RequestTimeout("Header receive timeout");
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    throw HttpRequestRejectedException.RequestTimeout("Header receive timeout");
                }
                catch (IOException ex) when (ex.InnerException is SocketException sockEx && sockEx.SocketErrorCode == SocketError.TimedOut)
                {
                    throw HttpRequestRejectedException.RequestTimeout("Header receive timeout");
                }

                if (read <= 0)
                {
                    transport.Close();
                    return null;
                }

                headerBuffer.Append(buffer.AsSpan(0, read));
                if (headerBuffer.Length > options.MaxHeaderSizeBytes)
                {
                    throw HttpRequestRejectedException.HeaderTooLarge("Header size limit exceeded");
                }

                var headerEndIndex = headerBuffer.IndexOf(HeaderDelimiter);
                if (headerEndIndex < 0)
                {
                    continue;
                }

                var headerLength = headerEndIndex + HeaderDelimiter.Length;
                var headerBytes = headerBuffer.CopyRangeToArray(0, headerLength);
                var initialBodyBytes = headerBuffer.Length > headerLength
                    ? headerBuffer.CopyRangeToArray(headerLength, headerBuffer.Length - headerLength)
                    : [];

                var head = ParseHead(headerBytes);
                Stream bodyStream = head.HasChunkedTransferEncoding
                    ? new ChunkedRequestBodyStream(transport, initialBodyBytes, options.MaxBodySizeBytes)
                    : new RequestBodyStream(transport, initialBodyBytes, head.ContentLength ?? 0);
                return new HttpRequestReadResult(head, headerBytes, bodyStream);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    private HttpRequestHead ParseHead(byte[] headerBytes)
    {
        var headerText = Encoding.UTF8.GetString(headerBytes);
        var headerLines = headerText.Split("\r\n", StringSplitOptions.None);

        if (headerLines.Length == 0 || string.IsNullOrWhiteSpace(headerLines[0]))
        {
            throw HttpRequestRejectedException.BadRequest("Missing request line");
        }

        if (headerLines[0].Length > options.MaxRequestLineSizeBytes)
        {
            throw HttpRequestRejectedException.FromStatus(HttpCodes.URI_TOO_LONG, "Request line too large");
        }

        var parsedHeaderCount = 0;
        foreach (var line in headerLines.Skip(1))
        {
            if (string.IsNullOrEmpty(line))
            {
                break;
            }

            parsedHeaderCount++;
        }

        if (parsedHeaderCount > options.MaxHeaders)
        {
            throw HttpRequestRejectedException.FromStatus(HttpCodes.REQUEST_HEADER_FIELDS_TOO_LARGE, "Too many headers");
        }

        var requestLineParts = headerLines[0].Split(' ');
        if (requestLineParts.Length != 3 || !IsToken(requestLineParts[0]) || requestLineParts[1].Length == 0)
        {
            throw HttpRequestRejectedException.BadRequest("Malformed request line");
        }

        var httpVersion = requestLineParts[2];
        if (httpVersion is not ("HTTP/1.1" or "HTTP/1.0"))
        {
            throw HttpRequestRejectedException.FromStatus(HttpCodes.HTTP_VERSION_NOT_SUPPORTED, "HTTP version not supported");
        }

        long? contentLength = null;
        var expectContinue = false;
        var contentType = string.Empty;
        var transferEncoding = string.Empty;
        var parsedHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in headerLines.Skip(1))
        {
            if (string.IsNullOrEmpty(line))
            {
                break;
            }

            if (line[0] is ' ' or '\t')
            {
                throw HttpRequestRejectedException.BadRequest("Obsolete header line folding is not supported");
            }

            var separatorIndex = line.IndexOf(':');
            if (separatorIndex <= 0)
            {
                throw HttpRequestRejectedException.BadRequest("Malformed request header");
            }

            // RFC 9112 5.1: no whitespace is allowed between the field name and the colon.
            var headerName = line[..separatorIndex];
            if (!IsToken(headerName))
            {
                throw HttpRequestRejectedException.BadRequest("Malformed request header name");
            }

            var headerValue = line[(separatorIndex + 1)..].Trim(' ', '\t');
            if (ContainsControlCharacters(headerValue))
            {
                throw HttpRequestRejectedException.BadRequest("Invalid character in header value");
            }

            if (!parsedHeaders.TryAdd(headerName, headerValue))
            {
                if (NonRepeatableHeaders.Contains(headerName))
                {
                    throw HttpRequestRejectedException.BadRequest($"Duplicate header not allowed: {headerName}");
                }

                parsedHeaders[headerName] = string.Concat(parsedHeaders[headerName], ", ", headerValue);
                continue;
            }

            if (headerName.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                if (!long.TryParse(headerValue, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedContentLength))
                {
                    throw HttpRequestRejectedException.BadRequest("Invalid Content-Length");
                }

                contentLength = parsedContentLength;
            }

            if (headerName.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                contentType = headerValue;
            }

            if (headerName.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
            {
                transferEncoding = headerValue;
            }

            if (headerName.Equals("Expect", StringComparison.OrdinalIgnoreCase))
            {
                // RFC 9110 section 10.1.1: "100-continue" is the only expectation; anything else is a 417.
                if (!headerValue.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
                {
                    throw HttpRequestRejectedException.FromStatus(HttpCodes.EXPECTATION_FAILED, "Unsupported Expect value");
                }

                expectContinue = true;
            }
        }

        if (contentLength < 0)
        {
            throw HttpRequestRejectedException.BadRequest("Invalid Content-Length");
        }

        var isMultipartUpload = contentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase);
        // Only a bare "chunked" coding is supported; anything else (e.g. "chunked, gzip") is rejected below.
        var hasChunkedTransferEncoding = transferEncoding.Equals("chunked", StringComparison.OrdinalIgnoreCase);
        var hasTransferEncoding = !string.IsNullOrWhiteSpace(transferEncoding);

        if (hasChunkedTransferEncoding && contentLength.HasValue)
        {
            throw HttpRequestRejectedException.BadRequest("Chunked requests cannot include Content-Length");
        }

        if (hasTransferEncoding && !hasChunkedTransferEncoding)
        {
            throw HttpRequestRejectedException.FromStatus(HttpCodes.NOT_IMPLEMENTED, "Unsupported Transfer-Encoding");
        }

        if (httpVersion == "HTTP/1.1" && (!parsedHeaders.TryGetValue("Host", out var hostValue) || string.IsNullOrWhiteSpace(hostValue)))
        {
            throw HttpRequestRejectedException.BadRequest("Missing Host header");
        }

        return new HttpRequestHead(contentLength, contentType, isMultipartUpload, hasChunkedTransferEncoding)
        {
            // HTTP/1.0 clients do not know interim responses.
            ExpectContinue = expectContinue && httpVersion == "HTTP/1.1"
        };
    }

    private static bool IsToken(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var c in value)
        {
            var isTokenChar = c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'
                or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';
            if (!isTokenChar)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ContainsControlCharacters(string value)
    {
        foreach (var c in value)
        {
            if ((c < 0x20 && c != '\t') || c == 0x7F)
            {
                return true;
            }
        }

        return false;
    }
}

internal sealed record HttpRequestHead(long? ContentLength, string ContentType, bool IsMultipartUpload, bool HasChunkedTransferEncoding)
{
    /// <summary>The client waits for "100 Continue" before it sends the body.</summary>
    public bool ExpectContinue { get; init; }

    public static HttpRequestHead Empty { get; } = new(null, string.Empty, false, false);
}

internal sealed class HttpRequestReadResult(HttpRequestHead head, byte[] headerBytes, Stream bodyStream) : IDisposable
{
    public HttpRequestHead Head { get; } = head;
    public byte[] HeaderBytes { get; } = headerBytes;
    public Stream BodyStream { get; } = bodyStream;

    public void Dispose()
    {
        BodyStream.Dispose();
    }
}

internal sealed class HttpRequestRejectedException(int statusCode, string reason) : Exception(reason)
{
    public int StatusCode { get; } = statusCode;

    public static HttpRequestRejectedException FromStatus(int statusCode, string reason)
    {
        return new HttpRequestRejectedException(statusCode, reason);
    }

    public static HttpRequestRejectedException BadRequest(string reason)
    {
        return FromStatus(HttpCodes.BAD_REQUEST, reason);
    }

    public static HttpRequestRejectedException RequestTimeout(string reason)
    {
        return FromStatus(HttpCodes.REQUEST_TIMEOUT, reason);
    }

    public static HttpRequestRejectedException HeaderTooLarge(string reason)
    {
        return FromStatus(HttpCodes.REQUEST_HEADER_FIELDS_TOO_LARGE, reason);
    }
}
