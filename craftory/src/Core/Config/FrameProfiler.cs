using System;
using System.Diagnostics;

namespace Craftory.Simulation;

/*
 * Lightweight per-frame timing tracker for core subsystems (terrain, factory visuals, sim tick, wildlife).
 * Detects frame spikes (>22 ms) and attributes them to the dominant subsystem or .NET GC.
 */
public static class FrameProfiler
{
    public static double TerrainMs { get; private set; }
    public static double FactoryVisMs { get; private set; }
    public static double SimTickMs { get; private set; }
    public static double WildlifeMs { get; private set; }

    public static double PeakFrameMs { get; private set; }
    public static string LastSpikeSource { get; private set; } = "NONE";
    private static int _lastGc0;
    private static int _lastGc1;
    private static int _lastGc2;
    public static bool GcFiredThisFrame { get; private set; }

    /*
     * Captures a high-resolution Stopwatch timestamp to begin timing a subsystem block.
     */
    public static long Begin() => Stopwatch.GetTimestamp();

    /*
     * Converts a Stopwatch start timestamp into elapsed milliseconds.
     */
    private static double ElapsedMs(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

    /*
     * Records elapsed milliseconds spent in terrain/chunk processing for the current frame.
     */
    public static void EndTerrain(long start) => TerrainMs = ElapsedMs(start);

    /*
     * Records elapsed milliseconds spent updating factory visuals for the current frame.
     */
    public static void EndFactoryVis(long start) => FactoryVisMs = ElapsedMs(start);

    /*
     * Records elapsed milliseconds spent stepping the deterministic simulation tick.
     */
    public static void EndSimTick(long start) => SimTickMs = ElapsedMs(start);

    /*
     * Records elapsed milliseconds spent updating wildlife AI and rendering.
     */
    public static void EndWildlife(long start) => WildlifeMs = ElapsedMs(start);

    /*
     * Finalizes frame telemetry, detects GC collections, and classifies any frame spike over 22 ms.
     */
    public static void RecordFrame(double frameMs)
    {
        int g0 = GC.CollectionCount(0);
        int g1 = GC.CollectionCount(1);
        int g2 = GC.CollectionCount(2);
        GcFiredThisFrame = g0 != _lastGc0 || g1 != _lastGc1 || g2 != _lastGc2;
        _lastGc0 = g0;
        _lastGc1 = g1;
        _lastGc2 = g2;

        // Flag frames exceeding ~45 FPS budget (22 ms) and attribute to the slowest subsystem or GC/sync.
        if (frameMs > 22.0)
        {
            PeakFrameMs = frameMs;
            double maxSub = TerrainMs;
            string who = "TERRAIN/CHUNK";
            if (FactoryVisMs > maxSub) { maxSub = FactoryVisMs; who = "FACTORY_VIS"; }
            if (SimTickMs > maxSub) { maxSub = SimTickMs; who = "SIM_TICK"; }
            if (WildlifeMs > maxSub) { maxSub = WildlifeMs; who = "WILDLIFE"; }
            if (GcFiredThisFrame && maxSub < 6.0) who = "DOTNET_GC";
            else if (maxSub < 3.0) who = "GPU/ENGINE_SYNC";
            LastSpikeSource = $"{who} ({frameMs:F1}ms)";
        }
    }
}
