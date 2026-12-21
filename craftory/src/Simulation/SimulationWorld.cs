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
    public long CurrentTick { get; private set; }
    public IReadOnlyList<HazardNode> Hazards => _hazards;
    public IReadOnlyDictionary<int, FactoryMachine> Machines => _machines;
    public IReadOnlyDictionary<int, BeltRouter> Routers => _routers;
    public IReadOnlyDictionary<int, SplineBelt> SplineBelts => _splineBelts;
    public IReadOnlyDictionary<int, SplinePipe> SplinePipes => _splinePipes;

    public event Action<long>? TickCompleted;

    public void AddHazard(HazardNode hazard) => _hazards.Add(hazard);

    public void ClearHazards() => _hazards.Clear();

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

        PushMachineOutputsToConnectedBelts();

        for (int i = _beltList.Count - 1; i >= 0; i--)
        {
            _beltList[i].StepTick(this);
        }

        SplinePipe.StepAll(this);

        TickCompleted?.Invoke(CurrentTick);
    }

    private void PushMachineOutputsToConnectedBelts()
    {
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            if (m.OutputCount <= 0 || m.OutputItem == ItemId.None) continue;

            foreach (ConnectionPort port in Ports.AllPorts.Values)
            {
                if (port.OwnerStructureId != m.StructureId || port.Type != PortType.BeltOut) continue;
                if (port.ConnectedSplineId > 0 && _splineBelts.TryGetValue(port.ConnectedSplineId, out SplineBelt? belt))
                {
                    if (belt.CanAcceptAtEntry())
                    {
                        ItemId item = m.TryPullOutput();
                        if (item != ItemId.None) belt.TryInsertAtEntry(item);
                    }
                    break;
                }
            }
        }
    }
}
