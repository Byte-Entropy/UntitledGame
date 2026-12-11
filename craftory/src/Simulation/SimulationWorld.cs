using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public sealed class SimulationWorld
{
    public const int TicksPerSecond = 20;
    public const double FixedTickDelta = 1.0 / TicksPerSecond;

    private double _accumulator;
    private readonly List<HazardNode> _hazards = new();

    public long CurrentTick { get; private set; }
    public IReadOnlyList<HazardNode> Hazards => _hazards;

    public event Action<long>? TickCompleted;

    public void AddHazard(HazardNode hazard)
    {
        _hazards.Add(hazard);
    }

    public void ClearHazards()
    {
        _hazards.Clear();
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

        TickCompleted?.Invoke(CurrentTick);
    }
}
