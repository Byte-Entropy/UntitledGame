using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Craftory.Simulation;

public sealed class SimulationWorld
{
    public const int TicksPerSecond = 20;
    public const double FixedTickDelta = 1.0 / TicksPerSecond;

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

    public void AddHazard(HazardNode hazard) => _hazards.Add(hazard);

    public void RemoveHazard(int id)
    {
        for (int i = _hazards.Count - 1; i >= 0; i--)
        {
            if (_hazards[i].Id == id) _hazards.RemoveAt(i);
        }
    }

    public void ClearHazards() => _hazards.Clear();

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

    public void RegisterMachine(FactoryMachine machine)
    {
        _machines[machine.StructureId] = machine;
        RebuildLists();
    }

    public void UnregisterMachine(int structureId)
    {
        if (_machines.Remove(structureId)) RebuildLists();
    }

    public void RegisterRouter(BeltRouter router) => _routers[router.StructureId] = router;

    public void UnregisterRouter(int structureId) => _routers.Remove(structureId);

    public void RegisterSplineBelt(SplineBelt belt)
    {
        _splineBelts[belt.StructureId] = belt;
        BindPort(belt.FromPortId, belt.StructureId);
        BindPort(belt.ToPortId, belt.StructureId);
        RebuildLists();
    }

    public void UnregisterSplineBelt(int structureId)
    {
        if (_splineBelts.Remove(structureId, out SplineBelt? belt))
        {
            UnbindPort(belt.FromPortId, structureId);
            UnbindPort(belt.ToPortId, structureId);
            RebuildLists();
        }
    }

    public void RegisterSplinePipe(SplinePipe pipe)
    {
        _splinePipes[pipe.StructureId] = pipe;
        BindPort(pipe.PortAId, pipe.StructureId);
        BindPort(pipe.PortBId, pipe.StructureId);
    }

    public void UnregisterSplinePipe(int structureId)
    {
        if (_splinePipes.Remove(structureId, out SplinePipe? pipe))
        {
            UnbindPort(pipe.PortAId, structureId);
            UnbindPort(pipe.PortBId, structureId);
        }
    }

    private void BindPort(int portId, int splineId)
    {
        ConnectionPort? p = Ports.GetPort(portId);
        if (p != null && p.Type != PortType.Pole) p.ConnectedSplineId = splineId;
    }

    private void UnbindPort(int portId, int splineId)
    {
        ConnectionPort? p = Ports.GetPort(portId);
        if (p != null && p.ConnectedSplineId == splineId) p.ConnectedSplineId = -1;
    }

    private void RebuildLists()
    {
        _machineList.Clear();
        _machineList.AddRange(_machines.Values);
        _beltList.Clear();
        _beltList.AddRange(_splineBelts.Values);
    }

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

    private void RunSingleTick()
    {
        CurrentTick++;

        for (int i = 0; i < _hazards.Count; i++)
        {
            _hazards[i].StepTick();
        }

        Power.Step(this);
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            m.IsPowered = Power.IsMachinePowered(m.StructureId) && Power.SatisfactionRatio > 0.25f;
        }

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

        for (int i = _beltList.Count - 1; i >= 0; i--)
        {
            _beltList[i].StepTick(this);
        }

        SplinePipe.StepAll(this);

        TickCompleted?.Invoke(CurrentTick);
    }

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

    private void PushMachineOutputsToConnectedBelts()
    {
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            bool hasProduct = m.OutputCount > 0 && m.OutputItem != ItemId.None;
            bool hasSlag = m.Kind == MachineKind.ManualBloomery && m.SlagCount > 0;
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
}
