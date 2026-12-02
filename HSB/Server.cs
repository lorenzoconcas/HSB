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
using HSB.Components.Attributes;
using HSB.Components.Controller;
using HSB.Constants.TLS.Manual;
using HSB.Exceptions;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

public partial class Server : IDisposable
{
    private IPAddress? _ipAddress;
    private IPEndPoint? _localEndPoint;
    private IPEndPoint? _sslLocalEndPoint;
    private readonly Configuration _config;
    private Socket _listener;
    private Socket? _sslListener;
    private TlsConnection? _tlsConnection;
    private readonly SemaphoreSlim _uploadConcurrencyLimiter;
    private readonly Dictionary<HttpMethod, List<Map>> _routesByMethod = [];
    private readonly ConcurrentDictionary<string, int> _webSocketConnectionsByIp = new(StringComparer.OrdinalIgnoreCase);
    private readonly RequestRateLimiter? _requestRateLimiter;
    private RequestPipelineDelegate _requestPipeline;

    private X509Certificate2? _serverCertificate;

    //routing-related variables
    private List<Map> routes = [];


    /// <summary>
    /// Calculates the IP Address to listen to based on configuration
    /// </summary>
    private void SetIpAddress()
    {
        if (_config.Address == "")
        {
            _ipAddress = _config.ListeningMode switch
            {
                IpMode.Ipv4 => IPAddress.Any,
                _ => IPAddress.IPv6Any,
            };
            return;
        }


        List<IPAddress> addresses = [.. Dns.GetHostAddresses(_config.Address, AddressFamily.InterNetwork)];

        //this fixes an error where user specifies an ipv4 address but want the server to listen BOTH or ipv6 only

        if (addresses.Count != 0)
        {
            _ipAddress = addresses.First();
            _config.ListeningMode = IpMode.Ipv4;
        }
        else
        {
            addresses = [.. Dns.GetHostAddresses(_config.Address, AddressFamily.InterNetworkV6)];
            if (addresses.Count != 0)
            {
                _ipAddress = addresses.First();
                _config.ListeningMode = IpMode.Ipv6;
            }
            else
            {
                _config.Debug.ERROR("Cannot determine address to listen to");
                Environment.Exit((int) ServerErrors.AddressNotFound);
            }
        }
    }


    /// <summary>
    /// Initializes the endpoints and listeners based on configuration
    /// </summary>
    private void SetEndpoint()
    {
        _localEndPoint = new IPEndPoint(_ipAddress!, _config.Port);
        _listener = new Socket(_ipAddress!.AddressFamily,
            SocketType.Stream, ProtocolType.Tcp);


        if (_config.ListeningMode != IpMode.Any) return;
        _listener.DualMode = true;
    }

    /// <summary>
    /// If configuration has SSL enabled, initializes the SSL listener and endpoint
    /// </summary>
    private void SetSsl()
    {
        var sslConf = _config.SslSettings;


        //if ssl is set and configuration is set to use two ports we start the sslListener
        if ((!sslConf.IsEnabled() && !sslConf.IsDebugModeEnabled())) return;
        X509Certificate2? cert = null;
        if (sslConf.UseDebugCertificate)
        {
            _config.Debug.INFO("Server is set to use a debug certificate");
            cert = SslConfiguration.TryLoadDebugCertificate(c: _config);
            if (cert == null)
            {
                _config.Debug.ERROR("Cannot load debug certificate, server cannot start with this configuration!");
                Environment.Exit((int) ServerErrors.CannotLoadDebugCertificate);
            }
        }
        else if (sslConf.IsEnabled())
            cert = sslConf.GetCertificate();

        _serverCertificate = cert;

        if (cert != null)
        {
            _tlsConnection = new TlsConnection(
                cert,
                sslConf.GetProtocols(),
                sslConf.CheckCertificateRevocation,
                sslConf.ClientCertificateRequired
            );
            if ((_config.Http.Versions & HttpVersions.Http2) != 0)
            {
                _tlsConnection.ApplicationProtocols.Add(SslApplicationProtocol.Http2);
            }

            _tlsConnection.ApplicationProtocols.Add(SslApplicationProtocol.Http11);
        }


        if (sslConf.PortMode != SSL_PORT_MODE.DUAL_PORT) return;
        _sslLocalEndPoint = new IPEndPoint(_ipAddress!, _config.SslSettings.SslPort);
        if (_sslLocalEndPoint == null)
        {
            _config.Debug.ERROR("Cannot create SSL endpoint");
            Environment.Exit((int) ServerErrors.CannotCreateSslEndpoint);
        }

        _sslListener = new Socket(_ipAddress!.AddressFamily,
            SocketType.Stream, ProtocolType.Tcp);
        // like the plain listener, the HTTPS one must accept IPv4 clients when it listens on "any" address
        if (_config.ListeningMode == IpMode.Any)
        {
            _sslListener.DualMode = true;
        }

        if (_sslListener != null) return;
        _config.Debug.ERROR("Cannot create SSL listener");
        Environment.Exit((int) ServerErrors.CannotCreateSslListener);
    }

    private void PrintFinalInfo()
    {
        if (_config.SslSettings.IsEnabled() || _config.SslSettings.IsDebugModeEnabled())
        {
            _config.Debug.INFO("Server is running in SSL mode");
        }


        var prefix = "http";
        if ((_config.SslSettings.IsEnabled() || _config.SslSettings.IsDebugModeEnabled()) &&
            _config.SslSettings.PortMode == SSL_PORT_MODE.DUAL_PORT)
        {
            _config.Debug.INFO(_config.PublicUrl == ""
                ? $"Listening at https://{_sslLocalEndPoint}/"
                : $"Listening at https://{_config.PublicUrl}:{_config.SslSettings.SslPort}/");
        }

        else if ((_config.SslSettings.IsEnabled() || _config.SslSettings.IsDebugModeEnabled()) &&
                 _config.SslSettings.PortMode == SSL_PORT_MODE.SINGLE_PORT)
            prefix += "s";

        _config.Debug.INFO(_config.PublicUrl == ""
            ? $"Listening at {prefix}://{_localEndPoint}/"
            : $"Listening at {prefix}://{_config.PublicUrl}:{_config.Port}/");

        _config.Debug.INFO("Server started");
    }

    public Server(Configuration? config = null)
    {
        _ipAddress = IPAddress.Any;
        _listener = null!;
        _sslListener = null;
        _tlsConnection = null;
        _serverCertificate = null;
        _uploadConcurrencyLimiter = new SemaphoreSlim(1, 1);
        _requestPipeline = static _ => ValueTask.CompletedTask;

        config ??= new Configuration();

        if (!config.HideBranding)
            CliUtils.PrintLogo();

        if (config.Port == 0)
        {
            //if port is 0, we use a random port in the range 1024-65535
            config.Port = (ushort) new Random().Next(1024, 65535);
        }

        _config = config;

        if (config.SslSettings.SslHandler == SslHandler.Hsb && (config.SslSettings.IsEnabled() || config.SslSettings.IsDebugModeEnabled()))
        {
            if (!config.SslSettings.AllowExperimentalHsbTls)
            {
                throw new InvalidOperationException(
                    "SslHandler.Hsb is an experimental, unaudited TLS implementation and is disabled by default. " +
                    "Use SslHandler.Native, or set SslConfiguration.AllowExperimentalHsbTls = true for development and research only.");
            }

            _config.Debug.WARNING("EXPERIMENTAL HSB TLS handler is enabled: it is not audited and must not be used in production");
        }
        _config.Http.ApplyLegacyRequestMaxSize(_config.RequestMaxSize);
        _config.Upload.Clamp();
        _config.Security.Clamp();
        _uploadConcurrencyLimiter =
            new SemaphoreSlim(_config.Upload.MaxConcurrentUploads, _config.Upload.MaxConcurrentUploads);
        _requestRateLimiter = _config.Security.RateLimit.Enabled ? new RequestRateLimiter(_config.Security.RateLimit) : null;

        _config.ExpressRouteAdded += (r) =>
        {
            var newMap = new Map()
            {
                Path = r.Path,
                SubRoutes =
                [
                    new RoutableMethod()
                    {
                        Delegate = r.Delegate,
                        HttpMethod = r.HttpMethod,
                        Path = "/"
                    }
                ]
            };
            routes.Add(newMap);
            _routesByMethod[r.HttpMethod].Add(newMap);
            
          

            _config.Debug.INFO(
                $"Route |{Terminal.FG_TO_STRING(FgColor.Green)}{r.HttpMethod}{Terminal.RESET} -> {r.Path} (Delegate)");
        };

        _config.WebSocketRouteAdded += endpoint =>
        {
            _config.Debug.INFO(
                $"WebSocket | {Terminal.FG_TO_STRING(FgColor.Green)}WS{Terminal.RESET} -> {endpoint.Path} (Delegate)");
        };


        config.Debug.INFO("Starting logging...");


        SetIpAddress();
        SetEndpoint();
        SetSsl();
        MapRoutes();
        PrintFinalInfo();
        
        _config.SetRoutes(routes);
        
                
        ExecuteModule(ModuleType.Global, _config);
        ExecuteModule(ModuleType.Service, _config);
        RebuildRequestPipeline();
        _config.MiddlewareAdded += RebuildRequestPipeline;
        
        //end of the server initialization
    }

    private static bool ExecuteModule(ModuleType type, Configuration config, Request? req = null, Response? res = null,
        MethodInfo? @delegate = null)
    {
        var modules = InstanceManager<ModuleManager>.GetInstance().GetModules(type, config.EnabledModules);
        foreach (var m in modules)
        {
            //    var r = m.InvokeMember("Process", BindingFlags., null, null, [req, res]);

            var method = m.method;
            var parameters = method.GetParameters();
            List<object> callingParams = [];

            foreach (var field in parameters)
            {
                var parameterType = field.ParameterType;

                if (parameterType.IsByRef)
                {
                    parameterType = parameterType.GetElementType()!;
                }

                if (parameterType == typeof(Request))
                {
                    callingParams.Add(req!);
                }
                else if (parameterType == typeof(Response))
                {
                    callingParams.Add(res!);
                }
                else if (parameterType == typeof(Configuration))
                {
                    callingParams.Add(config);
                }
                else if (parameterType == typeof(MethodInfo))
                {
                    callingParams.Add(@delegate!);
                }
            }

            var instance = Activator.CreateInstance(m.type);
            var result = method.Invoke(instance, callingParams.ToArray());
            if (result is not ModuleExitCode r)
            {
                throw new InvalidModuleResponseException(m);
            }

            switch (r)
            {
                case ModuleExitCode.Reject: return false;
                case ModuleExitCode.Error:
                    Terminal.Info($"An error occured with module {m.name}");
                    break;
                default:
                case ModuleExitCode.Success:
                case ModuleExitCode.Continue:
                    // Keep going: every module of this type gets its say, only Reject stops the chain.
                    // (This used to "return true" here, so only the first module of each type ever ran and
                    // the IP filter was never executed.)
                    break;
            }
        }

        return true;
    }

    // ---- lifecycle ------------------------------------------------------------------------------

    private readonly CancellationTokenSource _shutdown = new();
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<long, Socket> _openConnections = new();
    private long _connectionIds;
    private int _state; // 0 = created, 1 = running, 2 = stopped

    /// <summary>True between a successful start and the call to <see cref="Stop"/>.</summary>
    public bool IsRunning => Volatile.Read(ref _state) == 1;

    /// <summary>Number of client connections currently open (idle persistent connections included).</summary>
    public int OpenConnections => _openConnections.Count;

    /// <summary>
    /// Starts the server and blocks until <see cref="Stop"/> (or <see cref="Dispose"/>) is called from another thread.
    /// Start-up errors, such as a port that is already in use, are logged and end the call.
    /// </summary>
    public void Start(bool openInBrowser = false)
    {
        if (_localEndPoint == null)
        {
            _config.Debug.ERROR("An error occurred while initializing the server (local endpoint is null)");
            Environment.Exit((int) ServerErrors.CannotCreateLocalEndpoint);
            return;
        }

        try
        {
            StartListening(openInBrowser);
        }
        catch (Exception e)
        {
            _config.Debug.ERROR(e);
            return;
        }

        _stopped.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Starts the server in the background: the returned task completes once the sockets are listening, and
    /// failures (port in use, ...) are thrown. Use <see cref="StopAsync"/> to shut it down.
    /// </summary>
    public Task StartAsync(bool openInBrowser = false)
    {
        try
        {
            StartListening(openInBrowser);
            return Task.CompletedTask;
        }
        catch (Exception e)
        {
            return Task.FromException(e);
        }
    }

    private void StartListening(bool openInBrowser)
    {
        if (_localEndPoint == null)
        {
            throw new InvalidOperationException("The server has no local endpoint (invalid address or port configuration).");
        }

        var previous = Interlocked.CompareExchange(ref _state, 1, 0);
        if (previous != 0)
        {
            throw new InvalidOperationException(previous == 1
                ? "The server is already running."
                : "A stopped server cannot be started again; create a new Server instance.");
        }

        try
        {
            _listener.Bind(_localEndPoint);
            _listener.Listen(Math.Max(8192, Convert.ToInt32(_config.MaxConnections)));

            var sslConf = _config.SslSettings;

            if (sslConf.IsEnabled() || sslConf.IsDebugModeEnabled())
            {
                //sslListener and sslLocalEndPoint are not null because we checked in the constructor
                if (_sslListener != null)
                {
                    _sslListener!.Bind(_sslLocalEndPoint!);
                    _sslListener.Listen(8192);
                }
            }

            OpenInBrowserIfSet(openInBrowser, sslConf.IsEnabled(),
                sslConf.PortMode == SSL_PORT_MODE.DUAL_PORT ? _sslLocalEndPoint! : _localEndPoint);

            //this makes the second port listen to SSL requests
            if ((sslConf.IsEnabled() || sslConf.IsDebugModeEnabled()) && sslConf.PortMode == SSL_PORT_MODE.DUAL_PORT)
            {
                _ = Task.Run(() => AcceptLoopAsync(_sslListener!, true));
            }

            //since the base port is always listening this is always executed
            var sslMode = (sslConf.IsEnabled() || sslConf.IsDebugModeEnabled()) &&
                          sslConf.PortMode == SSL_PORT_MODE.SINGLE_PORT;

            _ = Task.Run(() => AcceptLoopAsync(_listener, sslMode));

            StartHttp3();
        }
        catch
        {
            // Startup failed: leave a stopped server behind instead of a half-open one.
            Interlocked.Exchange(ref _state, 2);
            _shutdown.Cancel();
            CloseListeners();
            _stopped.TrySetResult();
            throw;
        }
    }

    /// <summary>
    /// Stops accepting connections, lets requests that are being answered finish (idle persistent connections are
    /// closed at once, WebSockets are closed) and force-closes whatever is left after <paramref name="drainTimeout"/>
    /// (default 10 seconds). Safe to call more than once.
    /// </summary>
    public async Task StopAsync(TimeSpan? drainTimeout = null)
    {
        if (Interlocked.Exchange(ref _state, 2) != 1)
        {
            // never started, or already stopped: just make sure everything is released
            _shutdown.Cancel();
            CloseListeners();
            _stopped.TrySetResult();
            return;
        }

        var timeout = drainTimeout ?? TimeSpan.FromSeconds(10);
        _config.Debug.INFO($"Stopping the server ({_openConnections.Count} open connections)");

        _config.ShuttingDown = true;
        _shutdown.Cancel(); // wakes idle keep-alive connections, makes responses say "Connection: close"
        CloseListeners();   // no new connections

        foreach (var endpoint in _config.WebSocketRouter.Endpoints)
        {
            foreach (var connection in endpoint.Connections)
            {
                try
                {
                    await connection.CloseAsync();
                }
                catch (Exception e)
                {
                    _config.Debug.DEBUG(e);
                }
            }
        }

        var deadline = DateTime.UtcNow + timeout;
        while (!_openConnections.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        foreach (var open in _openConnections.Values)
        {
            try
            {
                open.Close(); // hard close: its handler fails and the connection task ends
            }
            catch
            {
                // ignored
            }
        }

        // Give the connection tasks a moment to unwind so OpenConnections is accurate when this returns.
        var unwind = DateTime.UtcNow.AddSeconds(1);
        while (!_openConnections.IsEmpty && DateTime.UtcNow < unwind)
        {
            await Task.Delay(10);
        }

        _stopped.TrySetResult();
    }

    /// <summary>Blocking version of <see cref="StopAsync"/>.</summary>
    public void Stop(TimeSpan? drainTimeout = null)
    {
        StopAsync(drainTimeout).GetAwaiter().GetResult();
    }

    /// <summary>Stops the server immediately, without waiting for requests in progress.</summary>
    public void Dispose()
    {
        Stop(TimeSpan.Zero);
    }

    private void CloseListeners()
    {
        StopHttp3();

        foreach (var listener in new[] {_listener, _sslListener})
        {
            try
            {
                listener?.Close();
            }
            catch
            {
                // ignored
            }
        }
    }

    private static void OpenInBrowserIfSet(bool openInBrowser, bool ssl, IPEndPoint endpoint)
    {
        if (!openInBrowser) return;
        var psi = new ProcessStartInfo
        {
            FileName = $"http{(ssl ? "s" : "")}:{endpoint}",
            UseShellExecute = true
        };
        System.Diagnostics.Process.Start(psi);
    }

    private readonly object _webSocketAdmissionLock = new();
    public Configuration GetConfiguration()
    {
        return _config;
    }
}
