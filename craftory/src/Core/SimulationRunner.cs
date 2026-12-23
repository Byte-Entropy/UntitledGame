using Godot;

namespace Craftory.Simulation;

/*
 * Godot Node bridge that owns the pure-C# SimulationWorld and drives it from _PhysicsProcess.
 */
public partial class SimulationRunner : Node
{
    public SimulationWorld World { get; } = new();

    /*
     * Advances the fixed-timestep simulation world each physics frame and records timing in FrameProfiler.
     */
    public override void _PhysicsProcess(double delta)
    {
        long t0 = FrameProfiler.Begin();
        World.Advance(delta);
        FrameProfiler.EndSimTick(t0);
    }
}
