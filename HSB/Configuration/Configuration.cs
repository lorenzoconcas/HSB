using System.Text.Json;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.OpenApi;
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
    
    public event Action<ExpressMap>? ExpressRouteAdded;
    public event Action<WebSocketEndpoint>? WebSocketRouteAdded;
    internal event Action? MiddlewareAdded;
    /// <summary>
    /// The server listening address, ex : "127.0.0.1" or "192.168.1.2" or "" (for any address)
    /// </summary>
    public string Address; //Todo -> support for multiple addresses?

    /// <summary>
    /// The server listening port
    /// </summary>
    public ushort Port;

    /// <summary>
    /// The max number of concurrent connections, by default is 100
    /// </summary>
    public readonly ushort MaxConnections = 100;

    /// <summary>
    /// When this field is set, it will be used for Unsecure SSL requests upgrade 
    /// </summary>
    public readonly string PublicUrl = "";

    /// <summary>
    /// Set server listening mode to any, only ipv4 or only ipv6. This is valid only if the address is set to ""
    /// </summary>
    public IpMode ListeningMode { get; set; }

    /// <summary>
    /// Indicates the location where all static files will be searched and served from
    /// </summary>
    public string StaticFolderPath;

    /// <summary>Optional <c>Cache-Control</c> value for files served by <see cref="Response.SendFile(string,string?,int,Dictionary{string,string}?)"/>, for example <c>public, max-age=3600</c>.</summary>
    public string? StaticCacheControl;

    /// <summary>
    /// Holds all debug information and routines
    /// </summary>
    public Debugger Debug;

    /// <summary>
    /// Specifies the size in bytes of the buffer that will contain the HTTP request
    /// </summary>
    public int RequestMaxSize;

    /// <summary>
    /// Defines the size of a kilobyte in bytes, useful to set the requestMaxSize
    /// </summary>
    public const int KILOBYTE = 1024;

    /// <summary>
    /// Defines the size of a megabyte in bytes, useful to set the requestMaxSize
    /// </summary>
    public const int MEGABYTE = KILOBYTE * KILOBYTE; //1024 * KILOBYTE;

    /// <summary>
    /// Hide the HSB logo on startup
    /// </summary>
    public bool HideBranding;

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

    /// <summary>
    /// Sets the expiration time of the session
    /// </summary>
    public readonly ulong DefaultSessionExpirationTime;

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
    public readonly string? CustomServerName;

    /// <summary>
    /// If this is set, the server will block the IP of the client if they try to access unsafe paths
    /// </summary>
    public readonly bool IpAutoblock;

    /// <summary>Set by <see cref="Server.StopAsync"/>: responses still being written announce <c>Connection: close</c>.</summary>
    internal volatile bool ShuttingDown;

    /// <summary>
    /// Setting this to BlockMode.WhiteList will make the server accept only requests from ip presents in ip_whitelist.txt
    /// if set to BlockMode.BlackList will ban requests from ip presents in ip_blacklist.txt
    /// </summary>
    public readonly BLOCK_MODE BlockMode = BLOCK_MODE.NONE;

    /// <summary>
    /// This list contains all the IP addresses that will be allowed/denied to access the server, it's behavior depends on the blockMode
    /// If BlockMode is set to BlockMode.OKLIST, only the IP addresses in this list will be allowed to access the server
    /// If BlockMode is set to BlockMode.BANLIST, the IP addresses in this list will be banned from accessing the server
    /// </summary>
    /// <remarks>Note that IPv6 and IPv4 are considered different ips!</remarks>
    public readonly List<string> PermanentIpList = [];

    /// <summary>
    /// If set to true, the server will try to search for the requested resource in the assembly resources
    /// if fails to find it, the usual chain of execution will be followed
    /// </summary>
    public readonly bool ServeEmbeddedResource;

    /// <summary>
    /// If ServeEmbeddedResource is set to true, this will be prepended to the requested resource
    /// ex: if the requested resource is /index.html and the prefix is set to "www"
    /// the server will search for the resource in the assembly resources at www/index.html
    /// </summary>
    public readonly string EmbeddedResourcePrefix = "";

    /// <summary>
    /// If this is not empty the server will map any embedded resource with the prefix in this list as paths
    /// for example the folder ./dist/ is included as embedded resources and this folder contains the following files:
    /// ./dist/index.html
    /// ./dist/file.js
    /// ./dist/style.css
    ///
    ///  those files will have this resource identifier:
    /// YourApplicationNameSpace.dist.FILE_NAME
    /// setting this prefix will make convert automatically those files in paths, ex
    /// ./dist/file.js -> /file.js and so on
    ///
    /// WIP!
    /// </summary>
    public string[] EmbeddedPaths = [];

    /// <summary>
    /// Contains the arguments passed from the command line
    /// </summary>
    private readonly List<string> rawArguments = [.. Environment.GetCommandLineArgs()];

    /// <summary>
    /// Contains the SSL configuration properties
    /// </summary>
    public SslConfiguration SslSettings;

    public Cors? GlobalCors;
    
    /// <summary>
    /// Contains all the settings related to OpenApi,
    /// if OpenApiSettings.IsEnabled is set to true, the server will automatically generate an OpenApi specification
    /// and serve it at the path specified in OpenApiSettings.FilePath,
    /// also a documentation page will be served at OpenApiSettings.Path
    /// </summary>
    public OpenApiSettings OpenApiSettings = new();
    public readonly WebSocketOptions WebSocketOptions = new();
    public readonly HttpOptions Http = new();
    public readonly UploadOptions Upload = new();
    public readonly SecurityOptions Security = new();

    /// <summary>Response compression (gzip/Brotli); off by default.</summary>
    public readonly CompressionOptions Compression = new();
    
    public readonly List<string> EnabledModules = ClassUtils.ListClassWithPrefix("HSB.Modules");
    
    //Server related vars only used for modules
    private List<Map> routes = [];

    public List<Map> GetDetectedRoutes() => routes;

    public void SetRoutes(List<Map> r) => routes = r;

    /// <summary>
    /// Creates a default fail-safe configuration (still, the port could be in use)
    /// </summary>
    public Configuration()
    {
        Address = "";
        Port = 8080;

        StaticFolderPath = ""; //no static file support if not set
        Debug = new Debugger();
        RequestMaxSize = KILOBYTE; //max 1KB Requests default
        ListeningMode = IpMode.Any; //listen to both ipv6 and ipv4
        //default one day
        DefaultSessionExpirationTime = (ulong) TimeSpan.FromDays(1).Ticks;
        SslSettings = new SslConfiguration();
        GlobalCors = null;
        WebSocketOptions = new WebSocketOptions();
        Http = new HttpOptions();
        Upload = new UploadOptions();
        Security = new SecurityOptions();
        Compression = new CompressionOptions();
    }

    /// <summary>
    /// Instantiate configuration from a JSON file (content passed as string)
    /// </summary>
    /// <param name="content">The content of the JSON file</param>
    public Configuration(string content)
    {
        using var doc = JsonDocument.Parse(content);
        var root = doc.RootElement;
        var lastProp = "";
        try
        {
            lastProp = "Address";
            Address = root.GetProperty("Address").GetString() ?? "";
            lastProp = "Port";
            Port = root.GetProperty("Port").GetUInt16();
            lastProp = "MaxConnections";
            MaxConnections = root.GetProperty("MaxConnections").GetUInt16();
            lastProp = "PublicURL";
            PublicUrl = root.GetProperty("PublicURL").GetString() ?? "";
            lastProp = "StaticFolderPath";
            StaticFolderPath = root.GetProperty("StaticFolderPath").GetString() ?? "";
            lastProp = "Debug";
            Debug = Debugger.FromJson(root.GetProperty("Debug"));
            lastProp = "SslSettings";
            SslSettings = SslConfiguration.FromJSON(root.GetProperty("SslSettings"));
            lastProp = "RequestMaxSize";
            RequestMaxSize = root.GetProperty("RequestMaxSize").GetInt32();
            lastProp = "BlockMode";
            BlockMode = (BLOCK_MODE) root.GetProperty("BlockMode").GetInt32();
            lastProp = "HideBranding";
            HideBranding = root.GetProperty("HideBranding").GetBoolean();
            lastProp = "IPAutoblock";
            IpAutoblock = root.GetProperty("IPAutoblock").GetBoolean();
            lastProp = "ListeningMode";
            ListeningMode = (IpMode) root.GetProperty(nameof(ListeningMode)).GetInt32();
            lastProp = "CustomServerName";
            CustomServerName = root.GetProperty("CustomServerName").GetString() ?? "";
            lastProp = "ServeEmbeddedResource";
            ServeEmbeddedResource = root.GetProperty("ServeEmbeddedResource").GetBoolean();
            lastProp = "EmbeddedResourcePrefix";
            EmbeddedResourcePrefix = root.GetProperty("EmbeddedResourcePrefix").GetString() ?? "";
            lastProp = "DefaultSessionExpirationTime";
            DefaultSessionExpirationTime = root.GetProperty("DefaultSessionExpirationTime").GetUInt64();
            lastProp = "GlobalCORS";
            GlobalCors = Cors.FromJson(root);
            lastProp = "ModulesList";
            EnabledModules = root.GetProperty("EnabledModules").EnumerateArray().Select(item => item.GetString())
                .OfType<string>().ToList();
            lastProp = "PermanentIPList";

            PermanentIpList = root.GetProperty("PermanentIPList").EnumerateArray().Select(item => item.GetString())
                .OfType<string>().ToList();

            if (root.TryGetProperty(nameof(WebSocketOptions), out var webSocketOptions))
            {
                lastProp = nameof(WebSocketOptions);
                WebSocketOptions = WebSocketOptions.FromJson(webSocketOptions);
            }
            else
            {
                WebSocketOptions = new WebSocketOptions();
            }

            if (TryGetProperty(root, "http", out var httpOptions))
            {
                lastProp = nameof(Http);
                Http = HttpOptions.FromJson(httpOptions, RequestMaxSize);
            }
            else
            {
                Http = new HttpOptions();
                Http.ApplyLegacyRequestMaxSize(RequestMaxSize);
            }

            if (TryGetProperty(root, "upload", out var uploadOptions))
            {
                lastProp = nameof(Upload);
                Upload = UploadOptions.FromJson(uploadOptions);
            }
            else
            {
                Upload = new UploadOptions();
            }

            if (TryGetProperty(root, "security", out var securityOptions))
            {
                lastProp = nameof(Security);
                Security = SecurityOptions.FromJson(securityOptions);
            }
            else
            {
                Security = new SecurityOptions();
            }

            Compression = TryGetProperty(root, "compression", out var compressionOptions)
                ? CompressionOptions.FromJson(compressionOptions)
                : new CompressionOptions();
            
        }
        catch (Exception e)
        {
            Terminal.Error("Cannot parse configuration file");
            Terminal.Error(e);
            Terminal.Error($"Last property that was being parsed: {lastProp}");
            Environment.Exit(1);
        }
    }


    /// <summary>
    /// Instantiate a configuration with the minimal settings
    /// </summary>
    /// <param name="address">Listening address (es: "127.0.0.1" or "192.168.1.2" or "" for any)</param>
    /// <param name="port">Listening port</param>
    /// <param name="staticPath">Path of the static folder</param>
    /// <param name="debugInfo">Class holding debugging information</param>
    /// <param name="ipMode">Sets whether listen only to ipv6 addresses</param>
    /// <param name="requestMaxSize"></param>
    /// <param name="defaultSessionExpirationTime"></param>
    /// <param name="sslConfiguration"></param>
    public Configuration(string address, ushort port, string staticPath, Debugger? debugInfo = null,
        IpMode ipMode = IpMode.Any, int requestMaxSize = KILOBYTE, ulong? defaultSessionExpirationTime = null,
        SslConfiguration? sslConfiguration = null)
    {
        Address = address;
        Port = port;
        StaticFolderPath = staticPath;
        Debug = debugInfo ?? new Debugger();
        ListeningMode = ipMode;
        //default 1KB max requests
        RequestMaxSize = requestMaxSize;
        //default one day
        DefaultSessionExpirationTime = defaultSessionExpirationTime ?? (ulong) TimeSpan.FromDays(1).Ticks;
        SslSettings = sslConfiguration ?? new SslConfiguration();
        WebSocketOptions = new WebSocketOptions();
        Http = new HttpOptions();
        Http.ApplyLegacyRequestMaxSize(RequestMaxSize);
        Upload = new UploadOptions();
        Security = new SecurityOptions();
        Compression = new CompressionOptions();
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

    public void AddExpressMapping(string path, HttpMethod method, Delegate func)
    {
        var map = new ExpressMap(path, method, func);
        expressMapping.Add(map);
        
        ExpressRouteAdded?.Invoke(map);
    }

    protected internal List<ExpressMap> ExpressRoutes => expressMapping;
    internal IReadOnlyList<RequestMiddleware> Middleware => middleware;
    public WebSocketRouter WebSocketRouter => webSocketRouter;

    public void Use(RequestMiddleware requestMiddleware)
    {
        middleware.Add(requestMiddleware);
        MiddlewareAdded?.Invoke();
    }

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

    public WebSocketEndpoint WebSocket(string path, Action<WebSocketConnection> handler)
    {
        var endpoint = webSocketRouter.Map(path, handler);
        WebSocketRouteAdded?.Invoke(endpoint);
        return endpoint;
    }

    public WebSocketEndpoint WebSocket(string path, Func<WebSocketConnection, Task> handler)
    {
        var endpoint = webSocketRouter.Map(path, handler);
        WebSocketRouteAdded?.Invoke(endpoint);
        return endpoint;
    }

    /// <summary>
    /// Add an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the object</param>
    /// <param name="o">Object to share</param>
    public void AddSharedObject(string name, object o) => SharedObjects.Add(name, o);

    /// <summary>
    /// Get an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the shared object</param>
    public object GetSharedObject(string name) => SharedObjects[name];

    /// <summary>
    /// Remove an object shared between all servlet
    /// </summary>
    /// <param name="name">Name of the shared object</param>
    public void RemoveSharedObject(string name) => SharedObjects.Remove(name);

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
        customGlobalCookies.Remove(cookie.name);
        customGlobalCookies.Add(cookie.name, cookie);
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

    public List<string> GetRawArguments() => rawArguments;

    public void HideBrandingOnStartup() => HideBranding = true;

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
