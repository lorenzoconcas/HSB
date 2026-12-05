// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.OpenApi;
using HSB.Auth;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

/// <summary>
/// This class contains all the settings of the server
/// </summary>
public class Configuration
{
    //private props
    private static readonly JsonSerializerOptions JserializerOptions =
        new() {WriteIndented = true, IncludeFields = true};
    
    internal event Action<ExpressMap>? ExpressRouteAdded;
    internal event Action<WebSocketEndpoint>? WebSocketRouteAdded;
    internal event Action? MiddlewareAdded;
    /// <summary>
    /// The server listening address, ex : "127.0.0.1" or "192.168.1.2" or "" (for any address)
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// The server listening port
    /// </summary>
    public ushort Port { get; set; }

    /// <summary>
    /// When this field is set, it will be used for Unsecure SSL requests upgrade 
    /// </summary>
    public string PublicUrl { get; set; } = "";

    /// <summary>
    /// Set server listening mode to any, only ipv4 or only ipv6. This is valid only if the address is set to ""
    /// </summary>
    public IpMode ListeningMode { get; set; }

    /// <summary>
    /// Indicates the location where all static files will be searched and served from
    /// </summary>
    public string StaticFolderPath { get; set; }

    /// <summary>Optional <c>Cache-Control</c> value for files served by <see cref="Response.SendFile(string,string?,int,Dictionary{string,string}?)"/>, for example <c>public, max-age=3600</c>.</summary>
    public string? StaticCacheControl { get; set; }

    /// <summary>
    /// Holds all debug information and routines
    /// </summary>
    public Logger Log { get; set; }

    /// <summary>
    /// Bytes in a kilobyte, for the limits
    /// </summary>
    public const int KILOBYTE = 1024;

    /// <summary>
    /// Bytes in a megabyte, for the limits
    /// </summary>
    public const int MEGABYTE = KILOBYTE * KILOBYTE; //1024 * KILOBYTE;

    /// <summary>
    /// Development file server, like <c>python -m http.server</c>: files come from <see cref="StaticFolderPath"/> (or the
    /// current directory), and a folder without <c>index.html</c> or <c>index.htm</c> answers with the list of its files.
    /// Registered routes come first. Also switched on by the <c>--listFiles</c> command line argument. Never enable it in
    /// production.
    /// </summary>
    public bool ListFiles { get; set; }

    /// <summary>
    /// Hide the HSB logo on startup
    /// </summary>
    public bool HideBranding { get; set; }

    /// <summary>
    /// Useful to share objects between servlets without using the singleton technique
    /// </summary>
    private readonly Dictionary<string, object> SharedObjects = [];

    /// <summary>
    /// headers added to ANY response
    /// </summary>
    private readonly Dictionary<string, string> customGlobalHeaders = [];

    /// <summary>
    /// Cookies added to ANY response
    /// </summary>
    private readonly Dictionary<string, Cookie> customGlobalCookies = [];

    /// <summary>How long a new session lives (default: one day).</summary>
    public TimeSpan SessionLifetime { get; set; }

    /// <summary>
    /// Expressjs-like routing (es in Express.js you map pages and path like : app.get(path, (req, res){})
    /// </summary>
    private readonly List<ExpressMap> expressMapping = [];
    private readonly List<RequestMiddleware> middleware = [];
    private readonly WebSocketRouter webSocketRouter = new();

    /// <summary>
    /// When set, the server will use this name instead of the default one (default is: HSB-#/assembly_version (os_version))
    /// This value will also override the server name inside the error pages
    /// </summary>
    public string? CustomServerName { get; set; }

    /// <summary>
    /// If this is set, the server will block the IP of the client if they try to access unsafe paths
    /// </summary>
    public bool IpAutoblock { get; set; }

    /// <summary>Set by <see cref="Server.StopAsync"/>: responses still being written announce <c>Connection: close</c>.</summary>
    internal volatile bool ShuttingDown;

    /// <summary>
    /// IP filter. <c>AllowList</c> accepts only the addresses in <see cref="PermanentIpList"/> and in <c>allowed_ips.txt</c>
    /// (nobody else, also when the file is missing); <c>BanList</c> refuses the addresses in <see cref="PermanentIpList"/> and
    /// in <c>banned_ips.txt</c>; <c>NONE</c> (default) accepts everyone. Remember that behind a proxy every client has the proxy's address.
    /// </summary>
    public BlockMode BlockMode { get; set; } = BlockMode.None;

    /// <summary>
    /// This list contains all the IP addresses that will be allowed/denied to access the server, it's behavior depends on the blockMode
    /// If BlockMode is set to BlockMode.AllowList, only the IP addresses in this list will be allowed to access the server
    /// If BlockMode is set to BlockMode.BanList, the IP addresses in this list will be banned from accessing the server
    /// </summary>
    /// <remarks>Note that IPv6 and IPv4 are considered different ips!</remarks>
    public List<string> PermanentIpList { get; } = [];

    /// <summary>
    /// If set to true, the server will try to search for the requested resource in the assembly resources
    /// if fails to find it, the usual chain of execution will be followed
    /// </summary>
    public bool ServeEmbeddedResource { get; set; }

    /// <summary>
    /// If ServeEmbeddedResource is set to true, this will be prepended to the requested resource
    /// ex: if the requested resource is /index.html and the prefix is set to "www"
    /// the server will search for the resource in the assembly resources at www/index.html
    /// </summary>
    public string EmbeddedResourcePrefix { get; set; } = "";

    /// <summary>
    /// Contains the SSL configuration properties
    /// </summary>
    public SslConfiguration Ssl { get; set; }

    public Cors? Cors { get; set; }
    
    /// <summary>
    /// OpenAPI settings. Nothing is generated or served until <c>OpenApi.Mode</c> is changed from <c>Disabled</c>:
    /// the document is then served at <c>/openapi.json</c> and the Swagger page at <c>OpenApi.Path</c>.
    /// </summary>
    public OpenApiSettings OpenApi { get; set; } = new();
    public WebSocketOptions WebSockets { get; } = new();
    public HttpOptions Http { get; } = new();
    public UploadOptions Upload { get; } = new();
    public SecurityOptions Security { get; } = new();

    /// <summary>
    /// Whether the server serves every class marked <c>[Controller]</c> found in the loaded assemblies (default). Turn it off
    /// to serve only the ones given to <see cref="AddController{T}"/>.
    /// </summary>
    public bool DiscoverControllers { get; set; } = true;

    private readonly List<Type> addedControllers = [];
    internal IReadOnlyList<Type> AddedControllers => addedControllers;

    /// <summary>Serves a controller whether or not discovery would find it. Call it before creating the server.</summary>
    public void AddController<T>() where T : class => AddController(typeof(T));

    /// <inheritdoc cref="AddController{T}"/>
    public void AddController(Type controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (controller.GetCustomAttributes(typeof(Routing.ControllerAttribute), false).Length == 0)
        {
            throw new ArgumentException($"{controller.FullName} is not marked [Controller]", nameof(controller));
        }

        addedControllers.Add(controller);
    }

    /// <summary>
    /// The sessions of the server. Each configuration has its own store; assign the same one to two configurations to share it.
    /// </summary>
    [JsonIgnore]
    public SessionManager Sessions { get; set; } = new();

    /// <summary>How <c>[RequireAuth]</c> checks requests.</summary>
    public AuthenticationSettings Authentication { get; set; } = new();

    /// <summary>
    /// Who <c>[RequireAuth]</c> accepts: tokens, API keys, users, custom validators. Each configuration has its own; assign the
    /// same one to two configurations to share it. Never written to JSON.
    /// </summary>
    [JsonIgnore]
    public AuthenticationManager Credentials { get; set; } = new();

    /// <summary>Response compression (gzip/Brotli); off by default.</summary>
    public CompressionOptions Compression { get; } = new();
    
    
    //Server related vars only used for modules
    private List<Map> routes = [];

    internal List<Map> GetDetectedRoutes() => routes;

    internal void SetRoutes(List<Map> r) => routes = r;

    /// <summary>
    /// Creates a default fail-safe configuration (still, the port could be in use)
    /// </summary>
    public Configuration()
    {
        Address = "";
        Port = 8080;

        StaticFolderPath = ""; //no static file support if not set
        Log = new Logger();
        ListeningMode = IpMode.Any; //listen to both ipv6 and ipv4
        //default one day
        SessionLifetime = TimeSpan.FromDays(1);
        Ssl = new SslConfiguration();
        Cors = null;
        WebSockets = new WebSocketOptions();
        Http = new HttpOptions();
        Upload = new UploadOptions();
        Security = new SecurityOptions();
        Compression = new CompressionOptions();
    }

    /// <summary>
    /// Instantiate configuration from a JSON file (content passed as string)
    /// </summary>
    /// <param name="content">The content of the JSON file</param>
    public Configuration(string content) : this()
    {
        // The default constructor above provides the defaults: a JSON file only has to list what it changes.
        // Keys are matched ignoring case; unknown keys (SaveToJson also writes read-only state) are ignored.
        using var doc = JsonDocument.Parse(content);
        var root = doc.RootElement;
        var lastProp = "";

        bool Has(string name, out JsonElement value)
        {
            lastProp = name;
            return JsonUtils.Find(root, name, out value) && value.ValueKind != JsonValueKind.Null;
        }

        try
        {
            if (Has("Address", out var v)) Address = v.GetString() ?? "";
            if (Has("Port", out v)) Port = v.GetUInt16();
            if (Has("PublicUrl", out v)) PublicUrl = v.GetString() ?? "";
            if (Has("StaticFolderPath", out v)) StaticFolderPath = v.GetString() ?? "";
            if (Has("StaticCacheControl", out v)) StaticCacheControl = v.GetString();
            // "Debug", "SslSettings", "GlobalCors" and "WebSocketOptions" are the names used before 0.5
            if (Has("Log", out v) || Has("Debug", out v)) Log = Logger.FromJson(v);
            if (Has("Ssl", out v) || Has("SslSettings", out v)) Ssl = SslConfiguration.FromJSON(v);
            if (Has("BlockMode", out v)) BlockMode = (BlockMode) v.GetInt32();
            if (Has("HideBranding", out v)) HideBranding = v.GetBoolean();
            if (Has("ListFiles", out v)) ListFiles = v.GetBoolean();
            if (Has("DiscoverControllers", out v)) DiscoverControllers = v.GetBoolean();
            if (Has("IpAutoblock", out v)) IpAutoblock = v.GetBoolean();
            if (Has("ListeningMode", out v)) ListeningMode = (IpMode) v.GetInt32();
            if (Has("CustomServerName", out v)) CustomServerName = v.GetString() ?? "";
            if (Has("ServeEmbeddedResource", out v)) ServeEmbeddedResource = v.GetBoolean();
            if (Has("EmbeddedResourcePrefix", out v)) EmbeddedResourcePrefix = v.GetString() ?? "";
            // "DefaultSessionExpirationTime" (before 0.5) is a number of ticks
            if (Has("DefaultSessionExpirationTime", out v)) SessionLifetime = TimeSpan.FromTicks(v.GetInt64());
            if (Has("SessionLifetime", out v))
                SessionLifetime = TimeSpan.Parse(v.GetString()!, System.Globalization.CultureInfo.InvariantCulture);

            // CORS: either a "Cors" object, or the allowedOrigins/allowedMethods/... keys directly in the root
            if ((Has("Cors", out v) || Has("GlobalCors", out v)) && v.ValueKind == JsonValueKind.Object)
            {
                Cors = Cors.FromJson(v);
            }
            else if (new[] {"AllowedOrigins", "AllowedMethods", "AllowedHeaders", "ExposedHeaders"}.Any(k => JsonUtils.Find(root, k, out _)))
            {
                Cors = Cors.FromJson(root);
            }

            if (Has("EnabledModules", out v))
                Log.Warning("\"EnabledModules\" is ignored: modules were removed in 0.5, use middleware (config.Use)");
            if (Has("PermanentIpList", out v))
                PermanentIpList = v.EnumerateArray().Select(item => item.GetString()).OfType<string>().ToList();

            if (Has("WebSockets", out v) || Has("WebSocketOptions", out v)) WebSockets = WebSocketOptions.FromJson(v);

            // "RequestMaxSize" is the old name of the body limit: still read, so that old files keep their meaning
            var legacyRequestMaxSize = Has("RequestMaxSize", out v) ? v.GetInt32() : 0;
            Http = Has("Http", out v) ? HttpOptions.FromJson(v, legacyRequestMaxSize) : Http;
            if (!Has("Http", out _)) Http.ApplyLegacyRequestMaxSize(legacyRequestMaxSize);
            if (Has("Upload", out v)) Upload = UploadOptions.FromJson(v);
            if (Has("Security", out v)) Security = SecurityOptions.FromJson(v);
            if (Has("Compression", out v)) Compression = CompressionOptions.FromJson(v);
            if (Has("Authentication", out v)) Authentication = AuthenticationSettings.FromJson(v);
            if (Has("OpenApi", out v) || Has("OpenApiSettings", out v)) OpenApi = OpenApiSettings.FromJson(v);
        }
        catch (Exception e)
        {
            // A library must not end the process: the caller decides what a bad configuration file means.
            throw new InvalidDataException($"Cannot parse the configuration (last property read: {lastProp}): {e.Message}", e);
        }
    }

    /// <summary>
    /// Instantiate configuration from a JSON file passed as parameter
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    public static Configuration LoadFromJson(string path)
    {
        string content = File.ReadAllText(path);
        return new Configuration(content);
    }

    /// <summary>
    /// Save the current configuration to a JSON file
    /// </summary>
    /// <param name="path"></param>
    public void SaveToJson(string path)
    {
        string json = JsonSerializer.Serialize(this, JserializerOptions);
        File.WriteAllText(path, json);
    }

    private void AddExpressMapping(string path, HttpMethod method, Delegate func)
    {
        var map = new ExpressMap(path, method, func);
        expressMapping.Add(map);
        
        ExpressRouteAdded?.Invoke(map);
    }

    internal List<ExpressMap> ExpressRoutes => expressMapping;
    internal IReadOnlyList<RequestMiddleware> Middleware => middleware;
    internal WebSocketRouter WebSocketRouter => webSocketRouter;

    public void Use(RequestMiddleware requestMiddleware)
    {
        middleware.Add(requestMiddleware);
        MiddlewareAdded?.Invoke();
    }

    /// <summary>
    /// Adds a middleware written as an <c>async</c> lambda: <c>config.Use(async (ctx, next) => { ...; await next(); })</c>.
    /// Without the priority an async lambda matches both overloads and the call does not compile.
    /// </summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public void Use(Func<RequestContext, MiddlewareNext, Task> requestMiddleware)
    {
        Use(new RequestMiddleware(async (ctx, next) => await requestMiddleware(ctx, next)));
    }

    /// <summary>
    /// Map a function to a path that will reply with a GET response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Get(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Get, func);

    /// <summary>
    /// Map a function to a path that will reply with a POST response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Post(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Post, func);

    /// <summary>
    /// Map a function to a path that will reply with a HEAD response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Head(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Head, func);

    /// <summary>
    /// Map a function to a path that will reply with a HEAD response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Put(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Put, func);

    /// <summary>
    /// Map a function to a path that will reply with a DELETE response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Delete(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Delete, func);

    /// <summary>
    /// Map a function to a path that will reply with a PATCH response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Patch(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Patch, func);

    /// <summary>
    /// Map a function to a path that will reply with a TRACE response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Trace(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Trace, func);

    /// <summary>
    /// Map a function to a path that will reply with a OPTIONS response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Options(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Options, func);

    /// <summary>
    /// Map a function to a path that will reply with a CONNECT response 
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Connect(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Connect, func);

    /// <summary>
    /// Map a function to a path that will process a safe, idempotent QUERY request.
    /// QUERY requests carry their query representation in the request body.
    /// </summary>
    /// <param name="path">Mapping</param>
    /// <param name="func">Function that will handle the request</param>
    public void Query(string path, Delegate func) => AddExpressMapping(path, HttpMethod.Query, func);

    /// <summary>
    /// Maps a WebSocket endpoint: <paramref name="handler"/> runs for every new connection and registers its callbacks.
    /// A <c>[RequireAuth]</c> written on the handler is checked during the handshake.
    /// </summary>
    /// <returns>The endpoint, which can send to all its connections from anywhere.</returns>
    public WebSocketEndpoint WebSocket(string path, Action<WebSocketConnection> handler) =>
        AddWebSocket(webSocketRouter.Map(path, handler, handler.Method));

    /// <inheritdoc cref="WebSocket(string, Action{WebSocketConnection})"/>
    public WebSocketEndpoint WebSocket(string path, Func<WebSocketConnection, Task> handler) =>
        AddWebSocket(webSocketRouter.Map(path, handler, handler.Method));

    /// <summary>A WebSocket endpoint whose handler is not the delegate itself: a <c>[Ws]</c> method.</summary>
    internal void AddControllerWebSocket(string path, Func<WebSocketConnection, Task> invoke, System.Reflection.MethodInfo method) =>
        AddWebSocket(webSocketRouter.Map(path, invoke, method));

    private WebSocketEndpoint AddWebSocket(WebSocketEndpoint endpoint)
    {
        WebSocketRouteAdded?.Invoke(endpoint);
        return endpoint;
    }

    /// <summary>
    /// The WebSocket endpoint at a path, mapped with <see cref="WebSocket(string, Action{WebSocketConnection})"/> or with
    /// <c>[Ws]</c> (the controller prefix plus the path), or null. Use it to send to its connections from outside them,
    /// for example from an HTTP route. The endpoints of controllers exist once the <see cref="Server"/> has been created.
    /// </summary>
    public WebSocketEndpoint? GetWebSocketEndpoint(string path) => webSocketRouter.Match(path);

    /// <summary>
    /// Add an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the object</param>
    /// <param name="o">Object to share</param>
    internal void AddSharedObject(string name, object o) => SharedObjects.Add(name, o);

    /// <summary>
    /// Get an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the shared object</param>
    internal object GetSharedObject(string name) => SharedObjects[name];

    /// <summary>
    /// Remove an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the shared object</param>
    internal void RemoveSharedObject(string name) => SharedObjects.Remove(name);

    /// <summary>
    /// Add an HTTP Response header that will be added to ALL the responses
    /// </summary>
    /// <param name="name">Name of the header</param>
    /// <param name="value">Value of the header</param>
    public void AddCustomGlobalHeader(string name, string value) => customGlobalHeaders.Add(name, value);

    /// <summary>
    /// Remove a global HTTP Response header previously added
    /// </summary>
    /// <param name="name">Name of the header</param>
    public void RemoveCustomGlobalHeader(string name) => customGlobalHeaders.Remove(name);

    /// <summary>
    /// Gets the value of a global HTTP Response header previously added
    /// </summary>
    /// <param name="name">Name of the header</param>
    public string GetCustomGlobalHeader(string name) => customGlobalHeaders[name];

    /// <summary>
    /// Gets all global HTTP Response headers 
    /// </summary>
    public Dictionary<string, string> CustomGlobalHeaders => customGlobalHeaders;


    /// <summary>
    /// Add (Or replaces) a cookie that will be added to ALL the responses
    /// </summary>
    /// <param name="cookie">The cookie to add or replace</param>
    public void AddCustomGlobalCookie(Cookie cookie)
    {
        customGlobalCookies.Remove(cookie.Name);
        customGlobalCookies.Add(cookie.Name, cookie);
    }

    /// <summary>
    /// Remove a global cookie previously added
    /// </summary>
    /// <param name="name">Name of the cookie</param>
    public void RemoveCustomGlobalCookie(string name) => customGlobalCookies.Remove(name);

    /// <summary>
    /// Gets the value of a global cookie previously added
    /// </summary>
    /// <param name="name">Name of the cookie</param>
    /// 
    public Cookie GetCustomGlobalCookie(string name) => customGlobalCookies[name];

    /// <summary>
    /// Gets all global cookies
    /// </summary>
    public Dictionary<string, Cookie> CustomGlobalCookies => customGlobalCookies;

    /// <summary>
    /// String representing the configuration
    /// </summary>
    /// <returns></returns>
    public override string ToString()
    {
        var str = $"Current configuration:\nListening address and port: {Address}:{Port}";
        if (StaticFolderPath == "")
            str += "\nStatic folder is not set";
        else
            str += $"\nStatic folder path: {StaticFolderPath}";

        /*if (expressMapping.Count != 0)
        {
            str += "\nExpressJS-Like routing map:";
            expressMapping.ForEach(m => str += $"\nPath : {m.Path} ");
        }*/

        /*var staticRoutes = Server.CollectStaticRoutes();

        if (staticRoutes.Count != 0)
        {
            str += "\nStatic routes:";
            staticRoutes.ToList().ForEach(m => str += $"\nPath : {m.Path} -> {m.Value.Name}");
        }*/

        return str;
    }

    private static bool TryGetProperty(JsonElement json, string camelName, out JsonElement value)
    {
        var pascalName = char.ToUpperInvariant(camelName[0]) + camelName[1..];
        return json.TryGetProperty(camelName, out value) || json.TryGetProperty(pascalName, out value);
    }
}
