using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Craftory.Suite;

public enum LogFilter
{
    All,
    Both,
    ErrOnly,
    WrnOnly
}

public enum Severity
{
    Info,
    Pass,
    Wrn,
    Err
}

public sealed class SuiteLogger : IDisposable
{
    private readonly LogFilter _filter;
    private readonly StreamWriter? _writer;
    public string? LogFilePath { get; }

    public int ErrorCount { get; private set; }
    public int WarningCount { get; private set; }
    public int PassCount { get; private set; }
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();

    public SuiteLogger(LogFilter filter, string? logDir, string modeTag)
    {
        _filter = filter;
        if (!string.IsNullOrWhiteSpace(logDir))
        {
            Directory.CreateDirectory(logDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            LogFilePath = Path.Combine(logDir, $"suite_{modeTag}_{stamp}.log");
            _writer = new StreamWriter(LogFilePath, false, Encoding.UTF8) { AutoFlush = true };
        }
    }

    public static LogFilter ParseFilter(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return LogFilter.All;
        return raw.Trim().ToLowerInvariant() switch
        {
            "err" or "error" or "errors" => LogFilter.ErrOnly,
            "wrn" or "warn" or "warning" or "warnings" => LogFilter.WrnOnly,
            "both" or "err+wrn" or "wrn+err" => LogFilter.Both,
            _ => LogFilter.All
        };
    }

    public void Banner(string title)
    {
        string line = $"================ {title} ================";
        WriteRaw(line, ConsoleColor.Cyan, forceConsole: true);
    }

    public void Info(string category, string message) => Log(Severity.Info, category, message);
    public void Pass(string category, string message) => Log(Severity.Pass, category, message);
    public void Warn(string category, string message) => Log(Severity.Wrn, category, message);
    public void Error(string category, string message) => Log(Severity.Err, category, message);

    public void Log(Severity severity, string category, string message)
    {
        if (severity == Severity.Err)
        {
            ErrorCount++;
            Errors.Add($"[{category}] {message}");
        }
        else if (severity == Severity.Wrn)
        {
            WarningCount++;
            Warnings.Add($"[{category}] {message}");
        }
        else if (severity == Severity.Pass)
        {
            PassCount++;
        }

        string tag = severity switch
        {
            Severity.Pass => "PASS",
            Severity.Wrn => "WRN ",
            Severity.Err => "ERR ",
            _ => "INFO"
        };

        string formatted = $"[{DateTime.Now:HH:mm:ss.fff}] [{tag}] [{category}] {message}";
        _writer?.WriteLine(formatted);

        if (!ShouldEmitToConsole(severity)) return;

        ConsoleColor color = severity switch
        {
            Severity.Pass => ConsoleColor.Green,
            Severity.Wrn => ConsoleColor.Yellow,
            Severity.Err => ConsoleColor.Red,
            _ => ConsoleColor.Gray
        };

        WriteRaw(formatted, color, forceConsole: false);
    }

    public void Summary()
    {
        string status = ErrorCount == 0 ? "OK" : "FAILED";
        string summary = $"SUMMARY [{status}] | Filter={_filter} | PASS={PassCount} | WRN={WarningCount} | ERR={ErrorCount}";
        ConsoleColor col = ErrorCount > 0 ? ConsoleColor.Red : (WarningCount > 0 ? ConsoleColor.Yellow : ConsoleColor.Green);
        WriteRaw(summary, col, forceConsole: true);
        if (!string.IsNullOrEmpty(LogFilePath))
        {
            WriteRaw($"LOG FILE: {LogFilePath}", ConsoleColor.DarkCyan, forceConsole: true);
        }
    }

    private bool ShouldEmitToConsole(Severity severity) => _filter switch
    {
        LogFilter.All => true,
        LogFilter.Both => severity is Severity.Err or Severity.Wrn,
        LogFilter.ErrOnly => severity == Severity.Err,
        LogFilter.WrnOnly => severity == Severity.Wrn,
        _ => true
    };

    private void WriteRaw(string line, ConsoleColor color, bool forceConsole)
    {
        if (forceConsole) _writer?.WriteLine(line);
        ConsoleColor prev = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(line);
        Console.ForegroundColor = prev;
    }

    public void Dispose()
    {
        _writer?.Dispose();
    }
}
