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
    private readonly Dictionary<int, BeltSegment> _belts = new();
    private readonly Dictionary<int, PipeSegment> _pipes = new();
    private readonly List<FactoryMachine> _machineList = new();
    private readonly List<BeltSegment> _beltList = new();

    public long CurrentTick { get; private set; }
    public IReadOnlyList<HazardNode> Hazards => _hazards;
    public IReadOnlyDictionary<int, FactoryMachine> Machines => _machines;
    public IReadOnlyDictionary<int, BeltSegment> Belts => _belts;
    public IReadOnlyDictionary<int, PipeSegment> Pipes => _pipes;

    public event Action<long>? TickCompleted;

    public void AddHazard(HazardNode hazard) => _hazards.Add(hazard);

    public void ClearHazards() => _hazards.Clear();

    public void RegisterMachine(FactoryMachine machine)
    {
        _machines[machine.StructureId] = machine;
        RebuildTopology();
    }

    public void UnregisterMachine(int structureId)
    {
        if (_machines.Remove(structureId))
        {
            RebuildTopology();
        }
    }

    public void RegisterBelt(BeltSegment belt)
    {
        _belts[belt.StructureId] = belt;
        RebuildTopology();
    }

    public void UnregisterBelt(int structureId)
    {
        if (_belts.Remove(structureId))
        {
            RebuildTopology();
        }
    }

    public void RegisterPipe(PipeSegment pipe)
    {
        _pipes[pipe.StructureId] = pipe;
    }

    public void UnregisterPipe(int structureId)
    {
        _pipes.Remove(structureId);
    }

    public void RebuildTopology()
    {
        _machineList.Clear();
        _machineList.AddRange(_machines.Values);

        _beltList.Clear();
        _beltList.AddRange(_belts.Values);

        var beltByCell = new Dictionary<(int, int), BeltSegment>();
        foreach (BeltSegment b in _beltList)
        {
            beltByCell[(b.GridX, b.GridZ)] = b;
            b.NextBeltId = -1;
            b.TargetMachineId = -1;
        }

        var machineByCell = new Dictionary<(int, int), FactoryMachine>();
        foreach (FactoryMachine m in _machineList)
        {
            machineByCell[(m.GridX, m.GridZ)] = m;
        }

        foreach (BeltSegment b in _beltList)
        {
            var (dx, dz) = b.GetOutOffset();
            var targetCell = (b.GridX + dx, b.GridZ + dz);
            if (beltByCell.TryGetValue(targetCell, out BeltSegment? nextBelt))
            {
                b.NextBeltId = nextBelt.StructureId;
            }
            else if (machineByCell.TryGetValue(targetCell, out FactoryMachine? targetMachine))
            {
                b.TargetMachineId = targetMachine.StructureId;
            }
        }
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

        PushMachineOutputsToBelts();

        for (int i = _beltList.Count - 1; i >= 0; i--)
        {
            _beltList[i].StepTick(_belts, _machines);
        }

        PipeSegment.StepAllPipes(_pipes, _machines);

        TickCompleted?.Invoke(CurrentTick);
    }

    private void PushMachineOutputsToBelts()
    {
        for (int i = 0; i < _machineList.Count; i++)
        {
            FactoryMachine m = _machineList[i];
            if (m.OutputCount <= 0 || m.OutputItem == ItemId.None) continue;

            for (int bIdx = 0; bIdx < _beltList.Count; bIdx++)
            {
                BeltSegment b = _beltList[bIdx];
                int dist = Math.Abs(b.GridX - m.GridX) + Math.Abs(b.GridZ - m.GridZ);
                if (dist == 1 && b.TargetMachineId != m.StructureId && b.CanAcceptAtEntry())
                {
                    ItemId item = m.TryPullOutput();
                    if (item != ItemId.None)
                    {
                        b.TryInsertAtEntry(item);
                    }
                    break;
                }
            }
        }
    }
}
