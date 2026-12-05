// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB.Components;
using HSB.Constants;
using HSB.Http;
using HSB.Auth;
using AuthenticationManager = HSB.Auth.AuthenticationManager;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

public partial class Request
{
    private static readonly HashSet<string> NonRepeatableHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host",
        "Content-Length",
        "Connection",
        "Upgrade",
        "Sec-WebSocket-Key",
        "Sec-WebSocket-Version"
    };

    //support-variables
    readonly string reqText = "";
    readonly List<string> requestContent;
    internal Socket? connectionSocket;
    internal byte[] rawData;
    internal byte[] rawBody;
    private readonly string? rawBodyFilePath;
    private readonly Configuration config;

    internal Configuration Configuration => config;

    internal StreamedRequestBody? StreamedBody { get; }
    private Stream? bufferedBodyStream;

    /// <summary>True on a route marked <see cref="Routing.StreamBodyAttribute"/> whose request has a body.</summary>
    public bool IsBodyStreamed => StreamedBody != null;

    /// <summary>
    /// The request body as a stream. On a <see cref="Routing.StreamBodyAttribute"/> route it reads from the client as
    /// the data arrives (read it asynchronously, once); elsewhere it is a read-only view of <see cref="RawBody"/>.
    /// </summary>
    public Stream BodyStream => StreamedBody ?? (bufferedBodyStream ??= new MemoryStream(rawBody, writable: false));

    /// <summary>The session store of the server that received the request.</summary>
    public SessionManager Sessions => config.Sessions;

    /// <summary>The identities of the server that received the request, for example to register a token at login.</summary>
    public AuthenticationManager Credentials => config.Credentials;


    //Request variables
    internal bool ValidRequest { get; private set; }
    private string body = "";
    readonly Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> parameters = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, object?> items = new(StringComparer.Ordinal);
    readonly List<string> rawHeaders = [];
    readonly Dictionary<string, Cookie> cookies = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Cookie> responseCookies = [];
    public bool IsTls { get; }

    //Auth structs
    private (string User, string Password)? basicAuth;
    private string oAuth20Token = "";
    private Session? session;
    private readonly object sessionLock = new();

    /// <summary>The id of <see cref="session"/> in the store; null while there is none, or when it is not stored.</summary>
    private string? sessionToken;

    /// <summary>The response to this request, which carries the session cookie; set by the server.</summary>
    internal Response? Reply { get; set; }
    private MultiPartFormData? multiPartFormData;
    private Form? form;
    private string queryString = string.Empty;
    private string rawTarget = string.Empty;

    internal bool IsValidRequest { get; private set; } = true;
    internal int InvalidStatusCode { get; private set; } = HttpCodes.BAD_REQUEST;
    internal string InvalidReason { get; private set; } = "Invalid Request";

    internal Request(byte[] data, Socket socket, Configuration config, bool isTls = false)
        : this(data, [], null, socket, config, isTls)
    {
    }

    internal Request(
        byte[] headerData,
        byte[] bodyData,
        string? bodyFilePath,
        Socket? socket,
        Configuration config,
        bool isTls = false,
        MultiPartFormData? providedMultiPartFormData = null,
        EndPoint? remoteEndPoint = null,
        StreamedRequestBody? streamedBody = null)
    {
        StreamedBody = streamedBody;
        connectionSocket = socket;
        rawData = headerData;
        rawBody = bodyData;
        rawBodyFilePath = bodyFilePath;
        this.config = config;
        multiPartFormData = providedMultiPartFormData;
        requestContent = [];
        IsTls = isTls;

        if (headerData.Length == 0)
        {
            return;
        }
        var rEP = remoteEndPoint ?? socket?.RemoteEndPoint;
        //extract ipv4 or ipv6 from the remote endpoint
        if (rEP != null)
        {
            var rIEP = (IPEndPoint)rEP;
            ClientIp = rIEP.Address.ToString();
            ClientPort = rIEP.Port;
            ClientIpVersion = rIEP.AddressFamily;
        }

        // HttpRequestReader has already validated the head as UTF-8; sniffing other encodings here would only
        // give a second, different interpretation of the same bytes.
        reqText = Encoding.UTF8.GetString(headerData);

        if (reqText.Replace("\0", "") == "")
        {
            //note:
            //it can happen in programs like postman that a request to localhost produces two requests
            //one for IPv6 and one for IPv4
            //I don't know why but the second request is invalid
            ValidRequest = false;
            config.Log.Info("Got an invalid request, ignoring...");
            requestContent.Add(" ");
            return;
        }
        // reqText = Encoding.UTF8.GetString(data);
        requestContent = [.. reqText.Split("\r\n", StringSplitOptions.None)];
        ParseRequest();


    }

    /// <summary>
    /// Return the method of the request
    /// </summary>
    public HttpMethod Method { get; private set; } = HttpMethod.Unknown;

    /// <summary>
    /// Return the protocol of the request
    /// </summary>
    public HttpProtocol Protocol  { get; private set; } = HttpProtocol.Unknown;

    /// <summary>The path of the request, without the query string.</summary>
    public string Path { get; private set; } = "";
    public string QueryString => queryString;
    public string RawTarget => rawTarget;

    /// <summary>
    /// Return the ip of the client (request source ip)
    /// </summary>
    public string ClientIp { get; } = "";

    /// <summary>
    /// Return the port of the client (request source port)
    /// </summary>
    public int ClientPort { get; } = -1;

    /// <summary>
    /// Return the ip version of the client (request source ip version (v4 or v6))
    /// </summary>
    public AddressFamily ClientIpVersion { get; }

    /// <summary>
    /// Return the raw body of the request
    /// </summary>
    public byte[] RawBody => StreamedBody == null ? rawBody : throw StreamedBodyNotBuffered();
    /// <summary>
    /// Return the body of the request parsed as string
    /// </summary>
    public string Body => StreamedBody == null ? body : throw StreamedBodyNotBuffered();

    private static InvalidOperationException StreamedBodyNotBuffered() =>
        new("This route streams its request body ([StreamBody]): read it from Request.BodyStream");
    /// <summary>
    /// Return the headers
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers => headers;
    /// <summary>
    /// Return the unparsed headers
    /// </summary>
    internal List<string> RawHeaders => rawHeaders;
    /// <summary>
    /// Return the parameters
    /// </summary>
    public IReadOnlyDictionary<string, string> Parameters => parameters;

    /// <summary>For the router, which adds the values of the <c>:name</c> segments.</summary>
    internal IDictionary<string, string> RouteValues => parameters;
    public IDictionary<string, object?> Items => items;
    /// <summary>
    /// Returns the session of the request, creating it on first use. A new session adds the <c>hsbst</c> cookie to
    /// the response, so call this before the response is sent. Requests that never ask for a session cost nothing:
    /// no store entry, no cookie.
    /// </summary>
    /// <returns></returns>
    public Session GetSession()
    {
        lock (sessionLock)
        {
            if (session == null)
            {
                ResolveSession();
            }

            return session!;
        }
    }

    /// <summary>
    /// Replaces the session of the request with one under a new id, which keeps the attributes and starts a new
    /// lifetime; the old id stops being valid at once. Call it when what the visitor may do changes, a login above all:
    /// an id someone else knew before is then worth nothing. A request without a session gets a new one.
    /// </summary>
    /// <returns>The new session: write to this one, not to a reference taken before.</returns>
    /// <exception cref="InvalidOperationException">The response has already been sent, so the new cookie cannot be.</exception>
    public Session RegenerateSession()
    {
        lock (sessionLock)
        {
            if (Reply is { HeadersWritten: true })
            {
                throw new InvalidOperationException("The session cannot be regenerated after the response has been sent: the client would not receive the new cookie");
            }

            var (token, current) = FindSession();
            var fresh = new Session(DateTimeOffset.UtcNow + config.SessionLifetime);
            current?.CopyAttributesTo(fresh);
            if (token != null)
            {
                config.Sessions.Remove(token);
            }

            StartSession(fresh);
            if (sessionToken == null)
            {
                ForgetSessionCookie(); // the store is full: the client must not keep the old id
            }

            return fresh;
        }
    }

    /// <summary>
    /// Ends the session of the request, as for a logout: it leaves the store, so its id is refused from now on, and the
    /// client is told to delete the cookie (call it before the response is sent). Without a session it does nothing.
    /// A later <see cref="GetSession"/> starts a new, empty one.
    /// </summary>
    public void DestroySession()
    {
        lock (sessionLock)
        {
            var (token, _) = FindSession();
            if (token != null)
            {
                config.Sessions.Remove(token);
            }

            session = null;
            sessionToken = null;
            ForgetSessionCookie();
        }
    }
    public IReadOnlyList<Cookie> ResponseCookies => responseCookies;

    /// <summary>The cookies the client sent (name to value; names are case-insensitive).</summary>
    public IReadOnlyDictionary<string, string> Cookies =>
        cookies.ToDictionary(c => c.Key, c => c.Value.Value, StringComparer.OrdinalIgnoreCase);
    /// <summary>User name and password of a Basic <c>Authorization</c> header, or null. Nothing is verified.</summary>
    public (string User, string Password)? GetBasicAuthInformation() => basicAuth;
    /// <summary>
    /// Test if a request contains a JSON document in the body
    /// </summary>
    /// <returns></returns>
    public bool IsJson() => headers.TryGetValue("Content-Type", out string? contentType) && contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);
    /// <summary>
    /// Returns if the request is an ajax request
    /// </summary>
    public bool IsAjaxRequest => headers.ContainsKey("X-Requested-With") && headers["X-Requested-With"] == "XMLHttpRequest";
    /// <summary>
    /// Returns true if the request is a websocket request
    /// </summary>
    /// <returns></returns>
    public bool IsWebSocket()
    {
        return
            headers.TryGetValue("Connection", out string? connection) && connection.Contains("upgrade", StringComparison.OrdinalIgnoreCase) &&
            headers.TryGetValue("Upgrade", out string? upgrade) && upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>
    /// Returns true if the request is a file upload
    /// </summary>
    /// <returns></returns>
    public bool IsFileUpload() => headers.TryGetValue("Content-Type", out string? contentType) && contentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase);
    /// <summary>
    /// Returns true if the request is a form upload
    /// </summary>
    /// <returns></returns>
    public bool IsFormUpload() => headers.TryGetValue("Content-Type", out string? contentType) && contentType.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase);
    /// <summary>
    /// Returns the form data if the request is a multipart form data upload, else null
    /// </summary>
    /// <returns></returns>
    public MultiPartFormData? GetMultiPartFormData() => multiPartFormData;
    /// <summary>
    /// Returns the form data if the request is a form upload, else null
    /// </summary>
    /// <returns></returns>
    public Form? GetFormData() => form;

    public void SetItem(string key, object? value)
    {
        items[key] = value;
    }

    public bool RemoveItem(string key)
    {
        return items.Remove(key);
    }

    public bool TryGetItem<T>(string key, out T? value)
    {
        if (items.TryGetValue(key, out var rawValue) && rawValue is T typedValue)
        {
            value = typedValue;
            return true;
        }

        value = default;
        return false;
    }

    internal void Dispose()
    {
        multiPartFormData?.Dispose();

        if (rawBodyFilePath == null)
        {
            return;
        }

        try
        {
            if (File.Exists(rawBodyFilePath))
            {
                File.Delete(rawBodyFilePath);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    //Debug functions

    public Socket GetSocket() => connectionSocket ?? throw new NotSupportedException("This request did not arrive on a socket (HTTP/2 and HTTP/3 requests are multiplexed); WebSockets use HTTP/1.1");

    internal string GetRawRequestText => reqText;
    internal void DumpRequest(string path = "./request.txt")
    {
        File.WriteAllBytes(path, rawData);
    }
    internal void DumpBody(string path = "./body.txt")
    {
        File.WriteAllText(path, Body);
    }
    internal string GetRawRequest => reqText;
    internal string RawMethod => requestContent.Count == 0
        ? string.Empty
        : requestContent[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;

    //utilities functions
    internal void FullPrint()
    {
        Terminal.Debug("PRINTING RAW REQUEST\n====================");
        Terminal.Info(reqText);
        Terminal.Debug("\n====================");
        Terminal.Info($"Has basic auth? {basicAuth != null}");
        Terminal.Info($"Has oAuth2.0? {oAuth20Token != ""}"); // never log the token itself

    }
    public override string ToString()
    {
        string str = Method.ToString() + " - " + Path + " - " + Protocol.ToString();
        return str;
    }

}

//todo -> move to a separate file, ideally in Constants
internal static class HttpUtils
{
    public static string MethodAsString(HttpMethod method) => method switch
    {
        HttpMethod.Get => "GET",
        HttpMethod.Post => "POST",
        HttpMethod.Put => "PUT",
        HttpMethod.Delete => "DELETE",
        HttpMethod.Head => "HEAD",
        HttpMethod.Patch => "PATCH",
        HttpMethod.Options => "OPTIONS",
        HttpMethod.Trace => "TRACE",
        HttpMethod.Connect => "CONNECT",
        HttpMethod.Query => "QUERY",
        _ => "GET", //failsafe?
    };

    public static string ProtocolAsString(HttpProtocol protocol) => protocol switch
    {
        HttpProtocol.Http10 => "HTTP/1.0",
        HttpProtocol.Http11 => "HTTP/1.1",
        HttpProtocol.Http2 => "HTTP/2.0",
        HttpProtocol.Http3 => "HTTP/3.0",
        _ => "HTTP/1.0",
    };
    public static HttpMethod GetMethod(string data) => data switch
    {
        "GET" => HttpMethod.Get,
        "POST" => HttpMethod.Post,
        "PUT" => HttpMethod.Put,
        "DELETE" => HttpMethod.Delete,
        "HEAD" => HttpMethod.Head,
        "PATCH" => HttpMethod.Patch,
        "OPTIONS" => HttpMethod.Options,
        "TRACE" => HttpMethod.Trace,
        "CONNECT" => HttpMethod.Connect,
        "QUERY" => HttpMethod.Query,
        _ => HttpMethod.Unknown
    };

    public static HttpProtocol GetProtocol(string data) => data switch
    {
        "HTTP/1.0" => HttpProtocol.Http10,
        "HTTP/1.1" => HttpProtocol.Http11,
        "HTTP/2.0" => HttpProtocol.Http2,
        "HTTP/3.0" => HttpProtocol.Http3,
        _ => HttpProtocol.Unknown
    };

    public static string StatusCodeAsString(int statusCode) => statusCode switch
    {
        HttpCodes.CONTINUE => "Continue",
        HttpCodes.SWITCHING_PROTOCOLS => "Switching Protocols",
        HttpCodes.PROCESSING => "Processing",
        HttpCodes.EARLY_HINTS => "Early Hints",
        HttpCodes.OK => "OK",
        HttpCodes.CREATED => "Created",
        HttpCodes.ACCEPTED => "Accepted",
        HttpCodes.NON_AUTHORITATIVE_INFORMATION => "Non-Authoritative Information",
        HttpCodes.NO_CONTENT => "No Content",
        HttpCodes.RESET_CONTENT => "Reset Content",
        HttpCodes.PARTIAL_CONTENT => "Partial Content",
        HttpCodes.MULTI_STATUS => "Multi-Status",
        HttpCodes.ALREADY_REPORTED => "Already Reported",
        HttpCodes.IM_USED => "IM Used",
        HttpCodes.MULTIPLE_CHOICES => "Multiple Choices",
        HttpCodes.MOVED_PERMANENTLY => "Moved Permanently",
        HttpCodes.FOUND => "Found",
        HttpCodes.SEE_OTHER => "See Other",
        HttpCodes.NOT_MODIFIED => "Not Modified",
        HttpCodes.USE_PROXY => "Use Proxy",
        HttpCodes.TEMPORARY_REDIRECT => "Temporary Redirect",
        HttpCodes.PERMANENT_REDIRECT => "Permanent Redirect",
        HttpCodes.BAD_REQUEST => "Bad Request",
        HttpCodes.UNAUTHORIZED => "Unauthorized",
        HttpCodes.PAYMENT_REQUIRED => "Payment Required",
        HttpCodes.FORBIDDEN => "Forbidden",
        HttpCodes.NOT_FOUND => "Not Found",
        HttpCodes.METHOD_NOT_ALLOWED => "Method Not Allowed",
        HttpCodes.NOT_ACCEPTABLE => "Not Acceptable",
        HttpCodes.PROXY_AUTHENTICATION_REQUIRED => "Proxy Authentication Required",
        HttpCodes.REQUEST_TIMEOUT => "Request Timeout",
        HttpCodes.CONFLICT => "Conflict",
        HttpCodes.GONE => "Gone",
        HttpCodes.LENGTH_REQUIRED => "Length Required",
        HttpCodes.PRECONDITION_FAILED => "Precondition Failed",
        HttpCodes.PAYLOAD_TOO_LARGE => "Payload Too Large",
        HttpCodes.URI_TOO_LONG => "URI Too Long",
        HttpCodes.UNSUPPORTED_MEDIA_TYPE => "Unsupported Media Type",
        HttpCodes.RANGE_NOT_SATISFIABLE => "Range Not Satisfiable",
        HttpCodes.EXPECTATION_FAILED => "Expectation Failed",
        HttpCodes.I_M_A_TEAPOT => "I'm a teapot",
        HttpCodes.MISDIRECTED_REQUEST => "Misdirected Request",
        HttpCodes.UNPROCESSABLE_ENTITY => "Unprocessable Content",
        HttpCodes.LOCKED => "Locked",
        HttpCodes.TOO_EARLY => "Too Early",
        HttpCodes.UPGRADE_REQUIRED => "Upgrade Required",
        HttpCodes.PRECONDITION_REQUIRED => "Precondition Required",
        HttpCodes.TOO_MANY_REQUESTS => "Too Many Requests",
        HttpCodes.REQUEST_HEADER_FIELDS_TOO_LARGE => "Request Header Fields Too Large",
        HttpCodes.UNAVAILABLE_FOR_LEGAL_REASONS => "Unavailable For Legal Reasons",
        HttpCodes.INTERNAL_SERVER_ERROR => "Internal Server Error",
        HttpCodes.NOT_IMPLEMENTED => "Not Implemented",
        HttpCodes.BAD_GATEWAY => "Bad Gateway",
        HttpCodes.SERVICE_UNAVAILABLE => "Service Unavailable",
        HttpCodes.GATEWAY_TIMEOUT => "Gateway Timeout",
        HttpCodes.HTTP_VERSION_NOT_SUPPORTED => "HTTP Version Not Supported",
        HttpCodes.VARIANT_ALSO_NEGOTIATES => "Variant Also Negotiates",
        HttpCodes.INSUFFICIENT_STORAGE => "Insufficient Storage",
        HttpCodes.LOOP_DETECTED => "Loop Detected",
        HttpCodes.NOT_EXTENDED => "Not Extended",
        HttpCodes.NETWORK_AUTHENTICATION_REQUIRED => "Network Authentication Required",
        _ => "Status"
    };

}
