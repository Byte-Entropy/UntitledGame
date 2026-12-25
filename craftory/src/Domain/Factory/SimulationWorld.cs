using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Craftory.Simulation;

/*
 * SimulationWorld.cs
 * Root pure-C# factory simulation (zero Godot dependencies).
 * Driven at a fixed 20 TPS by SimulationRunner._PhysicsProcess so distant factories
 * keep running deterministically regardless of framerate or 3D visual culling.
 */
public sealed class SimulationWorld
{
    public const int TicksPerSecond = 20;
    public const double FixedTickDelta = 1.0 / TicksPerSecond;

    #region State & Registries

    private double _accumulator;
    private readonly List<HazardNode> _hazards = new();
    private readonly Dictionary<int, FactoryMachine> _machines = new();
    private readonly Dictionary<int, BeltRouter> _routers = new();
    private readonly Dictionary<int, SplineBelt> _splineBelts = new();
    private readonly Dictionary<int, SplinePipe> _splinePipes = new();
    private readonly List<FactoryMachine> _machineList = new();
    private readonly List<SplineBelt> _beltList = new();

    public PortRegistry Ports { get; } = new();
    public PowerNetwork Power { get; } = new();
    public ProgressionState Progression { get; } = new();
    public long CurrentTick { get; private set; }
    public IReadOnlyList<HazardNode> Hazards => _hazards;
    public IReadOnlyDictionary<int, FactoryMachine> Machines => _machines;
    public IReadOnlyDictionary<int, BeltRouter> Routers => _routers;
    public IReadOnlyDictionary<int, SplineBelt> SplineBelts => _splineBelts;
    public IReadOnlyDictionary<int, SplinePipe> SplinePipes => _splinePipes;

    public event Action<long>? TickCompleted;

    #endregion

    #region Registration (called by BuildController & SaveManager)

    /*
     * Adds a combat HazardNode to the simulation tick list.
     */
    public void AddHazard(HazardNode hazard) => _hazards.Add(hazard);

    /*
     * Removes the HazardNode matching the given ID from the tick list.
     */
    public void RemoveHazard(int id)
    {
        for (int i = _hazards.Count - 1; i >= 0; i--)
        {
            if (_hazards[i].Id == id) _hazards.RemoveAt(i);
        }
    }

    /*
     * Removes all active HazardNodes from the simulation.
     */
    public void ClearHazards() => _hazards.Clear();

    /*
     * Wipes all factory machines, routers, splines, ports, and resets tech progression (used on world load/reset).
     */
    public void ClearAllFactoryState()
    {
        _machines.Clear();
        _routers.Clear();
        _splineBelts.Clear();
        _splinePipes.Clear();
        _machineList.Clear();
        _beltList.Clear();
        Ports.ClearAll();
        Progression.Reset();
    }

    /*
     * Registers a FactoryMachine by StructureId and refreshes the flat tick list.
     */
    public void RegisterMachine(FactoryMachine machine)
    {
        _machines[machine.StructureId] = machine;
        RebuildLists();
    }

    /*
     * Unregisters a FactoryMachine by StructureId and refreshes the flat tick list if removed.
     */
    public void UnregisterMachine(int structureId)
    {
        if (_machines.Remove(structureId)) RebuildLists();
    }

    /*
     * Registers a BeltRouter (splitter/merger) by its owning StructureId.
     */
    public void RegisterRouter(BeltRouter router) => _routers[router.StructureId] = router;

    /*
     * Unregisters a BeltRouter by its owning StructureId.
     */
    public void UnregisterRouter(int structureId) => _routers.Remove(structureId);

    /*
     * Registers a SplineBelt, binds its endpoint ports, and refreshes the flat belt tick list.
     */
    public void RegisterSplineBelt(SplineBelt belt)
    {
        _splineBelts[belt.StructureId] = belt;
        BindPort(belt.FromPortId, belt.StructureId);
        BindPort(belt.ToPortId, belt.StructureId);
        RebuildLists();
    }

    /*
     * Unregisters a SplineBelt, unbinds its endpoint ports, and refreshes the flat belt tick list.
     */
    public void UnregisterSplineBelt(int structureId)
    {
        if (_splineBelts.Remove(structureId, out SplineBelt? belt))
        {
            UnbindPort(belt.FromPortId, structureId);
            UnbindPort(belt.ToPortId, structureId);
            RebuildLists();
        }
    }

    /*
     * Registers a SplinePipe and binds both of its endpoint ports.
     */
    public void RegisterSplinePipe(SplinePipe pipe)
    {
        _splinePipes[pipe.StructureId] = pipe;
        BindPort(pipe.PortAId, pipe.StructureId);
        BindPort(pipe.PortBId, pipe.StructureId);
    }

    /*
     * Unregisters a SplinePipe and unbinds both of its endpoint ports.
     */
    public void UnregisterSplinePipe(int structureId)
    {
        if (_splinePipes.Remove(structureId, out SplinePipe? pipe))
        {
            UnbindPort(pipe.PortAId, structureId);
            UnbindPort(pipe.PortBId, structureId);
        }
    }

    /*
     * Marks a non-pole ConnectionPort as occupied by splineId.
     */
    private void BindPort(int portId, int splineId)
    {
        ConnectionPort? p = Ports.GetPort(portId);
        if (p != null && p.Type != PortType.Pole) p.ConnectedSplineId = splineId;
    }

    /*
     * Clears a ConnectionPort's spline link if it currently points to splineId.
     */
    private void UnbindPort(int portId, int splineId)
    {
        ConnectionPort? p = Ports.GetPort(portId);
        if (p != null && p.ConnectedSplineId == splineId) p.ConnectedSplineId = -1;
    }

    /*
     * Synchronizes flat iteration lists from dictionaries to avoid enumerator allocations during 20 TPS ticks.
     */
    private void RebuildLists()
    {
        _machineList.Clear();
        _machineList.AddRange(_machines.Values);
        _beltList.Clear();
        _beltList.AddRange(_splineBelts.Values);
    }

    #endregion

    #region Logistics Delivery & Fixed-Timestep Tick Loop

    /*
     * Called by SplineBelt when an item reaches the end of a belt segment.
     * Routes the item into a chained belt (via pole), a BeltRouter (splitter/merger),
     * or a FactoryMachine input buffer.
     */
    public bool TryDeliverFromPort(int toPortId, int sourceSplineId, ItemId item)
    {
        ConnectionPort? port = Ports.GetPort(toPortId);
        if (port == null) return false;

        if (port.Type == PortType.Pole)
        {
            foreach (SplineBelt next in _beltList)
            {
                if (next.StructureId != sourceSplineId && next.FromPortId == toPortId)
                {
                    return next.TryInsertAtEntry(item);
                }
            }
            return false;
        }

        if (_routers.TryGetValue(port.OwnerStructureId, out BeltRouter? router))
        {
            return router.TryRouteItem(item, this);
        }

        if (_machines.TryGetValue(port.OwnerStructureId, out FactoryMachine? machine))
        {
            return machine.TryInsertItem(item);
        }

        return false;
    }

    /*
     * Accumulates elapsed frame time and executes fixed 20 TPS simulation ticks
     * (clamped at 0.25s per call to prevent spiral-of-death on frame stalls).
     */
    public int Advance(double deltaSeconds)
    {
        if (deltaSeconds <= 0.0) return 0;

        _accumulator += Math.Min(deltaSeconds, 0.25);
        int ticksRun = 0;

        while (_accumulator >= FixedTickDelta)
        {
            _accumulator -= FixedTickDelta;
            RunSingleTick();
            ticksRun++;
        }

        return ticksRun;
    }

    /*
     * Executes one deterministic 20 TPS simulation tick in strict dependency order:
     *   1. Hazard nodes (pulse timers / telegraph windows)
     *   2. PowerNetwork BFS (recompute MW generation, demand, and satisfaction)
     *   3. FactoryMachines (parallelized when >= 16 machines)
     *   4. PortalGates (instant item transfer between paired powered gates)
     *   5. Push machine outputs & bloomery slag onto connected outgoing belts
     *   6. SplineBelts (back-to-front so backpressure stalls cleanly)
     *   7. SplinePipes (fluid pressure & head-lift equalization)
     */
    private void RunSingleTick()
    {
        CurrentTick++;

        for (int i = 0; i < _hazards.Count; i++)
        {
            _hazards[i].StepTick();
        }

        // Step 2: Recompute electrical grid connectivity and brownout threshold (>25% satisfaction required).
        Power.Step(this);
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            m.IsPowered = Power.IsMachinePowered(m.StructureId) && Power.SatisfactionRatio > 0.25f;
        }

        // Step 3: Tick machines in parallel once count >= 16 to amortize thread-pool overhead.
        if (_machineList.Count >= 16)
        {
            Parallel.For(0, _machineList.Count, i => _machineList[i].StepTick());
        }
        else
        {
            for (int i = 0; i < _machineList.Count; i++)
            {
                _machineList[i].StepTick();
            }
        }

        StepPortalGates();
        PushMachineOutputsToConnectedBelts();

        // Step 6: Step belts in reverse order so downstream clears before upstream advances.
        for (int i = _beltList.Count - 1; i >= 0; i--)
        {
            _beltList[i].StepTick(this);
        }

        SplinePipe.StepAll(this);

        TickCompleted?.Invoke(CurrentTick);
    }

    /*
     * Auto-pairs unlinked PortalGate structures and teleports one buffered item per tick
     * between powered gates when the destination output buffer has space.
     */
    private void StepPortalGates()
    {
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine src = _machineList[i];
            if (src.Kind != MachineKind.PortalGate || !src.IsPowered || src.InputCount <= 0) continue;

            FactoryMachine? target = src.LinkedPortalId > 0 ? _machines.GetValueOrDefault(src.LinkedPortalId) : null;
            if (target == null || target.Kind != MachineKind.PortalGate)
            {
                for (int j = 0; j < _machineList.Count; j++)
                {
                    FactoryMachine cand = _machineList[j];
                    if (cand.StructureId != src.StructureId && cand.Kind == MachineKind.PortalGate)
                    {
                        src.LinkedPortalId = cand.StructureId;
                        cand.LinkedPortalId = src.StructureId;
                        target = cand;
                        break;
                    }
                }
            }

            if (target != null && target.IsPowered && target.OutputCount < FactoryMachine.MaxBuffer)
            {
                ItemId item = src.TryConsumePortalInput();
                if (item != ItemId.None)
                {
                    target.TryReceivePortalItem(item);
                }
            }
        }
    }

    /*
     * Pushes ready machine outputs (port index 0) and bloomery slag byproduct (port index 1)
     * onto connected outgoing spline belts whenever entry spacing permits.
     */
    private void PushMachineOutputsToConnectedBelts()
    {
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            bool hasProduct = m.OutputCount > 0 && m.OutputItem != ItemId.None;
            bool hasSlag = m.Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor && m.SlagCount > 0;
            if (!hasProduct && !hasSlag) continue;

            int outIdx = 0;
            IReadOnlyList<ConnectionPort> ownerPorts = Ports.GetPortsForOwner(m.StructureId);
            for (int p = 0; p < ownerPorts.Count; p++)
            {
                ConnectionPort port = ownerPorts[p];
                if (port.Type != PortType.BeltOut) continue;
                int curIdx = outIdx++;
                if (port.ConnectedSplineId > 0 && _splineBelts.TryGetValue(port.ConnectedSplineId, out SplineBelt? belt) && belt.CanAcceptAtEntry())
                {
                    if (curIdx == 0 && hasProduct)
                    {
                        ItemId item = m.TryPullOutput();
                        if (item != ItemId.None) belt.TryInsertAtEntry(item);
                    }
                    else if (curIdx == 1 && hasSlag)
                    {
                        if (m.TryPullSlag()) belt.TryInsertAtEntry(ItemId.Slag);
                    }
                }
            }
        }
    }

    #endregion
}
