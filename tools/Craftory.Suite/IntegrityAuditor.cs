using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Craftory.Simulation;

namespace Craftory.Suite;

public static class IntegrityAuditor
{
    private static readonly Regex ResPathRegex = new(@"path\s*=\s*""res://([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex CaseStructRegex = new(@"case\s+StructureType\.([A-Za-z0-9_]+)\s*:", RegexOptions.Compiled);
    private static readonly Regex PortMarkerRegex = new(@"AddPort\s*\([^,]+,\s*""(Port_(?:BeltIn|BeltOut|PipeIn|PipeOut|PipeBi|Pole)[A-Za-z0-9_]*)""", RegexOptions.Compiled);

    public static void RunAll(SuiteLogger log, string repoRoot)
    {
        log.Banner("CRAFTORY DEBUGGER & INTEGRITY AUDIT");

        string craftoryDir = Path.Combine(repoRoot, "craftory");
        if (!Directory.Exists(craftoryDir))
        {
            log.Error("AUDIT", $"craftory directory not found at {craftoryDir}");
            return;
        }

        AuditGodotResourceRefs(log, craftoryDir);
        AuditExternalAssets(log, craftoryDir);
        AuditPrefabPortsAgainstRecipes(log, craftoryDir);
        AuditGodotRuntimeLogs(log, craftoryDir);
        AuditSourceHygiene(log, craftoryDir);
    }

    private static void AuditGodotResourceRefs(SuiteLogger log, string craftoryDir)
    {
        int filesChecked = 0;
        int refsChecked = 0;
        int broken = 0;

        foreach (string ext in new[] { "*.tres", "*.tscn" })
        {
            foreach (string file in Directory.EnumerateFiles(craftoryDir, ext, SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}.godot{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                filesChecked++;
                string text = File.ReadAllText(file);
                foreach (Match m in ResPathRegex.Matches(text))
                {
                    refsChecked++;
                    string rel = m.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar);
                    string full = Path.Combine(craftoryDir, rel);
                    if (!File.Exists(full))
                    {
                        broken++;
                        string shortFile = Path.GetRelativePath(craftoryDir, file);
                        bool isExternalUnused = shortFile.StartsWith($"assets{Path.DirectorySeparatorChar}external{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                                                !shortFile.EndsWith("EA_Water_Lagoon.tres", StringComparison.OrdinalIgnoreCase);
                        if (isExternalUnused)
                        {
                            log.Warn("RES_REF", $"Broken res:// ref in external pack file {shortFile} -> res://{m.Groups[1].Value}");
                        }
                        else
                        {
                            log.Error("RES_REF", $"Broken res:// reference in {shortFile} -> res://{m.Groups[1].Value}");
                        }
                    }
                }
            }
        }

        if (broken == 0)
        {
            log.Pass("RES_REF", $"Checked {filesChecked} .tres/.tscn files ({refsChecked} ext_resource refs) — 0 broken.");
        }
    }

    private static void AuditExternalAssets(SuiteLogger log, string craftoryDir)
    {
        string extRoot = Path.Combine(craftoryDir, "assets", "external");
        if (!Directory.Exists(extRoot))
        {
            log.Warn("ASSETS", "craftory/assets/external directory not found (procedural fallbacks active).");
            return;
        }

        int junkCount = 0;
        foreach (string dir in Directory.EnumerateDirectories(extRoot, "__MACOSX", SearchOption.AllDirectories))
        {
            junkCount++;
            log.Error("ASSETS", $"Found macOS archive junk folder: {Path.GetRelativePath(craftoryDir, dir)}");
        }

        foreach (string file in Directory.EnumerateFiles(extRoot, "._*", SearchOption.AllDirectories))
        {
            junkCount++;
            log.Error("ASSETS", $"Found AppleDouble junk file: {Path.GetRelativePath(craftoryDir, file)}");
        }

        foreach (string pack in new[] { "Animals", "Water", "Sound" })
        {
            string packDir = Path.Combine(extRoot, pack);
            if (!Directory.Exists(packDir))
            {
                log.Warn("ASSETS", $"Optional external asset pack missing: assets/external/{pack}");
            }
        }

        if (junkCount == 0)
        {
            log.Pass("ASSETS", "External asset tree clean (0 __MACOSX / AppleDouble junk files).");
        }
    }

    private static void AuditPrefabPortsAgainstRecipes(SuiteLogger log, string craftoryDir)
    {
        string registryPath = Path.Combine(craftoryDir, "src", "Drivers", "Factory", "PrefabRegistry.cs");
        if (!File.Exists(registryPath))
        {
            log.Error("PORTS", $"PrefabRegistry.cs not found at {registryPath}");
            return;
        }

        string text = File.ReadAllText(registryPath);
        int startIdx = text.IndexOf("AttachPortMarkers", StringComparison.Ordinal);
        if (startIdx < 0)
        {
            log.Error("PORTS", "AttachPortMarkers method not found in PrefabRegistry.cs");
            return;
        }

        string section = text.Substring(startIdx);
        var beltInCounts = new Dictionary<string, int>();
        var pipeInCounts = new Dictionary<string, int>();

        string[] lines = section.Split('\n');
        var activeCases = new List<string>();
        bool seenBody = false;

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            Match cm = CaseStructRegex.Match(line);
            if (cm.Success)
            {
                if (seenBody)
                {
                    activeCases.Clear();
                    seenBody = false;
                }
                activeCases.Add(cm.Groups[1].Value);
                continue;
            }

            if (line.StartsWith("break;", StringComparison.Ordinal))
            {
                activeCases.Clear();
                seenBody = false;
                continue;
            }

            Match pm = PortMarkerRegex.Match(line);
            if (pm.Success && activeCases.Count > 0)
            {
                seenBody = true;
                string portName = pm.Groups[1].Value;
                foreach (string sName in activeCases)
                {
                    if (portName.StartsWith("Port_BeltIn", StringComparison.Ordinal))
                    {
                        beltInCounts[sName] = beltInCounts.GetValueOrDefault(sName) + 1;
                    }
                    else if (portName.StartsWith("Port_PipeIn", StringComparison.Ordinal))
                    {
                        pipeInCounts[sName] = pipeInCounts.GetValueOrDefault(sName) + 1;
                    }
                }
            }
        }

        int issues = 0;
        foreach (RecipeDef recipe in RecipeCatalog.All)
        {
            string structName = recipe.Machine.ToString();
            int solidInputs = 0;
            int fluidInputs = 0;
            foreach (RecipeIngredient ing in recipe.Inputs)
            {
                if (ItemCatalog.IsFluid(ing.Item)) fluidInputs++;
                else solidInputs++;
            }

            int haveBeltIn = beltInCounts.GetValueOrDefault(structName);
            int havePipeIn = pipeInCounts.GetValueOrDefault(structName);

            if (solidInputs > 0 && haveBeltIn < solidInputs)
            {
                issues++;
                log.Error("PORTS", $"Machine {structName} has {haveBeltIn} BeltIn port(s), but recipe '{recipe.Id}' needs {solidInputs} distinct solid inputs.");
            }
            if (fluidInputs > 0 && havePipeIn < 1)
            {
                issues++;
                log.Error("PORTS", $"Machine {structName} has {havePipeIn} PipeIn port(s), but recipe '{recipe.Id}' needs fluid input.");
            }
        }

        if (issues == 0)
        {
            log.Pass("PORTS", $"Verified {RecipeCatalog.All.Count} recipes against PrefabRegistry port counts — 0 mismatches.");
        }
    }

    private static void AuditGodotRuntimeLogs(SuiteLogger log, string craftoryDir)
    {
        string logsDir = Path.Combine(craftoryDir, "Logs");
        if (!Directory.Exists(logsDir))
        {
            log.Info("GODOT_LOG", "No craftory/Logs directory found yet.");
            return;
        }

        var godotLogs = Directory.EnumerateFiles(logsDir, "*.log")
            .Where(p => !Path.GetFileName(p).StartsWith("suite_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToList();

        if (godotLogs.Count == 0)
        {
            log.Info("GODOT_LOG", "No Godot runtime .log files found to scan.");
            return;
        }

        string latest = godotLogs[0];
        var errBuckets = new Dictionary<string, int>();
        var wrnBuckets = new Dictionary<string, int>();

        foreach (string rawLine in File.ReadLines(latest))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("SCRIPT ERROR:", StringComparison.OrdinalIgnoreCase))
            {
                string key = line.Length > 140 ? line[..140] : line;
                errBuckets[key] = errBuckets.GetValueOrDefault(key) + 1;
            }
            else if (line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase))
            {
                string key = line.Length > 140 ? line[..140] : line;
                wrnBuckets[key] = wrnBuckets.GetValueOrDefault(key) + 1;
            }
        }

        string fileName = Path.GetFileName(latest);
        foreach (var kvp in errBuckets)
        {
            log.Error("GODOT_LOG", $"{fileName} (x{kvp.Value}): {kvp.Key}");
        }
        foreach (var kvp in wrnBuckets)
        {
            log.Warn("GODOT_LOG", $"{fileName} (x{kvp.Value}): {kvp.Key}");
        }

        if (errBuckets.Count == 0 && wrnBuckets.Count == 0)
        {
            log.Pass("GODOT_LOG", $"Latest Godot log ({fileName}) has 0 ERROR and 0 WARNING lines.");
        }
    }

    private static void AuditSourceHygiene(SuiteLogger log, string craftoryDir)
    {
        string srcDir = Path.Combine(craftoryDir, "src");
        if (!Directory.Exists(srcDir)) return;

        int gdPrintHits = 0;
        foreach (string file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            int idx = 0;
            int fileHits = 0;
            while ((idx = text.IndexOf("GD.Print(", idx, StringComparison.Ordinal)) >= 0)
            {
                fileHits++;
                idx += 9;
            }
            if (fileHits > 0)
            {
                gdPrintHits += fileHits;
                log.Warn("HYGIENE", $"Found {fileHits} GD.Print() call(s) in {Path.GetRelativePath(craftoryDir, file)}");
            }
        }

        if (gdPrintHits == 0)
        {
            log.Pass("HYGIENE", "Source tree clean — 0 stray GD.Print() calls.");
        }
    }
}
