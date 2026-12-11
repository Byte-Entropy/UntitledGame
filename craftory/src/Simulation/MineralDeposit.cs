namespace Craftory.Simulation;

public sealed class MineralDeposit
{
    public int Id { get; }
    public OreType Ore { get; }
    public TerrainBiome Biome { get; }
    public int GridX { get; }
    public int GridZ { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public int Remaining { get; private set; }

    public MineralDeposit(
        int id,
        OreType ore,
        TerrainBiome biome,
        int gridX,
        int gridZ,
        float worldX,
        float worldY,
        float worldZ,
        int initialAmount = 500)
    {
        Id = id;
        Ore = ore;
        Biome = biome;
        GridX = gridX;
        GridZ = gridZ;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        Remaining = initialAmount;
    }

    public int Mine(int amount = 1)
    {
        if (Remaining <= 0 || amount <= 0) return 0;
        int taken = amount > Remaining ? Remaining : amount;
        Remaining -= taken;
        return taken;
    }

    public static string GetDisplayName(OreType ore) => ore switch
    {
        OreType.Ilmenite => "Ilmenite (Titanium Ore)",
        OreType.Silicon => "Silicon (Quartz Sand)",
        OreType.Coal => "Coal",
        OreType.Copper => "Copper Ore",
        OreType.Sphalerite => "Sphalerite (Zinc Ore)",
        OreType.Galena => "Galena (Lead Ore)",
        OreType.Molybdenite => "Molybdenite (Molybdenum)",
        OreType.Halite => "Halite (Rock Salt)",
        OreType.Lithium => "Lithium (Brine)",
        OreType.Trona => "Trona (Soda Ash)",
        OreType.Cobalt => "Cobalt Ore",
        OreType.Cassiterite => "Cassiterite (Tin Ore)",
        OreType.Tantalite => "Tantalite (Tantalum)",
        _ => "Unknown"
    };

    public static OreType[] GetBiomeMinerals(TerrainBiome biome) => biome switch
    {
        TerrainBiome.Plains => new[] { OreType.Ilmenite, OreType.Silicon, OreType.Coal },
        TerrainBiome.Mountains => new[] { OreType.Copper, OreType.Sphalerite, OreType.Galena, OreType.Molybdenite },
        TerrainBiome.SaltFlats => new[] { OreType.Halite, OreType.Lithium, OreType.Trona },
        TerrainBiome.Volcanic => new[] { OreType.Cobalt, OreType.Cassiterite, OreType.Tantalite },
        _ => new[] { OreType.Ilmenite }
    };
}
