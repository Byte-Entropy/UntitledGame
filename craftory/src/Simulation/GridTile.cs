namespace Craftory.Simulation;

public enum TerrainBiome : byte
{
    Meadow = 0,
    ForestFloor = 1,
    Dirt = 2,
    Rock = 3
}

public enum OreType : byte
{
    None = 0,
    Iron = 1,
    Copper = 2,
    Coal = 3
}

public struct GridTile
{
    public float CenterHeight;
    public float Slope;
    public TerrainBiome Biome;
    public OreType Ore;
    public int BuildingId;

    public readonly bool IsBuildable => Slope < 0.35f && BuildingId == 0;
}
