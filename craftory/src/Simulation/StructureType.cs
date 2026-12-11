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
    public int YawSteps { get; }

    public PlacedStructure(int id, StructureType type, int gridX, int gridZ, float baseY, int yawSteps)
    {
        Id = id;
        Type = type;
        GridX = gridX;
        GridZ = gridZ;
        BaseY = baseY;
        YawSteps = ((yawSteps % 4) + 4) % 4;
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
