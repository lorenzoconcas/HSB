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

    /// <summary>Log file path.</summary>
    public string LogPath { get; set; }

    /// <summary>Minimum level written to the log file.</summary>
    public LogLevel LogLevel { get; set; }

    public Debugger()
    {
        Enabled = false;
        Verbose = true;
        LogPath = Path.Combine(AppContext.BaseDirectory, $"log_{GetDateFormatted()}.txt");
        LogLevel = LogLevel.Info;
    }


    public Debugger(bool enabled, bool verbose, string logPath = "",
        LogLevel logLevel = LogLevel.Info)
    {
        this.Enabled = enabled;
        this.Verbose = verbose;
        this.LogPath = logPath == "" ? $"{AppContext.BaseDirectory}log_{GetDateFormatted()}.txt" : logPath;
        this.LogLevel = logLevel;
    }

    private static string GetDateFormatted()
    {
        return DateTime.Now.ToString("yyyy_mm_dd_hh_MM");
    }

    /// <summary>Reads the debugger settings; every key is optional and matched ignoring case.</summary>
    internal static Debugger FromJson(JsonElement json)
    {
        var defaults = new Debugger();
        return new Debugger(
            JsonUtils.Find(json, "enabled", out var enabled) ? enabled.GetBoolean() : defaults.Enabled,
            JsonUtils.Find(json, "verbose", out var verbose) ? verbose.GetBoolean() : defaults.Verbose,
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