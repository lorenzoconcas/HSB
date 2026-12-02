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

public class Response(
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

    private Cors? cors;


    #region Global Send methods

    /// <summary>
    /// Send an un modified byte array to the socket
    /// </summary>
    /// <param name="data"></param>
    /// <param name="disconnect"></param>
    public void Send(byte[] data, bool disconnect = true)
    {
        SendInternal(data.AsMemory(), disconnect, throwOnError: false);
    }

    internal void SendOrThrow(byte[] data, bool disconnect = true)
    {
        SendInternal(data.AsMemory(), disconnect, throwOnError: true);
    }

    private void SendInternal(ReadOnlyMemory<byte> data, bool disconnect, bool throwOnError)
    {
        try
        {
            if (_tlsHandler != null)
            {
                if (MemoryMarshal.TryGetArray(data, out var segment) && segment.Array != null)
                {
                    _tlsHandler.Write(segment.Array, segment.Offset, segment.Count);
                }
                else
                {
                    var bytes = data.ToArray();
                    _tlsHandler.Write(bytes, 0, bytes.Length);
                }

                if (disconnect)
                    SafeCloseSocket();
            }
            else if (sslStream != null)
            {
                sslStream.Write(data.Span);
                if (disconnect)
                    SafeCloseSslStream();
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
                    SafeCloseSocket();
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
        SendInternal(bodyBytes, disconnect: true, throwOnError: false);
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
        SendInternal(data, disconnect: true, throwOnError: false);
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
                Send(bytes);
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

        Send(Encoding.UTF8.GetBytes(resp));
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

    #region Redirect methods

    /// <summary>
    /// Sends a redirect to the client
    /// </summary>
    /// <param name="route"></param>
    /// <param name="statusCode"></param>
    public void Redirect(string route, int statusCode = HttpCodes.FOUND)
    {
        HeaderSafety.EnsureSafe("Location", route);
        if (statusCode < 300 || statusCode > 399)
            throw new InvalidHttpCodeException(statusCode);

        var response = GetHeaders(
            statusCode,
            0,
            MimeTypeUtils.TEXT_PLAIN,
            new Dictionary<string, string>() {{"Location", route}}
        );

        Send(Encoding.UTF8.GetBytes(response));
    }

    #endregion

    #region Staus codes shorthand methods

    //common status codes
    /// <summary>
    /// Bad Request
    /// </summary>
    public void E400()
    {
        SendCode(HttpCodes.BAD_REQUEST);
    }

    /// <summary>
    /// Unauthorized
    /// </summary>
    public void E401()
    {
        SendCode(HttpCodes.UNAUTHORIZED);
    }

    /// <summary>
    /// Not Found
    /// </summary>
    public void E404()
    {
        SendCode(HttpCodes.NOT_FOUND);
    }

    /// <summary>
    /// Internal Server Error
    /// </summary>
    public void E500()
    {
        SendCode(HttpCodes.INTERNAL_SERVER_ERROR);
    }

    #endregion

    #region Json sending related methods

    /// <summary>
    /// Sends an HTTP Response with a JSON body passed as parameter
    /// </summary>
    /// <param name="content">String of the body in JSON format</param>
    /// <param name="statusCode">Set a custom status code if provided</param>
    public void Json(string content, int statusCode = HttpCodes.OK)
    {
        Send(content, "application/json", statusCode);
    }

    /// <summary>
    /// Serializes and sends an Object in JSON format
    /// </summary>
    /// <param name="o">Object to be serialized and sent as response</param>
    /// <param name="options">Options for the serializer (System.Text.Json.JsonSerializer)</param>
    /// <param name="statusCode">Status code of response</param>
    public void Json<T>(T o, JsonSerializerOptions options, int statusCode = HttpCodes.OK)
    {
        Json(JsonSerializer.Serialize(o, options), statusCode);
    }

    /// <summary>
    /// Serialize and sends an Object in JSON Format
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="o"></param>
    /// <param name="includeFields">Whether include fields of the object</param>
    /// <param name="writeIndented"></param>
    /// <param name="statusCode">Status code of response</param>
    public void Json<T>(T o, int statusCode = HttpCodes.OK, bool includeFields = true, bool writeIndented = true)
    {
        JsonSerializerOptions jo = new()
        {
            IncludeFields = includeFields,
            MaxDepth = 0,
            WriteIndented = writeIndented
        };

        Json(JsonSerializer.Serialize(o, jo), statusCode);
    }


    /// <summary>
    /// Alternate name for function JSON
    /// </summary>
    /// <typeparam name="T">Type fo the object to be serialized</typeparam>
    /// <param name="o">Object that will be serialized</param>
    /// <param name="includeFields">If include all private fields</param>
    /// <param name="writeIndented">Set true to indent JSON output</param>
    /// <param name="statusCode">Status code of response</param>
    public void SendJson<T>(T o, int statusCode = HttpCodes.OK, bool includeFields = true, bool writeIndented = true) =>
        Json(o, statusCode, includeFields, writeIndented);

    ///<summary>
    /// Alternate name for function JSON
    /// </summary>
    /// <param name="content"></param>                
    public void SendJson(string content) => Json(content, HttpCodes.OK);

    #endregion

    #region attributes methods

    //function related to a basic preprocessing feature

    /// <summary>
    /// Adds an attribute to the HTML file that will be processed, if it already exists it will be overwritten
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    /// <param name="value">Value of the attribute</param>
    public void AddAttribute(string name, string value)
    {
        attributes[name] = value;
    }

    /// <summary>
    /// Removes an attribute to the HTML file that will be processed
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    public void RemoveAttribute(string name)
    {
        attributes.Remove(name);
    }

    /// <summary>
    /// Retrieves the value of an attribute to the HTML file that will be processed, if it doesn't exist it will return an empty string
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    public string GetAttribute(string name)
    {
        return attributes.GetValueOrDefault(name, string.Empty);
    }

    /// <summary>
    /// Adds a Set-Cookie header to the current response.
    /// Thread-safe because cookies are snapshotted during header generation.
    /// </summary>
    /// <param name="cookie"></param>
    public void AddCookie(string cookie)
    {
        HeaderSafety.EnsureSafe("Set-Cookie", cookie);
        lock (responseCookies)
        {
            responseCookies.Add(cookie);
        }
    }

    public void SetHeader(string name, string value)
    {
        HeaderSafety.EnsureSafe(name, value);
        lock (responseHeaders)
        {
            responseHeaders[name] = value;
        }
    }

    public void RemoveHeader(string name)
    {
        lock (responseHeaders)
        {
            responseHeaders.Remove(name);
        }
    }

    public bool TryGetHeader(string name, out string value)
    {
        lock (responseHeaders)
        {
            return responseHeaders.TryGetValue(name, out value!);
        }
    }

    #endregion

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
        CultureInfo ci = new("en-US");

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

        var globalCorsOriginsSnapshot = config.GlobalCors?.AllowedOrigins?.ToArray();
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

        var currentTime = DateTime.Now.ToString("ddd, dd MMM yyy HH:mm:ss ", ci) + "GMT";

        var headers = $"{HttpUtils.ProtocolAsString(request.Protocol)} {responseCode} {HttpUtils.StatusCodeAsString(responseCode)}{NewLine}";
        headers += "Date: " + currentTime + NewLine;
        if (config.CustomServerName != "")
            headers += $"Server: {config.CustomServerName}{NewLine}";
        else
            headers += $"Server: HSB-#/{Assembly.GetExecutingAssembly().GetName().Version} ({GetOsInfo()})" + NewLine;

        headers += $"Last-Modified: {currentTime}{NewLine}";

        if (responseCode is < 300 or > 399)
        {
            if (!hasTransferEncodingHeader)
            {
                headers += $"Content-Length: {size}{NewLine}";
            }

            if (!hasContentTypeHeader)
            {
                headers += $"Content-Type: {contentType}{NewLine}";
            }
        }

        if (responseCode is >= 300 and <= 399 && !mergedHeaders.ContainsKey("Location"))
        {
            throw new InvalidRedirectRoute();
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
            var exposed = config.GlobalCors?.ExposedHeaders;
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

        if ((request.Protocol == HttpProtocol.HTTP1_0 ||
             request.Protocol == HttpProtocol.HTTP1_1) &&
            !hasConnectionHeader)

        {
            headers += $"Connection: Close{NewLine}";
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
        var headers = GetHeaders(statusCode, length, mimeType, customHeaders);
        SendInternal(Encoding.UTF8.GetBytes(headers), disconnect: false, throwOnError: false);

        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (!streamClosed)
            {
                var read = stream.Read(buffer, 0, 64 * 1024);
                if (read <= 0)
                {
                    break;
                }

                SendInternal(buffer.AsMemory(0, read), disconnect: false, throwOnError: false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        SafeCloseSslStream();
    }

    private void SafeCloseSocket()
    {
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch
        {
            // ignored
        }

        try
        {
            socket.Close();
        }
        catch
        {
            // ignored
        }
    }

    private void SafeCloseSslStream()
    {
        try
        {
            sslStream?.Close();
        }
        catch
        {
            // ignored
        }

        SafeCloseSocket();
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

    #region Streaming Response Methods

    // Streaming Response methods
    /// <summary>
    /// Inizializza una risposta HTTP in modalità chunked streaming.
    /// Invia gli header HTTP con Transfer-Encoding: chunked.
    /// Deve essere chiamata prima di AddStreamChunk/EndStream.
    /// </summary>
    public async Task InitStream(string mimeType = "text/plain", int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"Transfer-Encoding", "chunked"},
            {"Content-Type", mimeType},
            {"Connection", "keep-alive"}
        };

        if (customHeaders != null)
        {
            foreach (var h in customHeaders)
                headers[h.Key] = h.Value;
        }

        string headerStr = GetHeaders(statusCode, 0, mimeType, headers);
        await WriteRaw(Encoding.UTF8.GetBytes(headerStr));
    }

    /// <summary>
    /// Invia un blocco (chunk) di dati al client secondo la codifica HTTP chunked.
    /// Può essere chiamata più volte dopo InitStream per inviare contenuti progressivi.
    /// </summary>
    public async Task AddStreamChunk(string data)
    {
        byte[] chunkBytes = Encoding.UTF8.GetBytes(data);
        byte[] sizeBytes = Encoding.ASCII.GetBytes($"{chunkBytes.Length:X}\r\n");
        await WriteRaw(sizeBytes);
        await WriteRaw(chunkBytes);
        await WriteRaw("\r\n"u8.ToArray());
    }

    /// <summary>
    /// Termina una risposta HTTP in streaming inviando il chunk finale.
    /// Obbligatorio per chiudere correttamente la connessione secondo lo standard.
    /// </summary>
    public async Task EndStream()
    {
        if (streamClosed)
            return;

        await WriteRaw(Encoding.UTF8.GetBytes("0\r\n\r\n"));
        streamClosed = true;
    }

    /// <summary>
    /// Scrive direttamente byte sulla connessione attiva (SSL o socket).
    /// Utilizzato internamente da InitStream/AddStreamChunk/EndStream.
    /// </summary>
    private async Task WriteRaw(ReadOnlyMemory<byte> data)
    {
        if (streamClosed)
            return;
        try
        {
            if (_tlsHandler != null)
            {
                if (MemoryMarshal.TryGetArray(data, out var segment) && segment.Array != null)
                {
                    _tlsHandler.Write(segment.Array, segment.Offset, segment.Count);
                }
                else
                {
                    var bytes = data.ToArray();
                    _tlsHandler.Write(bytes, 0, bytes.Length);
                }

                return;
            }

            if (sslStream != null)
            {
                await sslStream.WriteAsync(data);
                await sslStream.FlushAsync();
            }
            else
            {
                int sent = 0;

                while (sent < data.Length)
                {
                    sent += await socket.SendAsync(
                        data[sent..],
                        SocketFlags.None
                    );
                }
            }
        }
        catch (SocketException ex) when (
            ex.SocketErrorCode == SocketError.ConnectionReset ||
            ex.SocketErrorCode == SocketError.Shutdown ||
            ex.SocketErrorCode == SocketError.ConnectionAborted)
        {
            streamClosed = true;
        }
        catch (IOException)
        {
            streamClosed = true;
        }
        catch (ObjectDisposedException)
        {
            streamClosed = true;
        }
        catch (Exception e)
        {
            streamClosed = true;
            config.Debug.WARNING("Errore durante WriteRaw: " + e.Message);
        }
    }

    #endregion
}
