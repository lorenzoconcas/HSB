// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Constants.TLS;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HSB.Routing;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Reading the request envelope: body buffering, multipart uploads and the early error responses.
public partial class Server
{
    private async Task<RequestEnvelope?> ReadRequestEnvelopeAsync(ITransportConnection transport)
    {
        HttpRequestReadResult? requestReadResult;
        try
        {
            requestReadResult = await new HttpRequestReader(_config.Http).ReadAsync(transport);
        }
        catch (HttpRequestRejectedException ex)
        {
            _config.Log.Warning($"Closing connection: {ex.Message}");
            await SendSimpleResponseAsync(transport, ex.StatusCode, ex.Message);
            return null;
        }
        catch (Exception ex) when (IsExpectedDisconnect(ex))
        {
            transport.Close();
            return null;
        }

        if (requestReadResult == null)
        {
            return null;
        }

        var headInfo = requestReadResult.Head;
        if (transport is SyntheticRequestTransport {LiveBody: { } liveBody})
        {
            // HTTP/2 and HTTP/3 already resolved the route and its limit; the head carries no body
            requestReadResult.Dispose();
            var body = new StreamedRequestBody(liveBody, transport, headInfo.ExpectContinue, ownsConnection: false);
            return new RequestEnvelope(requestReadResult.HeaderBytes, [], null, null) {StreamedBody = body};
        }

        var hasRequestBody = headInfo.HasChunkedTransferEncoding || headInfo.ContentLength is > 0;
        var streaming = hasRequestBody ? FindStreamBody(requestReadResult.HeaderBytes) : null;
        var maxBodySize = streaming is {MaxBytes: > 0} ? streaming.MaxBytes : _config.Http.MaxBodySizeBytes;

        if (headInfo.ContentLength is > 0 && headInfo.ContentLength > maxBodySize)
        {
            requestReadResult.Dispose();
            await SendSimpleResponseAsync(transport, HttpCodes.PAYLOAD_TOO_LARGE, "Request body too large");
            return null;
        }

        if (streaming != null)
        {
            // Nothing is read now: the body stays on the wire until the handler asks for it, so the stream changes owner.
            SetIdleTimeout(requestReadResult.BodyStream, _config.Http.BodyReadTimeoutSeconds);
            if (requestReadResult.BodyStream is ChunkedRequestBodyStream chunked)
            {
                chunked.MaxBodySizeBytes = maxBodySize;
            }

            var body = new StreamedRequestBody(requestReadResult.BodyStream, transport, headInfo.ExpectContinue,
                ownsConnection: transport is not SyntheticRequestTransport);
            return new RequestEnvelope(requestReadResult.HeaderBytes, [], null, null) {StreamedBody = body};
        }

        using (requestReadResult)
        {

            // The size limit was checked above, so the body is acceptable: tell a waiting client to send it.
            if (headInfo.ExpectContinue && hasRequestBody)
            {
                await transport.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray());
            }
            if (!hasRequestBody)
            {
                return new RequestEnvelope(requestReadResult.HeaderBytes, [], null, null)
                {
                    Leftover = LeftoverOf(requestReadResult.BodyStream)
                };
            }

            if (headInfo.IsMultipartUpload)
            {
                if (!await _uploadConcurrencyLimiter.WaitAsync(0))
                {
                    var remoteIp = transport.RemoteEndPoint is IPEndPoint endpoint
                        ? endpoint.Address.ToString()
                        : "unknown";
                    _config.Log.Warning($"[UPLOAD][ERROR] client={remoteIp} reason=too_many_uploads");
                    await SendSimpleResponseAsync(transport, HttpCodes.TOO_MANY_REQUESTS, "Too many uploads");
                    return null;
                }

                var uploadLease = new SemaphoreLease(_uploadConcurrencyLimiter);
                try
                {
                    SetIdleTimeout(requestReadResult.BodyStream, _config.Upload.TimeoutSeconds);
                    var multipartFormData = await ParseMultipartRequestAsync(
                        requestReadResult.BodyStream,
                        requestReadResult.HeaderBytes,
                        headInfo,
                        transport);
                    if (multipartFormData == null)
                    {
                        uploadLease.Dispose();
                        return null;
                    }

                    // The multipart parser stops at the closing boundary: consume what is left of the declared body
                    // so the next request on this connection starts exactly at its first byte.
                    await DrainBodyAsync(requestReadResult.BodyStream);
                    return new RequestEnvelope(requestReadResult.HeaderBytes, [], null, uploadLease, multipartFormData)
                    {
                        Leftover = LeftoverOf(requestReadResult.BodyStream)
                    };
                }
                catch
                {
                    uploadLease.Dispose();
                    throw;
                }
            }

            SetIdleTimeout(requestReadResult.BodyStream, _config.Http.BodyReadTimeoutSeconds);
            var bodyBytes = await ReadRequestBodyIntoMemoryAsync(requestReadResult.BodyStream, headInfo, transport);
            return bodyBytes == null
                ? null
                : new RequestEnvelope(requestReadResult.HeaderBytes, bodyBytes, null, null)
                {
                    Leftover = LeftoverOf(requestReadResult.BodyStream)
                };
        }
    }

    private async Task<byte[]?> ReadRequestBodyIntoMemoryAsync(Stream bodyStream, HttpRequestHead headInfo,
        ITransportConnection transport)
    {
        transport.SetTimeouts(_config.Http.BodyReadTimeoutSeconds * 1000, _config.Http.KeepAliveTimeoutSeconds * 1000);

        var readBuffer = new byte[_config.Http.ReadBufferSizeBytes];
        var expectedLength = headInfo.ContentLength;

        if (expectedLength.HasValue)
        {
            if (expectedLength.Value > int.MaxValue)
            {
                await SendSimpleResponseAsync(transport, HttpCodes.PAYLOAD_TOO_LARGE,
                    "Request body too large for buffered read");
                return null;
            }

            // Allocate as the data actually arrives: trusting the declared Content-Length up front would let a client
            // reserve up to MaxBodySizeBytes of server memory per connection just by sending headers.
            var bodyBytes = new byte[(int) Math.Min(expectedLength.Value, 64 * 1024)];
            var totalReadFixed = 0;

            while (totalReadFixed < expectedLength.Value)
            {
                int read;
                try
                {
                    var chunkSize = Math.Min(readBuffer.Length, (int) (expectedLength.Value - totalReadFixed));
                    read = await bodyStream.ReadAsync(readBuffer.AsMemory(0, chunkSize));
                }
                catch (HttpRequestRejectedException ex)
                {
                    await SendSimpleResponseAsync(transport, ex.StatusCode, ex.Message);
                    return null;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    _config.Log.Warning("Closing connection: body receive timeout");
                    await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Body receive timeout");
                    return null;
                }
                catch (IOException ex) when (ex.InnerException is SocketException {SocketErrorCode: SocketError.TimedOut})
                {
                    _config.Log.Warning("Closing connection: body receive timeout");
                    await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Body receive timeout");
                    return null;
                }
                catch (Exception ex) when (IsExpectedDisconnect(ex))
                {
                    transport.Close();
                    return null;
                }

                if (read <= 0)
                {
                    transport.Close();
                    return null;
                }

                if (totalReadFixed + read > bodyBytes.Length)
                {
                    Array.Resize(ref bodyBytes, (int) Math.Min(expectedLength.Value, Math.Max((long) bodyBytes.Length * 2, (long) totalReadFixed + read)));
                }

                Buffer.BlockCopy(readBuffer, 0, bodyBytes, totalReadFixed, read);
                totalReadFixed += read;
            }

            if (totalReadFixed != bodyBytes.Length)
            {
                Array.Resize(ref bodyBytes, totalReadFixed);
            }

            return bodyBytes;
        }

        await using var memory = new MemoryStream(_config.Http.ReadBufferSizeBytes);
        long totalRead = 0;

        while (true)
        {
            int read;
            try
            {
                read = await bodyStream.ReadAsync(readBuffer);
            }
            catch (HttpRequestRejectedException ex)
            {
                await SendSimpleResponseAsync(transport, ex.StatusCode, ex.Message);
                return null;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                _config.Log.Warning("Closing connection: body receive timeout");
                await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Body receive timeout");
                return null;
            }
            catch (IOException ex) when (ex.InnerException is SocketException {SocketErrorCode: SocketError.TimedOut})
            {
                _config.Log.Warning("Closing connection: body receive timeout");
                await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Body receive timeout");
                return null;
            }
            catch (Exception ex) when (IsExpectedDisconnect(ex))
            {
                transport.Close();
                return null;
            }

            if (read <= 0)
            {
                if (expectedLength.HasValue && totalRead < expectedLength.Value)
                {
                    transport.Close();
                    return null;
                }

                break;
            }

            totalRead += read;
            if (totalRead > _config.Http.MaxBodySizeBytes)
            {
                await SendSimpleResponseAsync(transport, HttpCodes.PAYLOAD_TOO_LARGE, "Request body too large");
                return null;
            }

            await memory.WriteAsync(readBuffer.AsMemory(0, read));
        }

        return memory.ToArray();
    }

    private async Task<MultiPartFormData?> ParseMultipartRequestAsync(
        Stream bodyStream,
        byte[] headerBytes,
        HttpRequestHead headInfo,
        ITransportConnection transport)
    {
        if (!TryExtractMultipartBoundary(headerBytes, out var boundary))
        {
            await SendSimpleResponseAsync(transport, HttpCodes.BAD_REQUEST, "Missing multipart boundary");
            return null;
        }

        transport.SetTimeouts(_config.Upload.TimeoutSeconds * 1000, _config.Http.KeepAliveTimeoutSeconds * 1000);

        var clientIp = transport.RemoteEndPoint is IPEndPoint endpoint ? endpoint.Address.ToString() : "unknown";
        var startedAt = Stopwatch.StartNew();
        long received = 0;
        var nextProgressThreshold = 64L * 1024L * 1024L;
        var uploadSizeLabel = headInfo.ContentLength?.ToString() ?? "chunked";

        _config.Log.Info($"[UPLOAD][START] client={clientIp} size={uploadSizeLabel} mime=\"{headInfo.ContentType}\"");

        await using var trackedStream = new ProgressTrackingReadStream(bodyStream, bytesRead =>
        {
            received += bytesRead;
            if (received < nextProgressThreshold) return;
            if (headInfo.ContentLength.HasValue)
            {
                var remaining = Math.Max(0, headInfo.ContentLength.Value - received);
                _config.Log.Info(
                    $"[UPLOAD][PROGRESS] client={clientIp} received={received} remaining={remaining}");
            }
            else
            {
                _config.Log.Info($"[UPLOAD][PROGRESS] client={clientIp} received={received}");
            }

            nextProgressThreshold += 64L * 1024L * 1024L;
        });

        try
        {
            var multipart = MultiPartFormData.Parse(
                trackedStream,
                boundary,
                _config.Upload,
                _config.Http,
                leaveSourceStreamOpen: true);

            _config.Log.Info(
                $"[UPLOAD][DONE] client={clientIp} size={received} durationMs={startedAt.ElapsedMilliseconds}");
            return multipart;
        }
        catch (MultipartParseException ex)
        {
            _config.Log.Warning($"[UPLOAD][ERROR] client={clientIp} reason={SanitizeLogToken(ex.Message)}");
            await SendSimpleResponseAsync(transport, ex.StatusCode, ex.Message);
            return null;
        }
        catch (HttpRequestRejectedException ex)
        {
            _config.Log.Warning($"[UPLOAD][ERROR] client={clientIp} reason={SanitizeLogToken(ex.Message)}");
            await SendSimpleResponseAsync(transport, ex.StatusCode, ex.Message);
            return null;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
        {
            _config.Log.Warning($"[UPLOAD][ERROR] client={clientIp} reason=timeout");
            await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Upload timeout");
            return null;
        }
        catch (IOException ex) when (ex.InnerException is SocketException {SocketErrorCode: SocketError.TimedOut})
        {
            _config.Log.Warning($"[UPLOAD][ERROR] client={clientIp} reason=timeout");
            await SendSimpleResponseAsync(transport, HttpCodes.REQUEST_TIMEOUT, "Upload timeout");
            return null;
        }
        catch (Exception ex) when (IsExpectedDisconnect(ex))
        {
            _config.Log.Warning($"[UPLOAD][ERROR] client={clientIp} reason=client_disconnect");
            return null;
        }
    }

    private async Task SendSimpleResponseAsync(ITransportConnection transport, int statusCode, string message)
    {
        try
        {
            var payload = Encoding.UTF8.GetBytes(message);
            var response = Encoding.UTF8.GetBytes(
                $"HTTP/1.1 {statusCode} {HttpUtils.StatusCodeAsString(statusCode)}\r\n" +
                $"Content-Type: text/plain; charset=utf-8\r\n" +
                $"Content-Length: {payload.Length}\r\n" +
                "Connection: Close\r\n\r\n");

            await transport.WriteAsync(response);
            if (payload.Length > 0)
            {
                await transport.WriteAsync(payload);
            }
        }
        catch
        {
            // ignored
        }
        finally
        {
            transport.Close();
        }
    }

    private static bool TryExtractMultipartBoundary(byte[] headerBytes, out string boundary)
    {
        boundary = string.Empty;
        var headerText = Encoding.UTF8.GetString(headerBytes);
        var lines = headerText.Split("\r\n");

        foreach (var line in lines)
        {
            if (!line.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line["Content-Type:".Length..].Trim();
            var contentTypeParts = value.Split("boundary=", 2);
            if (contentTypeParts.Length != 2 || string.IsNullOrWhiteSpace(contentTypeParts[1]))
            {
                return false;
            }

            boundary = contentTypeParts[1].Trim().Trim('"');
            return !string.IsNullOrWhiteSpace(boundary);
        }

        return false;
    }

    private static string SanitizeLogToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }

        var sanitized = Regex.Replace(value, @"\s+", "_");
        return sanitized.Length > 80 ? sanitized[..80] : sanitized;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // ignored
        }
    }

    /// <summary>
    /// Bytes already read from the transport that belong to the next request, or null when the body was not
    /// consumed completely (the connection cannot be reused safely).
    /// </summary>
    private static byte[]? LeftoverOf(Stream bodyStream)
    {
        return bodyStream switch
        {
            RequestBodyStream { IsComplete: true } fixedLength => fixedLength.Remaining.ToArray(),
            ChunkedRequestBodyStream { IsComplete: true } chunked => chunked.Remaining.ToArray(),
            _ => null
        };
    }

    private static void SetIdleTimeout(Stream bodyStream, int seconds)
    {
        var timeout = TimeSpan.FromSeconds(Math.Max(1, seconds));
        switch (bodyStream)
        {
            case RequestBodyStream fixedLength: fixedLength.IdleTimeout = timeout; break;
            case ChunkedRequestBodyStream chunked: chunked.IdleTimeout = timeout; break;
        }
    }

    private static async Task DrainBodyAsync(Stream bodyStream)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (await bodyStream.ReadAsync(buffer) > 0)
            {
            }
        }
        catch (Exception ex) when (ex is HttpRequestRejectedException or IOException or SocketException)
        {
            // Leftover stays null for an incomplete body, which makes the caller close the connection.
        }
    }

    private sealed class RequestEnvelope(
        byte[] headerBytes,
        byte[] bodyBytes,
        string? bodyTempFilePath,
        SemaphoreLease? uploadLease,
        MultiPartFormData? multipartFormData = null) : IDisposable
    {
        private readonly byte[]? leftover;

        /// <summary>Bytes of the next request, or null while the body has not been consumed completely.</summary>
        public byte[]? Leftover
        {
            get => StreamedBody == null ? leftover : LeftoverOf(StreamedBody.Framed);
            init => leftover = value;
        }

        public StreamedRequestBody? StreamedBody { get; init; }
        public byte[] HeaderBytes { get; } = headerBytes;
        public byte[] BodyBytes { get; } = bodyBytes;
        public string? BodyTempFilePath { get; } = bodyTempFilePath;
        public MultiPartFormData? MultipartFormData { get; } = multipartFormData;
        private SemaphoreLease? UploadLease { get; } = uploadLease;

        public void Dispose()
        {
            StreamedBody?.Release();
            MultipartFormData?.Dispose();
            UploadLease?.Dispose();
        }
    }

    private sealed class SemaphoreLease(SemaphoreSlim semaphore) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 1)
            {
                return;
            }

            semaphore.Release();
        }
    }
}
