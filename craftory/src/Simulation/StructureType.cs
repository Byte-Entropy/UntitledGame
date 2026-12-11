namespace Craftory.Simulation;

public enum StructureType : byte
{
    Floor = 0,
    Belt = 1,
    Wall = 2,
    Roof = 3,
    Stairs = 4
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

    public static string GetDisplayName(StructureType type) => type switch
    {
        StructureType.Floor => "Titanium Floor",
        StructureType.Belt => "Conveyor Belt",
        StructureType.Wall => "Titanium Wall",
        StructureType.Roof => "Titanium Roof",
        StructureType.Stairs => "Titanium Stairs",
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
