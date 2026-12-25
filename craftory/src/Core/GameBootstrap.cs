using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Craftory.UI;
using Godot;

namespace Craftory.Core;

/*
 * GameBootstrap.cs
 * Top-level scene composition root attached to the Main node in Main.tscn
 * (the game equivalent of Core/Src/main.c).
 * Exposes typed references to every core subsystem so cross-system wiring
 * and boot order can be traced from a single file.
 */
public partial class GameBootstrap : Node3D
{
    public WorldTerrainView? Terrain { get; private set; }
    public PlayerController? Player { get; private set; }
    public SimulationRunner? Simulation { get; private set; }
    public BuildController? Builder { get; private set; }
    public FactoryVisualManager? FactoryVisuals { get; private set; }
    public SaveManager? Saves { get; private set; }
    public InteractionHud? Hud { get; private set; }

    /*
     * Resolves all top-level subsystem nodes once Main.tscn enters the tree.
     * Each subsystem still initializes its own internal state in its _Ready().
     */
    public override void _Ready()
    {
        Terrain = GetNodeOrNull<WorldTerrainView>("WorldTerrain");
        Player = GetNodeOrNull<PlayerController>("Player");
        Simulation = GetNodeOrNull<SimulationRunner>("SimulationRunner");
        Builder = GetNodeOrNull<BuildController>("BuildController");
        FactoryVisuals = GetNodeOrNull<FactoryVisualManager>("FactoryVisualManager");
        Saves = GetNodeOrNull<SaveManager>("SaveManager");
        Hud = GetNodeOrNull<InteractionHud>("InteractionHud");
    }
}
