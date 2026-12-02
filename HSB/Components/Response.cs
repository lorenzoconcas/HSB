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
using HSB.Exceptions;
using System.Net.Security;
using HSB.Constants.TLS.Manual;
using HSB.Utils;

namespace HSB;

public partial class Response(
    Socket socket,
    Request request,
    Configuration c,
    SslStream? sslStream,
    Tls12Handler? tlsHandler = null)
{
    private const string NewLine = "\r\n";

    private readonly Socket socket = socket;
    private readonly SslStream? sslStream = sslStream;
    private readonly Tls12Handler? _tlsHandler = tlsHandler;
    private readonly Request request = request;
    private readonly Configuration config = c;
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

    /// <summary>True when one complete, correctly framed response was written and the connection may serve the next request.</summary>
    internal bool CanReuseConnection => EffectiveKeepAlive && responseCompleted && !rawBytesSent && !streamClosed;

    /// <summary>Keep-alive unless the server started shutting down after the request was accepted.</summary>
    private bool EffectiveKeepAlive => KeepAlive && !config.ShuttingDown;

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

        close();
    }

    private Cors? cors;


    #region Global Send methods

    /// <summary>
    /// Send an un modified byte array to the socket
    /// </summary>
    /// <param name="data"></param>
    /// <param name="disconnect"></param>
    public void Send(byte[] data, bool disconnect = true)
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
        try
        {
            if (_tlsHandler != null)
            {
                if (data.IsEmpty)
                {
                    // nothing to write (empty body, HEAD): only the end-of-response handling below applies
                }
                else if (MemoryMarshal.TryGetArray(data, out var segment) && segment.Array != null)
                {
                    _tlsHandler.Write(segment.Array, segment.Offset, segment.Count);
                }
                else
                {
                    var bytes = data.ToArray();
                    _tlsHandler.Write(bytes, 0, bytes.Length);
                }

                if (disconnect)
                    FinishResponse(SafeCloseSocket);
            }
            else if (sslStream != null)
            {
                if (!data.IsEmpty)
                {
                    sslStream.Write(data.Span);
                }
                if (disconnect)
                    FinishResponse(SafeCloseSslStream);
            }
            else
            {
                var totalSent = 0;
                while (totalSent < data.Length)
                {
                    var sent = socket.Send(data.Span[totalSent..], SocketFlags.None);
                    if (sent <= 0)
                    {
                        throw new SocketException((int) SocketError.ConnectionReset);
                    }

                    totalSent += sent;
                }

                if (disconnect)
                {
                    FinishResponse(SafeCloseSocket);
                }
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
            config.Debug.WARNING($"HTTP response send failed: {e.Message}");
        }
    }

    internal int Read(byte[] buffer, int offset, int count)
    {
        if (_tlsHandler != null)
        {
            return _tlsHandler.Read(buffer, offset, count);
        }

        if (sslStream != null)
        {
            return sslStream.Read(buffer, offset, count);
        }

        return socket.Receive(buffer, offset, count, SocketFlags.None);
    }

    /// <summary>Asynchronous read: a WebSocket waiting for data no longer parks a thread.</summary>
    internal ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken = default)
    {
        if (_tlsHandler != null)
        {
            // The experimental handler has no async API; keep it off the caller's thread.
            return new ValueTask<int>(Task.Run(() => _tlsHandler.Read(buffer, offset, count), cancellationToken));
        }

        if (sslStream != null)
        {
            return sslStream.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
        }

        return socket.ReceiveAsync(buffer.AsMemory(offset, count), SocketFlags.None, cancellationToken);
    }

    internal void SetReadTimeout(int timeoutMilliseconds)
    {
        socket.ReceiveTimeout = timeoutMilliseconds;

        if (sslStream != null)
        {
            sslStream.ReadTimeout = timeoutMilliseconds;
        }
    }

    internal void SetWriteTimeout(int timeoutMilliseconds)
    {
        socket.SendTimeout = timeoutMilliseconds;

        if (sslStream != null)
        {
            sslStream.WriteTimeout = timeoutMilliseconds;
        }
    }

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

        byte[] bodyBytes = Encoding.UTF8.GetBytes(data);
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
            var encoding = EncodingUtils.GetEncoding(path);

            Send(content, MimeTypeUtils.TEXT_HTML + $"; charset={encoding.BodyName}", customHeaders: customHeaders);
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
    /// <param name="encoding">Encoding of the document</param>
    /// <param name="customHeaders">Optional headers</param>
    public void SendHtmlContent(string content, bool process = false, int statusCode = HttpCodes.OK,
        string encoding = "UTF-8", Dictionary<string, string>? customHeaders = null)
    {
        if (process)
            content = ProcessContent(content);
        Send(content, MimeTypeUtils.TEXT_HTML + $"; charset={encoding}", statusCode, customHeaders);
    }

    /// <summary>
    /// Loads a file from a given path and sends an HTTP Response
    /// </summary>
    /// <param name="absPath">Path (absolute) of the file</param>
    /// <param name="mimeType">MimeType of the file</param>
    /// <param name="statusCode">Response status code</param>
    /// <param name="customHeaders"></param> 
    public void SendFile(string absPath, string? mimeType = null, int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var mime = mimeType ??
                   MimeTypeUtils.GetMimeType(Path.GetExtension(absPath)) ?? MimeTypeUtils.APPLICATION_OCTET;
        using var stream = new FileStream(absPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
        SendStream(stream, stream.Length, mime, statusCode, customHeaders);
    }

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
    public void SendObject(object? obj, string fileName = "", int statusCode = HttpCodes.OK, string mime = "text/plain",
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
                SendJson(obj, statusCode, false, true);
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

    /// <summary>
    /// Shorthand for SendCode
    /// </summary>
    /// <param name="statusCode"></param>
    public void Send(int statusCode)
    {
        SendCode(statusCode);
    }

    #endregion






}
