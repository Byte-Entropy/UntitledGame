namespace Craftory.Simulation;

/*
 * Master enum of all buildable structures: architectural blocks, logistics splines/routers, and machines.
 * Values >= ManualBloomery (10) represent FactoryMachine structures.
 */
public enum StructureType : byte
{
    Floor = 0,
    Belt = 1,
    Wall = 2,
    Roof = 3,
    Stairs = 4,
    FluidPipe = 5,
    Splitter = 6,
    Merger = 7,
    PipeJunction = 8,
    SupportPole = 9,
    ManualBloomery = 10,
    WaterBoiler = 11,
    SteamMiner = 12,
    ElectricMiner = 13,
    LaserOpticMiner = 14,
    Smelter = 15,
    ChemicalReactor = 16,
    PcbAssembler = 17,
    SteamTurbine = 18,
    PowerPylon = 19,
    LaserRelay = 20,
    PortalGate = 21,
    WaterPump = 22,
    WaterTower = 23,
    StorageDepot = 24,
    SlagSink = 25,
    PipeValve = 26,
    ConcreteMixer = 27,
    Pumpjack = 28,
    CrackingTower = 29,
    FlareStack = 30
}

/*
 * Placement snapping/dragging modes supported by the player build tool.
 */
public enum BuildMode : byte
{
    Single = 0,
    AutoConnect = 1,
    Vertical = 2,
    Horizontal = 3,
    Grid = 4
}

/*
 * Simulation record of a placed structure on the world grid (ID, type, cell, height, and orientation).
 */
public sealed class PlacedStructure
{
    public int Id { get; }
    public StructureType Type { get; }
    public int GridX { get; }
    public int GridZ { get; }
    public float BaseY { get; }
    public int YawSteps { get; set; }
    public int BeltTurn { get; set; }
    public float SlopePitch { get; set; }

    /*
     * Initializes a placed structure record and normalizes yawSteps into [0, 3] (90-degree increments).
     */
    public PlacedStructure(
        int id,
        StructureType type,
        int gridX,
        int gridZ,
        float baseY,
        int yawSteps,
        int beltTurn = 0,
        float slopePitch = 0.0f)
    {
        Id = id;
        Type = type;
        GridX = gridX;
        GridZ = gridZ;
        BaseY = baseY;
        // Wrap arbitrary signed quarter-turn counts into [0, 3].
        YawSteps = ((yawSteps % 4) + 4) % 4;
        BeltTurn = beltTurn;
        SlopePitch = slopePitch;
    }

    /*
     * Returns true if the structure type is backed by a FactoryMachine simulation entity.
     */
    public static bool IsMachine(StructureType type) => type >= StructureType.ManualBloomery;

    /*
     * Returns true if the structure is a logistics routing/support block (splitter, merger, junction, pole).
     */
    public static bool IsRoutingBlock(StructureType type) =>
        type is StructureType.Splitter or StructureType.Merger or StructureType.PipeJunction or StructureType.SupportPole;

    /*
     * Returns true if the structure is a point-to-point spline conduit (Belt or FluidPipe).
     */
    public static bool IsSplineType(StructureType type) =>
        type is StructureType.Belt or StructureType.FluidPipe;

    /*
     * Maps a machine StructureType to its corresponding FactoryMachine MachineKind.
     */
    public static MachineKind ToMachineKind(StructureType type) => type switch
    {
        StructureType.ManualBloomery => MachineKind.ManualBloomery,
        StructureType.WaterBoiler => MachineKind.WaterBoiler,
        StructureType.SteamMiner => MachineKind.SteamMiner,
        StructureType.ElectricMiner => MachineKind.ElectricMiner,
        StructureType.LaserOpticMiner => MachineKind.LaserOpticMiner,
        StructureType.Smelter => MachineKind.Smelter,
        StructureType.ChemicalReactor => MachineKind.ChemicalReactor,
        StructureType.PcbAssembler => MachineKind.PcbAssembler,
        StructureType.SteamTurbine => MachineKind.SteamTurbine,
        StructureType.PowerPylon => MachineKind.PowerPylon,
        StructureType.LaserRelay => MachineKind.LaserRelay,
        StructureType.PortalGate => MachineKind.PortalGate,
        StructureType.WaterPump => MachineKind.WaterPump,
        StructureType.WaterTower => MachineKind.WaterTower,
        StructureType.StorageDepot => MachineKind.StorageDepot,
        StructureType.SlagSink => MachineKind.SlagSink,
        StructureType.PipeValve => MachineKind.PipeValve,
        StructureType.ConcreteMixer => MachineKind.ConcreteMixer,
        StructureType.Pumpjack => MachineKind.Pumpjack,
        StructureType.CrackingTower => MachineKind.CrackingTower,
        StructureType.FlareStack => MachineKind.FlareStack,
        _ => MachineKind.ManualBloomery
    };

    /*
     * Returns the player-facing display name (with key capacity/output hints) for the build menu and HUD.
     */
    public static string GetDisplayName(StructureType type) => type switch
    {
        StructureType.Floor => "Titanium Floor",
        StructureType.Belt => "Spline Conveyor Belt",
        StructureType.Wall => "Titanium Wall",
        StructureType.Roof => "Titanium Roof",
        StructureType.Stairs => "Titanium Stairs",
        StructureType.FluidPipe => "Spline Fluid Pipe",
        StructureType.Splitter => "Belt Splitter",
        StructureType.Merger => "Belt Merger",
        StructureType.PipeJunction => "Pipe Junction",
        StructureType.SupportPole => "Support Pole",
        StructureType.ManualBloomery => "Manual Bloomery",
        StructureType.WaterBoiler => "Water Boiler",
        StructureType.SteamMiner => "Steam Miner (50)",
        StructureType.ElectricMiner => "Electric Miner (100)",
        StructureType.LaserOpticMiner => "Laser Miner (150)",
        StructureType.Smelter => "Smelter",
        StructureType.ChemicalReactor => "Chemical Reactor",
        StructureType.PcbAssembler => "PCB Assembler",
        StructureType.SteamTurbine => "Steam Turbine (+40 MW)",
        StructureType.PowerPylon => "Power Pylon (35m)",
        StructureType.LaserRelay => "Optical Laser Relay (250m)",
        StructureType.PortalGate => "Spatial Portal Gate (50 MW)",
        StructureType.WaterPump => "Water Pump (Manual / Steam / Elec)",
        StructureType.WaterTower => "Water Tower Reservoir",
        StructureType.StorageDepot => "Storage Depot (256)",
        StructureType.SlagSink => "Slag Crusher / Sink",
        StructureType.PipeValve => "One-Way Pipe Valve",
        StructureType.ConcreteMixer => "Concrete Mixer",
        StructureType.Pumpjack => "Pumpjack (Crude Oil)",
        StructureType.CrackingTower => "Cracking Tower",
        StructureType.FlareStack => "Flare Stack (Gas Relief)",
        _ => "Structure"
    };

    /*
     * Returns the HUD label for the active BuildMode.
     */
    public static string GetModeName(BuildMode mode) => mode switch
    {
        BuildMode.Single => "Single",
        BuildMode.AutoConnect => "Spline Connect",
        BuildMode.Vertical => "Vertical",
        BuildMode.Horizontal => "Horizontal",
        BuildMode.Grid => "Grid",
        _ => "Single"
    };
}
