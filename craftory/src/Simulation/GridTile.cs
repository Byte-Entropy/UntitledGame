namespace Craftory.Simulation;

public enum TerrainBiome : byte
{
    Plains = 0,
    Mountains = 1,
    SaltFlats = 2,
    Volcanic = 3
}

public enum WaterResource : byte
{
    None = 0,
    FreshWater = 1,
    Brine = 2
}

public enum OreType : byte
{
    None = 0,
    Ilmenite = 1,
    Silicon = 2,
    Coal = 3,
    Copper = 4,
    Sphalerite = 5,
    Galena = 6,
    Molybdenite = 7,
    Halite = 8,
    Lithium = 9,
    Trona = 10,
    Cobalt = 11,
    Cassiterite = 12,
    Tantalite = 13
}

public struct GridTile
{
    public float CenterHeight;
    public float Slope;
    public TerrainBiome Biome;
    public bool IsWater;
    public bool IsShoreline;
    public WaterResource WaterType;
    public OreType Ore;
    public int BuildingId;

    public readonly bool IsBuildable => !IsWater && Slope < 0.35f && BuildingId == 0;
}
