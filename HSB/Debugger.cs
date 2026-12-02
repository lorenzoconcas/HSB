using System.Diagnostics;
using System.Text.Json;
using HSB.Constants;
using HSB.Utils;
namespace HSB;

public class Debugger
{

    /// <summary>Logs requests, routes, rejections and errors. Also makes 5xx pages show exception details: keep it off in production.</summary>
    public bool Enabled { get; set; }

    /// <summary>Write the log to the console as well.</summary>
    public bool Verbose { get; set; }

    /// <summary>Port of the (not yet written) debug server.</summary>
    public int Port { get; set; }

    /// <summary>Address of the (not yet written) debug server.</summary>
    public string Address { get; set; }

    /// <summary>Log file path.</summary>
    public string LogPath { get; set; }

    /// <summary>Minimum level written to the log file.</summary>
    public LogLevel LogLevel { get; set; }

    public bool UseDebugCertificate;

    //Todo : add an authentication method to access the socket of the debugger
    //Todo : establish communication rules between debugger and client

    public Debugger()
    {
        Enabled = false;
        Verbose = true;
        Port = 8081;
        Address = "127.0.0.1";
        LogPath = Path.Combine(AppContext.BaseDirectory, $"log_{GetDateFormatted()}.txt");
        LogLevel = LogLevel.Info;

        StartDebugServer();
    }


    public Debugger(bool enabled, bool verbose, int port, string address, string logPath = "",
        LogLevel logLevel = LogLevel.Info)
    {
        this.Enabled = enabled;
        this.Verbose = verbose;
        this.Port = port;
        this.Address = address;
        this.LogPath = logPath == "" ? $"{AppContext.BaseDirectory}log_{GetDateFormatted()}.txt" : logPath;
        this.LogLevel = logLevel;

        StartDebugServer();
    }

    private void StartDebugServer()
    {
        if (Enabled)
        {
            Terminal.Debug("Debug server has not been written yet");
            //The writing of this feature is complex as is the rest of the entire project
        }
    }


    private static string GetDateFormatted()
    {
        return DateTime.Now.ToString("yyyy_mm_dd_hh_MM");
    }

    /// <summary>Reads the debugger settings; every key is optional and matched ignoring case.</summary>
    public static Debugger FromJson(JsonElement json)
    {
        var defaults = new Debugger();
        return new Debugger(
            JsonUtils.Find(json, "enabled", out var enabled) ? enabled.GetBoolean() : defaults.Enabled,
            JsonUtils.Find(json, "verbose", out var verbose) ? verbose.GetBoolean() : defaults.Verbose,
            JsonUtils.Find(json, "port", out var port) ? port.GetInt32() : defaults.Port,
            JsonUtils.Find(json, "address", out var address) ? address.GetString() ?? "127.0.0.1" : defaults.Address,
            JsonUtils.Find(json, "logPath", out var logPath) ? logPath.GetString() ?? "" : "",
            JsonUtils.Find(json, "logLevel", out var logLevel) ? (LogLevel) logLevel.GetInt32() : defaults.LogLevel
        );
    }

    public void ERROR<T>(T o, bool printExtraInfo = true)
    {
        if (Verbose)
            Terminal.Error(o, printExtraInfo);
        if ((int) LogLevel > (int) LogLevel.Error || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("W", msg));
    }

    public void WARNING<T>(T o, bool printExtraInfo = true)
    {
        if (Verbose)
            Terminal.Warning(o, printExtraInfo);

        if ((int) LogLevel > (int) LogLevel.Warning || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("W", msg));
    }

    public void INFO<T>(T o, bool printExtraInfo = true)
    {
        if (Verbose)
            Terminal.Info(o, printExtraInfo);

        if ((int) LogLevel > (int) LogLevel.Info || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("I", msg));
    }

    public void DEBUG<T>(T o, bool printExtraInfo = true)
    {
        if (Verbose)
            Terminal.Debug(o, printExtraInfo);
        if (LogLevel != LogLevel.All || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("D", msg));
    }

    private void AppendToFile(string content)
    {
        if (Enabled)
        {
            File.AppendAllText(LogPath, content);
        }
    }

    private static string GetMessage(string lvl, string msg)
    {
        return $"[HSB] [{Environment.ProcessId}] [{GetDateFormatted()}][{lvl}][{msg}]\n";
    }
    
    
}