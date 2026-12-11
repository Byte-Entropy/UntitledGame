using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public sealed class PipeSegment
{
    public const float MaxHeadLiftMeters = 12.0f;
    public const float MaxFlowRatePerMin = 300.0f;

    public int StructureId { get; }
    public int GridX { get; }
    public int GridZ { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public int YawSteps { get; }
    public int PipeTurn { get; }

    public ItemId Fluid { get; set; } = ItemId.None;
    public float FillRatio { get; set; }
    public float FlowRatePerMin { get; set; }
    public float HeadLiftMeters { get; set; }

    public PipeSegment(
        int structureId,
        int gridX,
        int gridZ,
        float worldX,
        float worldY,
        float worldZ,
        int yawSteps,
        int pipeTurn)
    {
        StructureId = structureId;
        GridX = gridX;
        GridZ = gridZ;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        YawSteps = ((yawSteps % 4) + 4) % 4;
        PipeTurn = pipeTurn;
    }

    public static void StepAllPipes(
        Dictionary<int, PipeSegment> pipes,
        Dictionary<int, FactoryMachine> machines)
    {
        if (pipes.Count == 0) return;

        foreach (PipeSegment p in pipes.Values)
        {
            p.HeadLiftMeters = Math.Max(0.0f, p.HeadLiftMeters - 0.15f);
            p.FlowRatePerMin = Math.Max(0.0f, p.FlowRatePerMin * 0.92f);
        }

        foreach (FactoryMachine m in machines.Values)
        {
            if (m.Kind != MachineKind.WaterBoiler || m.State != MachineState.Working || m.FluidOutput == ItemId.None)
            {
                continue;
            }

            foreach (PipeSegment p in pipes.Values)
            {
                int dist = Math.Abs(p.GridX - m.GridX) + Math.Abs(p.GridZ - m.GridZ);
                if (dist <= 2)
                {
                    p.Fluid = m.FluidOutput;
                    p.FillRatio = Math.Min(1.0f, p.FillRatio + 0.12f);
                    p.HeadLiftMeters = MaxHeadLiftMeters * Math.Max(0.25f, m.BoilerPressure);
                    p.FlowRatePerMin = MaxFlowRatePerMin * Math.Max(0.25f, m.BoilerPressure);
                }
            }
        }

        var list = new List<PipeSegment>(pipes.Values);
        for (int i = 0; i < list.Count; i++)
        {
            PipeSegment a = list[i];
            if (a.Fluid == ItemId.None || a.FillRatio <= 0.01f) continue;

            for (int j = 0; j < list.Count; j++)
            {
                if (i == j) continue;
                PipeSegment b = list[j];
                int dist = Math.Abs(a.GridX - b.GridX) + Math.Abs(a.GridZ - b.GridZ);
                if (dist != 1) continue;

                float heightDelta = b.WorldY - a.WorldY;
                float availableHead = a.HeadLiftMeters - Math.Max(0.0f, heightDelta);
                if (availableHead <= 0.1f && heightDelta > 0.25f) continue;

                if (b.Fluid == ItemId.None || b.Fluid == a.Fluid)
                {
                    float diff = a.FillRatio - b.FillRatio;
                    if (diff > 0.02f)
                    {
                        float transfer = diff * 0.35f;
                        a.FillRatio -= transfer;
                        b.FillRatio += transfer;
                        b.Fluid = a.Fluid;
                        b.HeadLiftMeters = Math.Max(b.HeadLiftMeters, Math.Max(0.0f, availableHead - 0.15f));
                        float flow = transfer * MaxFlowRatePerMin * 2.5f;
                        a.FlowRatePerMin = Math.Min(MaxFlowRatePerMin, Math.Max(a.FlowRatePerMin, flow));
                        b.FlowRatePerMin = Math.Min(MaxFlowRatePerMin, Math.Max(b.FlowRatePerMin, flow));
                    }
                }
            }
        }
    }
}
