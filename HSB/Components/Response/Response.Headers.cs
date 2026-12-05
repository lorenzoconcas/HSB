// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using HSB.Constants;
using HSB.Components;
using System.Net.Security;
using HSB.Utils;

namespace HSB;

// Header serialization (GetHeaders), CORS headers, content processing and socket helpers.
public partial class Response
{
    #region Utils

    public void SetCors(Cors cors)
    {
        this.cors = cors;
    }

    /// <summary>
    /// Does a basic content-processing of a given HTML file
    /// </summary>
    /// <param name="content">Name of the attribute</param>
    private string ProcessContent(string content)
    {
        foreach (var attr in attributes.ToArray())
        {
            content = content.Replace($"#{{{attr.Key}}}", attr.Value);
        }

        return content;
    }


    /// <summary>
    /// Calculate the header of an HTTP Response
    /// </summary>
    /// <param name="responseCode">The response status code</param>
    /// <param name="size">Size in bytes of the body</param>
    /// <param name="contentType">Mimetype of the body</param>
    /// <param name="customHeaders">Optional headers</param>
    /// <returns></returns>
    private string GetHeaders(int responseCode, long size, string contentType,
        Dictionary<string, string>? customHeaders = null)
    {
        headersWritten = true;
        var globalHeadersSnapshot = config.CustomGlobalHeaders.ToArray();
        var globalCookiesSnapshot = config.CustomGlobalCookies.ToArray();
        KeyValuePair<string, string>[] responseHeadersSnapshot;

        string[] responseCookiesSnapshot;
        lock (responseHeaders)
        {
            responseHeadersSnapshot = responseHeaders.ToArray();
        }

        lock (responseCookies)
        {
            responseCookiesSnapshot = responseCookies.ToArray();
        }

        var globalCorsOriginsSnapshot = config.Cors?.AllowedOrigins?.ToArray();
        var corsOriginsSnapshot = cors?.AllowedOrigins?.ToArray();

        var mergedHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in globalHeadersSnapshot)
        {
            mergedHeaders[header.Key] = header.Value;
        }

        foreach (var header in responseHeadersSnapshot)
        {
            mergedHeaders[header.Key] = header.Value;
        }

        if (customHeaders != null)
        {
            foreach (var header in customHeaders)
            {
                mergedHeaders[header.Key] = header.Value;
            }
        }

        var hasTransferEncodingHeader = mergedHeaders.ContainsKey("Transfer-Encoding");
        var hasContentTypeHeader = mergedHeaders.ContainsKey("Content-Type");

        var currentTime = FormatHttpDate(DateTime.UtcNow);

        var headers = $"{HttpUtils.ProtocolAsString(request.Protocol)} {responseCode} {HttpUtils.StatusCodeAsString(responseCode)}{NewLine}";
        headers += "Date: " + currentTime + NewLine;
        if (config.CustomServerName != "")
            headers += $"Server: {config.CustomServerName}{NewLine}";
        else
            headers += $"Server: HSB-#/{VersionInfo.Current} ({GetOsInfo()})" + NewLine;

        if (!mergedHeaders.ContainsKey("Last-Modified"))
        {
            headers += $"Last-Modified: {currentTime}{NewLine}";
        }

        // 1xx and 204 must not carry Content-Length; every other response declares its length (redirects included:
        // without it a client on a persistent connection would wait for a body that never comes).
        var allowsContentLength = responseCode is >= 200 and not 204 and not 304;
        if (allowsContentLength && responseCode is >= 300 and <= 399 && !hasTransferEncodingHeader)
        {
            headers += $"Content-Length: {size}{NewLine}";
        }

        if (responseCode is < 300 or > 399)
        {
            if (allowsContentLength && !hasTransferEncodingHeader)
            {
                headers += $"Content-Length: {size}{NewLine}";
            }

            if (!hasContentTypeHeader)
            {
                headers += $"Content-Type: {contentType}{NewLine}";
            }
        }

        // Only the redirecting 3xx codes need a Location; 304 Not Modified (and 300, 305) are not redirects.
        if (responseCode is 301 or 302 or 303 or 307 or 308 && !mergedHeaders.ContainsKey("Location"))
        {
            throw new InvalidOperationException($"A {responseCode} response needs a Location header");
        }

        foreach (var header in mergedHeaders)
        {
            if (header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && !hasTransferEncodingHeader)
            {
                continue;
            }

            if (header.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && !hasContentTypeHeader)
            {
                continue;
            }

            headers += $"{HeaderSafety.Sanitize(header.Key)}: {HeaderSafety.Sanitize(header.Value)}{NewLine}";
        }

        if (globalCookiesSnapshot.Length != 0)
        {
            foreach (var c in globalCookiesSnapshot)
            {
                headers += $"Set-Cookie: {HeaderSafety.Sanitize(c.Value.ToString())}{NewLine}";
            }
        }

        if (responseCookiesSnapshot.Length != 0)
        {
            foreach (var cookie in responseCookiesSnapshot)
            {
                headers += $"Set-Cookie: {HeaderSafety.Sanitize(cookie)}{NewLine}";
            }
        }

        //CORS: a browser accepts a single Access-Control-Allow-Origin value, so the header carries either "*"
        //or the (validated) origin of this request, never the whole configured list.
        var corsAllowOrigin = ResolveCorsAllowOrigin(globalCorsOriginsSnapshot, corsOriginsSnapshot);
        if (corsAllowOrigin != null)
        {
            headers += $"Access-Control-Allow-Origin: {HeaderSafety.Sanitize(corsAllowOrigin)}{NewLine}";
            var exposed = config.Cors?.ExposedHeaders;
            if (exposed is { Count: > 0 })
            {
                headers += $"Access-Control-Expose-Headers: {HeaderSafety.Sanitize(string.Join(", ", exposed))}{NewLine}";
            }
            if (corsAllowOrigin != "*")
            {
                headers += $"Vary: Origin{NewLine}";
            }
        }

        /*   if (request.GetHeaders["Connection"] != null)
           {
               headers += $"Connection: {request.GetHeaders["Connection"]}";
           }
           else
           {*/
        //visit https://httpwg.org/specs/rfc9113.html#ConnectionSpecific, p8.2.2 (27-Jun-23)
        var hasConnectionHeader = mergedHeaders.ContainsKey("Connection");

        if ((request.Protocol == HttpProtocol.Http10 ||
             request.Protocol == HttpProtocol.Http11) &&
            !hasConnectionHeader)

        {
            headers += EffectiveKeepAlive
                ? request.Protocol == HttpProtocol.Http10 ? $"Connection: keep-alive{NewLine}" : string.Empty
                : $"Connection: Close{NewLine}";
        }

        //}
        headers += NewLine;
        return headers;
    }

    private string? ResolveCorsAllowOrigin(string[]? globalOrigins, string[]? routeOrigins)
    {
        if (globalOrigins == null && routeOrigins == null)
        {
            return null;
        }

        var allowed = (globalOrigins ?? []).Concat(routeOrigins ?? []).ToArray();
        if (allowed.Length == 0 || allowed.Contains("*"))
        {
            return "*";
        }

        return request.Headers.TryGetValue("Origin", out var origin) && allowed.Contains(origin)
            ? origin
            : null;
    }

    private static object GetOsInfo()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return Environment.OSVersion.ToString().Replace("Unix", "macOS");
        }

        return Environment.OSVersion;
    }

    private void SendStream(Stream stream, long length, string mimeType, int statusCode,
        Dictionary<string, string>? customHeaders = null)
    {
        // "length" is what the response declares and sends: the whole stream, or the requested byte range.
        long remaining = length;
        var headers = GetHeaders(statusCode, length, mimeType, customHeaders);
        SendInternal(Encoding.UTF8.GetBytes(headers), disconnect: false, throwOnError: false);

        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (!streamClosed && remaining > 0)
            {
                var read = stream.Read(buffer, 0, (int) Math.Min(buffer.Length, remaining));
                if (read <= 0)
                {
                    break;
                }

                remaining -= read;

                if (!OmitBody)
                {
                    SendInternal(buffer.AsMemory(0, read), disconnect: false, throwOnError: false);
                }
            }
        }
        catch
        {
            // part of the body is gone: nothing else may be written, an error page included
            Abandon();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (streamClosed)
        {
            return;
        }

        if (!OmitBody && remaining > 0)
        {
            config.Log.Warning($"{request.Method} '{request.Path}': the content ended {remaining} bytes early, closing the connection");
            Abandon();
            return;
        }

        FinishResponse(transport.Close);
    }

    /// <summary>Gives up a response that cannot be completed: the connection is closed and not used again.</summary>
    private void Abandon()
    {
        streamClosed = true;
        transport.Close();
    }

    private static bool IsExpectedDisconnect(Exception exception)
    {
        return exception switch
        {
            IOException { InnerException: SocketException innerSocketException } => IsExpectedSocketError(innerSocketException.SocketErrorCode),
            ObjectDisposedException => true,
            SocketException socketException => IsExpectedSocketError(socketException.SocketErrorCode),
            _ => false
        };
    }

    private static bool IsExpectedSocketError(SocketError socketError)
    {
        return socketError is
            SocketError.ConnectionAborted or
            SocketError.ConnectionReset or
            SocketError.Shutdown or
            SocketError.NotConnected or
            SocketError.OperationAborted or
            SocketError.TimedOut;
    }

    #endregion
}
