using System;

namespace Craftory.Simulation;

public sealed class SimulationWorld
{
    public const int TicksPerSecond = 20;
    public const double FixedTickDelta = 1.0 / TicksPerSecond;

    private double _accumulator;

    public long CurrentTick { get; private set; }

    public event Action<long>? TickCompleted;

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
        TickCompleted?.Invoke(CurrentTick);
    }
}
