using Godot;

namespace Craftory.Simulation;

public partial class SimulationRunner : Node
{
    public SimulationWorld World { get; } = new();

    public override void _PhysicsProcess(double delta)
    {
        World.Advance(delta);
    }
}
