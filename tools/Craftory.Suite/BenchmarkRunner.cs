using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using Craftory.Simulation;

namespace Craftory.Suite;

public static class BenchmarkRunner
{
    private readonly struct BenchSpec
    {
        public readonly string Name;
        public readonly int Warmup;
        public readonly int Iterations;
        public readonly double WarnP95Ms;
        public readonly double ErrP95Ms;
        public readonly double WarnAllocKb;
        public readonly Action Step;

        public BenchSpec(
            string name,
            int warmup,
            int iterations,
            double warnP95Ms,
            double errP95Ms,
            double warnAllocKb,
            Action step)
        {
            Name = name;
            Warmup = warmup;
            Iterations = iterations;
            WarnP95Ms = warnP95Ms;
            ErrP95Ms = errP95Ms;
            WarnAllocKb = warnAllocKb;
            Step = step;
        }
    }

    public static void RunAll(SuiteLogger log)
    {
        log.Banner("CRAFTORY LOGGED BENCHMARK SUITE");

        var worldGen = new InfiniteWorldGenerator(1337);
        int chunkIdx = 0;

        SimulationWorld smallWorld = BuildSyntheticFactory(50, 30, 20, 6, 4);
        SimulationWorld mediumWorld = BuildSyntheticFactory(150, 100, 60, 16, 10);
        SimulationWorld megaWorld = BuildSyntheticFactory(350, 250, 150, 40, 20);
        CraftorySaveData largeSave = BuildLargeSaveData();

        var specs = new[]
        {
            new BenchSpec(
                "Terrain_ChunkGen_16x16",
                warmup: 5,
                iterations: 49,
                warnP95Ms: 8.0,
                errP95Ms: 20.0,
                warnAllocKb: 256.0,
                step: () =>
                {
                    int cx = (chunkIdx % 7) - 3;
                    int cz = ((chunkIdx / 7) % 7) - 3;
                    chunkIdx++;
                    _ = worldGen.GenerateChunk(cx, cz, 16);
                }),
            new BenchSpec(
                "SimWorld_20TPS_Small_50M",
                warmup: 20,
                iterations: 200,
                warnP95Ms: 2.0,
                errP95Ms: 8.0,
                warnAllocKb: 32.0,
                step: () => smallWorld.Advance(SimulationWorld.FixedTickDelta)),
            new BenchSpec(
                "SimWorld_20TPS_Medium_150M",
                warmup: 20,
                iterations: 200,
                warnP95Ms: 6.0,
                errP95Ms: 18.0,
                warnAllocKb: 96.0,
                step: () => mediumWorld.Advance(SimulationWorld.FixedTickDelta)),
            new BenchSpec(
                "SimWorld_20TPS_Mega_350M",
                warmup: 20,
                iterations: 200,
                warnP95Ms: 15.0,
                errP95Ms: 35.0,
                warnAllocKb: 256.0,
                step: () => megaWorld.Advance(SimulationWorld.FixedTickDelta)),
            new BenchSpec(
                "Spline_Build50_Sample2500",
                warmup: 5,
                iterations: 40,
                warnP95Ms: 5.0,
                errP95Ms: 15.0,
                warnAllocKb: 128.0,
                step: () => RunSplineBatch(50, 50)),
            new BenchSpec(
                "SaveData_JsonRoundTrip_Large",
                warmup: 3,
                iterations: 25,
                warnP95Ms: 15.0,
                errP95Ms: 45.0,
                warnAllocKb: 2048.0,
                step: () =>
                {
                    string json = JsonSerializer.Serialize(largeSave);
                    _ = JsonSerializer.Deserialize<CraftorySaveData>(json);
                })
        };

        foreach (BenchSpec spec in specs)
        {
            ExecuteBenchmark(spec, log);
        }
    }

    private static void ExecuteBenchmark(BenchSpec spec, SuiteLogger log)
    {
        for (int i = 0; i < spec.Warmup; i++) spec.Step();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        int gen0Before = GC.CollectionCount(0);
        int gen1Before = GC.CollectionCount(1);
        int gen2Before = GC.CollectionCount(2);
        long allocBefore = GC.GetTotalAllocatedBytes(precise: true);

        double[] samplesMs = new double[spec.Iterations];
        double tickToMs = 1000.0 / Stopwatch.Frequency;

        for (int i = 0; i < spec.Iterations; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            spec.Step();
            long t1 = Stopwatch.GetTimestamp();
            samplesMs[i] = (t1 - t0) * tickToMs;
        }

        long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
        int gen0 = GC.CollectionCount(0) - gen0Before;
        int gen1 = GC.CollectionCount(1) - gen1Before;
        int gen2 = GC.CollectionCount(2) - gen2Before;

        Array.Sort(samplesMs);
        double min = samplesMs[0];
        double max = samplesMs[^1];
        double sum = 0.0;
        for (int i = 0; i < samplesMs.Length; i++) sum += samplesMs[i];
        double avg = sum / samplesMs.Length;
        double p95 = samplesMs[(int)Math.Clamp(Math.Ceiling(samplesMs.Length * 0.95) - 1, 0, samplesMs.Length - 1)];
        double p99 = samplesMs[(int)Math.Clamp(Math.Ceiling(samplesMs.Length * 0.99) - 1, 0, samplesMs.Length - 1)];
        double allocKbPerIter = (allocAfter - allocBefore) / 1024.0 / spec.Iterations;

        string metrics =
            $"{spec.Name,-30} | n={spec.Iterations,3} | avg={avg,6:F3}ms p95={p95,6:F3}ms p99={p99,6:F3}ms max={max,6:F3}ms min={min,6:F3}ms | alloc={allocKbPerIter,6:F1}KB/it | GC={gen0}/{gen1}/{gen2}";

        if (p95 > spec.ErrP95Ms)
        {
            log.Error("BENCH", $"{metrics} [BUDGET EXCEEDED: p95 > {spec.ErrP95Ms:F1}ms]");
        }
        else if (p95 > spec.WarnP95Ms)
        {
            log.Warn("BENCH", $"{metrics} [SLOW: p95 > {spec.WarnP95Ms:F1}ms]");
        }
        else if (allocKbPerIter > spec.WarnAllocKb)
        {
            log.Warn("BENCH", $"{metrics} [HIGH ALLOC: > {spec.WarnAllocKb:F0}KB/it]");
        }
        else if (gen2 > 0)
        {
            log.Warn("BENCH", $"{metrics} [GEN2 GC TRIGGERED]");
        }
        else
        {
            log.Pass("BENCH", metrics);
        }
    }

    private static void RunSplineBatch(int splineCount, int samplesPerSpline)
    {
        float acc = 0.0f;
        for (int i = 0; i < splineCount; i++)
        {
            float dx = 6.0f + (i % 12) * 1.5f;
            float dy = (i % 5 - 2) * 0.6f;
            float dz = 4.0f + (i % 7) * 1.2f;
            var s = CubicHermiteSpline.FromEndpoints(0, 0, 0, 1, 0, 0, dx, dy, dz, 0, 0, 1);
            float step = s.TotalLength / samplesPerSpline;
            for (int k = 0; k < samplesPerSpline; k++)
            {
                SplineSample sample = s.SampleAtDistance(k * step);
                acc += sample.X + sample.Y + sample.Z;
            }
        }
        if (float.IsNaN(acc)) throw new InvalidOperationException("NaN spline sample.");
    }

    private static SimulationWorld BuildSyntheticFactory(
        int machineCount,
        int beltCount,
        int pipeCount,
        int pylonCount,
        int routerCount)
    {
        var world = new SimulationWorld();
        int nextId = 1;

        var miners = new List<FactoryMachine>();
        var boilers = new List<FactoryMachine>();
        var consumers = new List<FactoryMachine>();

        for (int i = 0; i < pylonCount; i++)
        {
            MachineKind k = (i % 4 == 0) ? MachineKind.LaserRelay : MachineKind.PowerPylon;
            float x = (i % 10) * 24.0f;
            float z = (i / 10) * 24.0f;
            var p = new FactoryMachine(nextId++, k, (int)x, (int)z, x, 2.0f, z, 0);
            world.RegisterMachine(p);
        }

        for (int i = 0; i < machineCount; i++)
        {
            float x = (i % 16) * 10.0f;
            float z = (i / 16) * 10.0f;
            int id = nextId++;

            FactoryMachine m;
            int mod = i % 7;
            if (mod == 0)
            {
                m = new FactoryMachine(id, MachineKind.SteamTurbine, (int)x, (int)z, x, 2.0f, z, 0);
                m.SupplyFluid(ItemId.Steam, 1.0f);
                consumers.Add(m);
            }
            else if (mod == 1)
            {
                m = new FactoryMachine(id, MachineKind.WaterBoiler, (int)x, (int)z, x, 2.0f, z, 0);
                for (int c = 0; c < 32; c++) m.TryInsertItem(ItemId.Coal);
                m.SupplyFluid(ItemId.FreshWater, 1.0f);
                boilers.Add(m);
            }
            else if (mod == 2)
            {
                m = new FactoryMachine(id, MachineKind.WaterPump, (int)x, (int)z, x, 1.0f, z, 0, ItemId.None, ItemId.FreshWater);
                m.TriggerManualPump();
                boilers.Add(m);
            }
            else if (mod == 3)
            {
                m = new FactoryMachine(id, MachineKind.ElectricMiner, (int)x, (int)z, x, 2.0f, z, 0, ItemId.Copper);
                miners.Add(m);
            }
            else if (mod == 4)
            {
                m = new FactoryMachine(id, MachineKind.Smelter, (int)x, (int)z, x, 2.0f, z, 0);
                m.SetRecipe("smelt_copper");
                for (int c = 0; c < 24; c++) m.TryInsertItem(ItemId.Copper);
                consumers.Add(m);
            }
            else if (mod == 5)
            {
                m = new FactoryMachine(id, MachineKind.ManualBloomery, (int)x, (int)z, x, 2.0f, z, 0);
                m.SetRecipe("bloom_sponge_ti");
                for (int c = 0; c < 24; c++)
                {
                    m.TryInsertItem(ItemId.Ilmenite);
                    m.TryInsertItem(ItemId.Coal);
                }
                consumers.Add(m);
            }
            else
            {
                m = new FactoryMachine(id, MachineKind.StorageDepot, (int)x, (int)z, x, 2.0f, z, 0);
                consumers.Add(m);
            }

            world.RegisterMachine(m);
            world.Ports.RegisterPort(id, PortType.BeltOut, x + 2, 2.5f, z, 1, 0, 0);
            world.Ports.RegisterPort(id, PortType.BeltIn, x - 2, 2.5f, z, -1, 0, 0);
            world.Ports.RegisterPort(id, PortType.PipeOut, x, 3.5f, z + 2, 0, 0, 1);
            world.Ports.RegisterPort(id, PortType.PipeIn, x, 2.5f, z - 2, 0, 0, -1);
        }

        for (int r = 0; r < routerCount; r++)
        {
            int rid = nextId++;
            world.RegisterRouter(new BeltRouter(rid, r % 2 == 0 ? RouterKind.Splitter : RouterKind.Merger));
            world.Ports.RegisterPort(rid, PortType.BeltIn, r * 4, 2.5f, -10, 0, 0, -1);
            world.Ports.RegisterPort(rid, PortType.BeltOut, r * 4, 2.5f, -8, 0, 0, 1);
        }

        for (int b = 0; b < beltCount; b++)
        {
            int bid = nextId++;
            int srcId = miners.Count > 0 ? miners[b % miners.Count].StructureId : 1;
            int dstId = consumers.Count > 0 ? consumers[b % consumers.Count].StructureId : 2;
            ConnectionPort pA = world.Ports.RegisterPort(srcId, PortType.BeltOut, b * 2, 2.5f, 0, 1, 0, 0);
            ConnectionPort pB = world.Ports.RegisterPort(dstId, PortType.BeltIn, b * 2 + 12, 2.5f, 4, 1, 0, 0);
            var spline = CubicHermiteSpline.FromEndpoints(b * 2, 2.5f, 0, 1, 0, 0, b * 2 + 12, 2.5f, 4, 1, 0, 0);
            var belt = new SplineBelt(bid, spline, pA.PortId, pB.PortId);
            belt.TryInsertAtEntry(ItemId.Copper);
            world.RegisterSplineBelt(belt);
        }

        for (int p = 0; p < pipeCount; p++)
        {
            int pid = nextId++;
            int srcId = boilers.Count > 0 ? boilers[p % boilers.Count].StructureId : 1;
            int dstId = consumers.Count > 0 ? consumers[p % consumers.Count].StructureId : 2;
            ConnectionPort pA = world.Ports.RegisterPort(srcId, PortType.PipeOut, p * 2, 3.0f, 10, 1, 0, 0);
            ConnectionPort pB = world.Ports.RegisterPort(dstId, PortType.PipeIn, p * 2 + 10, 3.0f, 14, 1, 0, 0);
            var spline = CubicHermiteSpline.FromEndpoints(p * 2, 3.0f, 10, 1, 0, 0, p * 2 + 10, 3.0f, 14, 1, 0, 0);
            var pipe = new SplinePipe(pid, spline, pA.PortId, pB.PortId)
            {
                Fluid = p % 2 == 0 ? ItemId.Steam : ItemId.FreshWater,
                FillRatio = 0.75f,
                HeadLiftMeters = 10.0f
            };
            world.RegisterSplinePipe(pipe);
        }

        return world;
    }

    private static CraftorySaveData BuildLargeSaveData()
    {
        var data = new CraftorySaveData { SaveVersion = 1, WorldSeed = 1337, CurrentEra = 3, SandboxUnlockAll = false };
        for (int i = 0; i < 400; i++)
        {
            data.Structures.Add(new SavedStructure { Id = i + 1, Type = "Smelter", X = i * 4, Y = 2, Z = (i % 20) * 4 });
        }
        for (int i = 0; i < 300; i++)
        {
            data.Splines.Add(new SavedSpline
            {
                Id = 1000 + i,
                Type = i % 2 == 0 ? "Belt" : "FluidPipe",
                P0x = i, P0y = 2, P0z = 0,
                P1x = i + 10, P1y = 2, P1z = 5,
                T0x = 4, T1x = 4,
                PipeFluid = "Steam",
                PipeFill = 0.6f
            });
        }
        for (int i = 0; i < 250; i++)
        {
            var m = new SavedMachine { StructureId = i + 1, SelectedRecipeId = "smelt_copper", OutputItem = "CopperIngot", OutputCount = 18, ClockScale = 1.25f };
            m.InputBuffers["Copper"] = 12;
            data.Machines.Add(m);
        }
        for (int i = 0; i < 200; i++) data.DiscoveredChunks.Add($"{i % 20 - 10},{i / 20 - 5}");
        return data;
    }
}
