using System;
using System.IO;

namespace Craftory.Suite;

public static class Program
{
    public static int Main(string[] args)
    {
        string mode = "all";
        string level = "all";
        string? repoRoot = null;
        bool noLogFile = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if ((a == "--mode" || a == "-m") && i + 1 < args.Length)
            {
                mode = args[++i].Trim().ToLowerInvariant();
            }
            else if ((a == "--level" || a == "-l" || a == "--filter") && i + 1 < args.Length)
            {
                level = args[++i].Trim().ToLowerInvariant();
            }
            else if (a == "--err")
            {
                level = "err";
            }
            else if (a == "--wrn" || a == "--warn")
            {
                level = "wrn";
            }
            else if (a == "--both")
            {
                level = "both";
            }
            else if (a == "--root" && i + 1 < args.Length)
            {
                repoRoot = args[++i];
            }
            else if (a == "--no-log")
            {
                noLogFile = true;
            }
        }

        repoRoot ??= FindRepoRoot();
        string? logDir = noLogFile ? null : Path.Combine(repoRoot, "craftory", "Logs");
        LogFilter filter = SuiteLogger.ParseFilter(level);

        using var log = new SuiteLogger(filter, logDir, mode);
        log.Info("SUITE", $"Craftory Suite | mode={mode} | level={filter} | root={repoRoot}");

        if (mode is "test" or "all")
        {
            RegressionTests.RunAll(log);
        }
        if (mode is "bench" or "all")
        {
            BenchmarkRunner.RunAll(log);
        }
        if (mode is "audit" or "all")
        {
            IntegrityAuditor.RunAll(log, repoRoot);
        }

        log.Summary();
        return log.ErrorCount == 0 ? 0 : 1;
    }

    public static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            if (File.Exists(Path.Combine(dir, "craftory", "Craftory.csproj")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        return Directory.GetCurrentDirectory();
    }
}
