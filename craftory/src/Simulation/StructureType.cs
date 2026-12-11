namespace Craftory.Simulation;

public enum StructureType : byte
{
    Floor = 0,
    Belt = 1,
    Wall = 2,
    Roof = 3,
    Stairs = 4,
    FluidPipe = 5,
    ManualBloomery = 6,
    WaterBoiler = 7,
    SteamMiner = 8,
    ElectricMiner = 9,
    LaserOpticMiner = 10,
    Smelter = 11,
    ChemicalReactor = 12,
    PcbAssembler = 13
}

public enum BuildMode : byte
{
    Single = 0,
    AutoConnect = 1,
    Vertical = 2,
    Horizontal = 3,
    Grid = 4
}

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
        YawSteps = ((yawSteps % 4) + 4) % 4;
        BeltTurn = beltTurn;
        SlopePitch = slopePitch;
    }

    public static bool IsMachine(StructureType type) => type >= StructureType.ManualBloomery;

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
        _ => MachineKind.ManualBloomery
    };

    public static string GetDisplayName(StructureType type) => type switch
    {
        StructureType.Floor => "Titanium Floor",
        StructureType.Belt => "Conveyor Belt",
        StructureType.Wall => "Titanium Wall",
        StructureType.Roof => "Titanium Roof",
        StructureType.Stairs => "Titanium Stairs",
        StructureType.FluidPipe => "Fluid Pipe",
        StructureType.ManualBloomery => "Manual Bloomery",
        StructureType.WaterBoiler => "Water Boiler",
        StructureType.SteamMiner => "Steam Miner (50)",
        StructureType.ElectricMiner => "Electric Miner (100)",
        StructureType.LaserOpticMiner => "Laser Miner (150)",
        StructureType.Smelter => "Smelter",
        StructureType.ChemicalReactor => "Chemical Reactor",
        StructureType.PcbAssembler => "PCB Assembler",
        _ => "Structure"
    };

    public static string GetModeName(BuildMode mode) => mode switch
    {
        BuildMode.Single => "Single",
        BuildMode.AutoConnect => "Auto Connect",
        BuildMode.Vertical => "Vertical",
        BuildMode.Horizontal => "Horizontal",
        BuildMode.Grid => "Grid",
        _ => "Single"
    };
}
