// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Text.Json;
using HSB.Constants;
using HSB.Utils;
namespace HSB;

public class Logger
{

    /// <summary>Logs requests, routes, rejections and errors. Also makes 5xx pages show exception details: keep it off in production.</summary>
    public bool Enabled { get; set; }

    /// <summary>Write the log to the console as well.</summary>
    public bool Verbose { get; set; }

    /// <summary>
    /// Receives every message with its level, whatever <see cref="Verbose"/>, <see cref="Enabled"/> and
    /// <see cref="LogLevel"/> say: this is where another logging library is connected. It is called from the threads
    /// that serve requests; what it throws is ignored.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Action<LogLevel, string>? Sink { get; set; }

    /// <summary>Log file path.</summary>
    public string LogPath { get; set; }

    /// <summary>Minimum level written to the log file.</summary>
    public LogLevel LogLevel { get; set; }

    public Logger()
    {
        Enabled = false;
        Verbose = true;
        LogPath = Path.Combine(AppContext.BaseDirectory, $"log_{GetDateFormatted()}.txt");
        LogLevel = LogLevel.Info;
    }


    public Logger(bool enabled, bool verbose, string logPath = "",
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
    internal static Logger FromJson(JsonElement json)
    {
        var defaults = new Logger();
        return new Logger(
            JsonUtils.Find(json, "enabled", out var enabled) ? enabled.GetBoolean() : defaults.Enabled,
            JsonUtils.Find(json, "verbose", out var verbose) ? verbose.GetBoolean() : defaults.Verbose,
            JsonUtils.Find(json, "logPath", out var logPath) ? logPath.GetString() ?? "" : "",
            JsonUtils.Find(json, "logLevel", out var logLevel) ? (LogLevel) logLevel.GetInt32() : defaults.LogLevel
        );
    }

    public void Error<T>(T o, bool printExtraInfo = true)
    {
        Forward(LogLevel.Error, o);
        if (Verbose)
            Terminal.Error(o, printExtraInfo);
        if ((int) LogLevel > (int) LogLevel.Error || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("E", msg));
    }

    public void Warning<T>(T o, bool printExtraInfo = true)
    {
        Forward(LogLevel.Warning, o);
        if (Verbose)
            Terminal.Warning(o, printExtraInfo);

        if ((int) LogLevel > (int) LogLevel.Warning || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("W", msg));
    }

    public void Info<T>(T o, bool printExtraInfo = true)
    {
        Forward(LogLevel.Info, o);
        if (Verbose)
            Terminal.Info(o, printExtraInfo);

        if ((int) LogLevel > (int) LogLevel.Info || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("I", msg));
    }

    public void Debug<T>(T o, bool printExtraInfo = true)
    {
        Forward(LogLevel.All, o);
        if (Verbose)
            Terminal.Debug(o, printExtraInfo);
        if (LogLevel != LogLevel.All || LogLevel <= 0 || o == null) return;
        var msg = o.ToString() ?? "";
        AppendToFile(GetMessage("D", msg));
    }

    private void Forward<T>(LogLevel level, T message)
    {
        if (Sink == null || message == null) return;
        try
        {
            Sink(level, message.ToString() ?? "");
        }
        catch (Exception e)
        {
            Terminal.Error($"The log sink failed: {e.Message}");
        }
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