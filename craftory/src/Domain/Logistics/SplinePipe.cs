using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Fluid conduit segment connecting two ports along a CubicHermiteSpline.
 * Simulates fluid type, fill ratio (0..1), flow rate (m³/min), and elevation head lift (meters).
 */
public sealed class SplinePipe
{
    public const float MaxHeadLiftMeters = 14.0f;
    public const float MaxFlowRatePerMin = 300.0f;

    public int StructureId { get; }
    public CubicHermiteSpline Spline { get; }
    public int PortAId { get; }
    public int PortBId { get; }

    public ItemId Fluid { get; set; } = ItemId.None;
    public float FillRatio { get; set; }
    public float FlowRatePerMin { get; set; }
    public float HeadLiftMeters { get; set; }

    /*
     * Creates a fluid pipe bound to a structure ID, Hermite curve, and two endpoint port IDs.
     */
    public SplinePipe(int structureId, CubicHermiteSpline spline, int portAId, int portBId)
    {
        StructureId = structureId;
        Spline = spline;
        PortAId = portAId;
        PortBId = portBId;
    }

    public float MidY => (Spline.P0y + Spline.P1y) * 0.5f;

    /*
     * Empties this pipe segment, resetting fluid type, fill, flow rate, and head lift to zero.
     */
    public void Flush()
    {
        Fluid = ItemId.None;
        FillRatio = 0.0f;
        FlowRatePerMin = 0.0f;
        HeadLiftMeters = 0.0f;
    }

    [ThreadStatic]
    private static Dictionary<int, List<SplinePipe>>? _pipesByOwnerScratch;
    [ThreadStatic]
    private static Stack<List<SplinePipe>>? _pipeListPool;

    /*
     * Advances all fluid pipes in the world for one simulation tick in four ordered phases:
     *   1. Decay head lift/flow and clear trace fluid
     *   2. Inject fluid/pressure from machine PipeOut ports (pumps, towers, valves, reactors, boilers)
     *   3. Equalize fill and head lift across pipes sharing junction/pole structures
     *   4. Deliver fluid into machine PipeIn ports
     */
    public static void StepAll(SimulationWorld world)
    {
        if (world.SplinePipes.Count == 0) return;

        // Phase 1: Passive decay of head lift and flow rate; clear near-empty pipes so fluids can switch cleanly.
        foreach (SplinePipe p in world.SplinePipes.Values)
        {
            p.HeadLiftMeters = Math.Max(0.0f, p.HeadLiftMeters - 0.14f);
            p.FlowRatePerMin *= 0.90f;
            if (p.FillRatio <= 0.005f)
            {
                p.FillRatio = 0.0f;
                p.Fluid = ItemId.None;
            }
        }

        // Phase 2: Pressurize and fill pipes directly connected to producer/valve PipeOut ports.
        IReadOnlyList<ConnectionPort> pipeOutPorts = world.Ports.PipeOutPorts;
        for (int idx = 0; idx < pipeOutPorts.Count; idx++)
        {
            ConnectionPort port = pipeOutPorts[idx];
            if (port.ConnectedSplineId <= 0) continue;
            if (!world.SplinePipes.TryGetValue(port.ConnectedSplineId, out SplinePipe? pipe)) continue;
            if (!world.Machines.TryGetValue(port.OwnerStructureId, out FactoryMachine? m)) continue;

            if (m.Kind == MachineKind.WaterPump)
            {
                if (m.State == MachineState.Working && (pipe.Fluid == ItemId.None || pipe.Fluid == m.FluidOutput))
                {
                    pipe.HeadLiftMeters = Math.Max(pipe.HeadLiftMeters, MaxHeadLiftMeters);
                }
                if (pipe.FillRatio < 0.98f && m.FluidStorageLevel > 0.01f && m.TryDrawStoredFluid(0.04f, out ItemId pumped))
                {
                    if (pipe.Fluid == ItemId.None || pipe.Fluid == pumped)
                    {
                        pipe.Fluid = pumped;
                        pipe.FillRatio = Math.Min(1.0f, pipe.FillRatio + 0.14f);
                        pipe.HeadLiftMeters = MaxHeadLiftMeters;
                        pipe.FlowRatePerMin = MaxFlowRatePerMin;
                    }
                }
            }
            else if (m.Kind == MachineKind.WaterTower)
            {
                if (m.FluidStorageLevel > 0.005f && (pipe.Fluid == ItemId.None || pipe.Fluid == m.StoredFluid))
                {
                    pipe.HeadLiftMeters = Math.Max(pipe.HeadLiftMeters, 12.0f);
                }
                if (pipe.FillRatio < 0.96f && m.FluidStorageLevel > 0.005f && m.TryDrawStoredFluid(0.004f, out ItemId stored))
                {
                    if (pipe.Fluid == ItemId.None || pipe.Fluid == stored)
                    {
                        pipe.Fluid = stored;
                        pipe.FillRatio = Math.Min(1.0f, pipe.FillRatio + 0.08f);
                        pipe.HeadLiftMeters = 12.0f;
                        pipe.FlowRatePerMin = MaxFlowRatePerMin * 0.75f;
                    }
                }
            }
            else if (m.Kind == MachineKind.PipeValve)
            {
                if (m.ValveOpen && m.FluidInputLevel > 0.01f && m.FluidInputItem != ItemId.None)
                {
                    float rateScale = Math.Clamp(m.ClockScale, 0.25f, 1.0f);
                    if (pipe.Fluid == ItemId.None || pipe.Fluid == m.FluidInputItem)
                    {
                        pipe.HeadLiftMeters = Math.Max(pipe.HeadLiftMeters, 12.0f * rateScale);
                    }
                    if (pipe.FillRatio < 0.98f && m.TryDrawValveFluid(0.06f * rateScale, out ItemId vFluid))
                    {
                        if (pipe.Fluid == ItemId.None || pipe.Fluid == vFluid)
                        {
                            pipe.Fluid = vFluid;
                            pipe.FillRatio = Math.Min(1.0f, pipe.FillRatio + 0.14f * rateScale);
                            pipe.HeadLiftMeters = Math.Max(pipe.HeadLiftMeters, 12.0f * rateScale);
                            pipe.FlowRatePerMin = MaxFlowRatePerMin * rateScale;
                        }
                    }
                }
            }
            else if (m.Kind is MachineKind.ChemicalReactor or MachineKind.Pumpjack or MachineKind.CrackingTower)
            {
                if (pipe.FillRatio < 0.96f && m.FluidStorageLevel > 0.01f && m.TryDrawStoredFluid(0.03f, out ItemId chemFluid))
                {
                    if (pipe.Fluid == ItemId.None || pipe.Fluid == chemFluid)
                    {
                        pipe.Fluid = chemFluid;
                        pipe.FillRatio = Math.Min(1.0f, pipe.FillRatio + 0.10f);
                        pipe.HeadLiftMeters = 10.0f;
                        pipe.FlowRatePerMin = MaxFlowRatePerMin * 0.75f;
                    }
                }
            }
            else if (m.HasChimney && m.State == MachineState.Working)
            {
                float pressure = m.Kind == MachineKind.WaterBoiler ? Math.Max(0.35f, m.BoilerPressure) : 0.75f;
                if (pipe.Fluid == ItemId.None || pipe.Fluid == ItemId.Steam)
                {
                    pipe.HeadLiftMeters = Math.Max(pipe.HeadLiftMeters, MaxHeadLiftMeters * pressure);
                }
                if (pipe.FillRatio < 0.98f && (pipe.Fluid == ItemId.None || pipe.Fluid == ItemId.Steam))
                {
                    pipe.Fluid = ItemId.Steam;
                    pipe.FillRatio = Math.Min(1.0f, pipe.FillRatio + 0.14f);
                    pipe.HeadLiftMeters = MaxHeadLiftMeters * pressure;
                    pipe.FlowRatePerMin = MaxFlowRatePerMin * pressure;
                }
            }
        }

        // Phase 3: Group pipes by shared junction/pole owners using pooled thread-local lists to avoid GC churn.
        Dictionary<int, List<SplinePipe>> pipesByOwner = _pipesByOwnerScratch ??= new Dictionary<int, List<SplinePipe>>(32);
        Stack<List<SplinePipe>> listPool = _pipeListPool ??= new Stack<List<SplinePipe>>(32);
        foreach (List<SplinePipe> list in pipesByOwner.Values)
        {
            list.Clear();
            listPool.Push(list);
        }
        pipesByOwner.Clear();

        foreach (SplinePipe pipe in world.SplinePipes.Values)
        {
            AddPipeToPortOwner(world.Ports, pipe.PortAId, pipe, pipesByOwner, listPool);
            AddPipeToPortOwner(world.Ports, pipe.PortBId, pipe, pipesByOwner, listPool);
        }

        foreach (var group in pipesByOwner.Values)
        {
            if (group.Count < 2) continue;

            for (int i = 0; i < group.Count; i++)
            {
                SplinePipe a = group[i];
                if (a.Fluid == ItemId.None || a.FillRatio <= 0.01f) continue;

                for (int j = 0; j < group.Count; j++)
                {
                    if (i == j) continue;
                    SplinePipe b = group[j];
                    if (b.Fluid != ItemId.None && b.Fluid != a.Fluid) continue;

                    // Enforce head lift when pushing uphill: block transfer if elevation rise exceeds available head.
                    float heightDelta = b.MidY - a.MidY;
                    float availHead = a.HeadLiftMeters - Math.Max(0.0f, heightDelta);
                    if (availHead <= 0.1f && heightDelta > 0.25f) continue;

                    // Equalize fill ratio proportionally (35% of delta) and propagate remaining head lift.
                    float diff = a.FillRatio - b.FillRatio;
                    if (diff > 0.02f)
                    {
                        float transfer = diff * 0.35f;
                        a.FillRatio -= transfer;
                        b.FillRatio += transfer;
                        b.Fluid = a.Fluid;
                        b.HeadLiftMeters = Math.Max(b.HeadLiftMeters, Math.Max(0.0f, availHead - 0.12f));
                        float flow = transfer * MaxFlowRatePerMin * 2.5f;
                        a.FlowRatePerMin = Math.Min(MaxFlowRatePerMin, Math.Max(a.FlowRatePerMin, flow));
                        b.FlowRatePerMin = Math.Min(MaxFlowRatePerMin, Math.Max(b.FlowRatePerMin, flow));
                    }
                }
            }
        }

        // Phase 4: Feed pressurized pipe fluid into consumer machines connected via PipeIn ports.
        IReadOnlyList<ConnectionPort> pipeInPorts = world.Ports.PipeInPorts;
        for (int idx = 0; idx < pipeInPorts.Count; idx++)
        {
            ConnectionPort port = pipeInPorts[idx];
            if (port.ConnectedSplineId <= 0) continue;
            if (!world.SplinePipes.TryGetValue(port.ConnectedSplineId, out SplinePipe? pipe)) continue;
            if (pipe.Fluid == ItemId.None || pipe.FillRatio <= 0.03f) continue;

            if (world.Machines.TryGetValue(port.OwnerStructureId, out FactoryMachine? consumer))
            {
                if (!consumer.AcceptsFluidInput(pipe.Fluid)) continue;
                float take = consumer.Kind == MachineKind.WaterTower
                    ? Math.Min(pipe.FillRatio, 0.12f)
                    : Math.Min(pipe.FillRatio, 0.06f);
                if (consumer.SupplyFluid(pipe.Fluid, take))
                {
                    pipe.FillRatio = Math.Max(0.0f, pipe.FillRatio - take * 0.45f);
                }
            }
        }
    }

    /*
     * Indexes a pipe under its endpoint port's owning junction/pole structure for equalization.
     * Skips directional machine PipeIn/PipeOut ports so fluids do not bypass machine internals.
     */
    private static void AddPipeToPortOwner(
        PortRegistry registry,
        int portId,
        SplinePipe pipe,
        Dictionary<int, List<SplinePipe>> map,
        Stack<List<SplinePipe>> pool)
    {
        ConnectionPort? port = registry.GetPort(portId);
        if (port == null) return;
        if (port.Type == PortType.PipeIn || port.Type == PortType.PipeOut) return;

        if (!map.TryGetValue(port.OwnerStructureId, out var list))
        {
            list = pool.Count > 0 ? pool.Pop() : new List<SplinePipe>(4);
            map[port.OwnerStructureId] = list;
        }
        if (!list.Contains(pipe)) list.Add(pipe);
    }
}
