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

public partial class Response
{
    // Responses are created by the server (one per request); applications receive them in their handlers.
    internal Response(IResponseTransport transport, Request request, Configuration c)
    {
        this.transport = transport;
        this.request = request;
        config = c;
    }

    private const string NewLine = "\r\n";

    private readonly IResponseTransport transport;
    private readonly Request request;
    private readonly Configuration config;
    readonly Dictionary<string, string> attributes = [];
    readonly Dictionary<string, string> responseHeaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> responseCookies = [];
    private volatile bool streamClosed;

    /// <summary>
    /// Set by the server before the handler runs: the client and the server policy allow this connection to carry
    /// more requests after this response. The response then declares its framing instead of closing the socket.
    /// </summary>
    internal bool KeepAlive { get; set; }

    private volatile bool responseCompleted;
    private volatile bool rawBytesSent;
    private volatile bool headersWritten;

    /// <summary>True once the headers of the response have been composed: what is added later does not reach the client.</summary>
    internal bool HeadersWritten => headersWritten;

    /// <summary>True when one complete, correctly framed response was written and the connection may serve the next request.</summary>
    internal bool CanReuseConnection => EffectiveKeepAlive && responseCompleted && !rawBytesSent && !streamClosed;

    /// <summary>Keep-alive unless the server started shutting down after the request was accepted.</summary>
    private bool EffectiveKeepAlive
    {
        get
        {
            // Latched: a response that starts while body bytes are still unread announces that the connection closes.
            if (request.StreamedBody is {BlocksConnection: true})
            {
                KeepAlive = false;
            }

            return KeepAlive && !config.ShuttingDown;
        }
    }

    /// <summary>The response is written but the connection is left to the server, which closes it gently.</summary>
    private bool closeDeferred;

    /// <summary>A HEAD response carries the headers of the GET response but never its body (RFC 9110 section 9.3.2).</summary>
    private bool OmitBody => request.Method == HSB.Constants.HttpMethod.Head;

    /// <summary>Called when a response is fully written: keep the connection open or close it.</summary>
    private void FinishResponse(Action close)
    {
        if (EffectiveKeepAlive && !rawBytesSent)
        {
            responseCompleted = true;
            return;
        }

        // Closing while the client is still sending would reset the connection and could destroy this response.
        if (request.StreamedBody is {BlocksConnection: true})
        {
            closeDeferred = true;
            return;
        }

        close();
    }

    private Cors? cors;


    #region Global Send methods

    /// <summary>
    /// Writes bytes to the connection as they are: no status line and no headers are added
    /// </summary>
    /// <param name="data"></param>
    /// <param name="disconnect"></param>
    public void SendRaw(byte[] data, bool disconnect = true)
    {
        // Raw bytes: HSB cannot know whether they form a complete, framed HTTP response, so the connection
        // is not reused after them.
        rawBytesSent = true;
        SendInternal(data.AsMemory(), disconnect, throwOnError: false);
    }

    internal void SendOrThrow(byte[] data, bool disconnect = true)
    {
        rawBytesSent = true;
        SendInternal(data.AsMemory(), disconnect, throwOnError: true);
    }

    private void SendInternal(ReadOnlyMemory<byte> data, bool disconnect, bool throwOnError)
    {
        if (closeDeferred || responseCompleted)
        {
            // Anything written after a complete response would stay on a persistent connection and be read as the
            // answer to the next request.
            if (disconnect)
            {
                config.Log.Warning($"{request.Method} '{request.Path}': a response was already sent, the new one is dropped");
            }

            return;
        }

        try
        {
            request.StreamedBody?.ResponseStarted();
            transport.Write(data);
            if (disconnect)
            {
                FinishResponse(transport.Close);
            }
        }
        catch (Exception e) when (!throwOnError && IsExpectedDisconnect(e))
        {
            streamClosed = true;
        }
        catch (Exception e)
        {
            if (throwOnError)
            {
                ExceptionDispatchInfo.Capture(e).Throw();
            }

            streamClosed = true;
            config.Log.Warning($"HTTP response send failed: {e.Message}");
        }
    }

    internal int Read(byte[] buffer, int offset, int count) => transport.Read(buffer, offset, count);

    /// <summary>Asynchronous read: a WebSocket waiting for data no longer parks a thread.</summary>
    internal ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken = default)
        => transport.ReadAsync(buffer, offset, count, cancellationToken);

    internal void SetReadTimeout(int timeoutMilliseconds) => transport.SetReadTimeout(timeoutMilliseconds);

    internal void SetWriteTimeout(int timeoutMilliseconds) => transport.SetWriteTimeout(timeoutMilliseconds);

    /// <summary>
    /// Sends an HTTP Response with the body passed as parameter
    /// </summary>
    /// <param name="data">Body of the response</param>
    /// <param name="mimeType">MimeType of the body</param>
    /// <param name="statusCode">Response status code</param>
    /// <param name="customHeaders">Optional headers</param>
    public void Send(string data, string mimeType = "text/plain", int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var mime = mimeType;

        byte[] bodyBytes = NegotiateBody(Encoding.UTF8.GetBytes(data), mime, statusCode, ref customHeaders);
        var resp = GetHeaders(statusCode, bodyBytes.Length, mime, customHeaders);
        SendInternal(Encoding.UTF8.GetBytes(resp), disconnect: false, throwOnError: false);
        SendInternal(OmitBody ? ReadOnlyMemory<byte>.Empty : bodyBytes, disconnect: true, throwOnError: false);
    }

    /// <summary>
    /// Loads and HTML file from path and sends it as HTTP Response with mimeType = text/html
    /// Optionally it can provide a basic processor function
    /// </summary>
    /// <param name="path">Path of the HTML file</param>
    /// <param name="process">Whether process the document before sending</param>
    /// <param name="customHeaders">Optional headers</param>
    public void SendHtmlFile(string path, bool process = false, Dictionary<string, string>? customHeaders = null)
    {
        try
        {
            var content = File.ReadAllText(path);
            if (process)
                content = ProcessContent(content);

            // whatever the encoding of the file (a BOM tells), the text just read goes out as UTF-8
            Send(content, MimeTypeUtils.TEXT_HTML + "; charset=utf-8", customHeaders: customHeaders);
        }
        catch (Exception)
        {
            //dato che l'invio dei dati è parte nostra, se non riusciamo diamo un errore 500
            SendCode(HttpCodes.INTERNAL_SERVER_ERROR);
            Terminal.Error("Error sending file : " + path);
        }
    }

    /// <summary>
    /// Sends an HTML page passed as string
    /// </summary>
    /// <param name="content">HTML content</param>
    /// <param name="process">Whether process the document before sending</param>
    /// <param name="statusCode">Response status code</param>
    /// <param name="encoding">Name of the encoding the page is sent in, declared as its charset</param>
    /// <param name="customHeaders">Optional headers</param>
    public void SendHtmlContent(string content, bool process = false, int statusCode = HttpCodes.OK,
        string encoding = "UTF-8", Dictionary<string, string>? customHeaders = null)
    {
        if (process)
            content = ProcessContent(content);
        SendFile(Encoding.GetEncoding(encoding).GetBytes(content), MimeTypeUtils.TEXT_HTML + $"; charset={encoding}",
            statusCode, customHeaders);
    }

    // SendFile(string, ...) lives in Response.Files.cs (validators, conditional requests and byte ranges).

    /// <summary>
    /// Sends data to the client
    /// </summary>
    /// <param name="data"></param>
    /// <param name="mimeType"></param>
    /// <param name="statusCode"></param>
    /// <param name="customHeaders"></param>
    public void SendFile(byte[] data, string mimeType, int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var mime = mimeType;
        data = NegotiateBody(data, mime, statusCode, ref customHeaders);
        var headers = GetHeaders(statusCode, data.Length, mime, customHeaders);
        SendInternal(Encoding.UTF8.GetBytes(headers), disconnect: false, throwOnError: false);
        SendInternal(OmitBody ? ReadOnlyMemory<byte>.Empty : data, disconnect: true, throwOnError: false);
    }

    /// <summary>
    /// Sends a generic object to the client, with possible optimization (string, byte[], FilePart, generic object)
    /// </summary>
    /// <param name="obj"></param>
    /// <param name="fileName"></param>
    /// <param name="statusCode"></param>
    /// <param name="customHeaders"></param>
    /// <param name="mime"></param>
    internal void SendObject(object? obj, string fileName = "", int statusCode = HttpCodes.OK, string mime = "text/plain",
        Dictionary<string, string>? customHeaders = null)
    {
        switch (obj)
        {
            case null:
                return;
            case string str when fileName != "":
                Send(str, MimeTypeUtils.GetMimeType(Path.GetExtension(fileName)) ?? mime, statusCode, customHeaders);
                break;
            case string str:
                Send(str, mimeType: mime, statusCode: statusCode, customHeaders: customHeaders);
                break;
            case byte[] bytes:
                // Embedded resources arrive as bytes: they need a status line and headers like any other response.
                SendFile(bytes, MimeTypeUtils.GetMimeType(Path.GetExtension(fileName)) ?? mime, statusCode, customHeaders);
                break;
            case FilePart filePart:
                SendFile(filePart, statusCode, customHeaders);
                break;
            default:
                Json(obj, statusCode, new JsonSerializerOptions {WriteIndented = true});
                break;
        }
    }

    /// <summary>
    /// Send a FilePart to the client
    /// </summary>
    /// <param name="filePart"></param>
    /// <param name="statusCode"></param>
    /// <param name="customHeaders"></param>
    public void SendFile(FilePart filePart, int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        using var stream = filePart.OpenReadStream();
        SendStream(stream, filePart.Length, filePart.GetMimeType(), statusCode, customHeaders);
    }

    /// <summary>
    /// Send an HTTP Response with no body but with given status code
    /// </summary>
    /// <param name="statusCode"></param>
    public void SendCode(int statusCode)
    {
        // GetHeaders already ends with the blank line: appending another NewLine used to put two stray bytes
        // after the headers of a response that declares an empty body.
        var resp = GetHeaders(statusCode, 0, MimeTypeUtils.TEXT_PLAIN);

        SendInternal(Encoding.UTF8.GetBytes(resp), disconnect: true, throwOnError: false);
    }

    #endregion






}
