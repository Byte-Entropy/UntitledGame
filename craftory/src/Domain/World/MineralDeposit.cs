namespace Craftory.Simulation;

/*
 * Represents a world-placed mineral deposit node bound to a grid cell and biome.
 * Queried by manual mining and automated extractor machines.
 */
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

    /*
     * Creates a mineral deposit instance at the given grid and world coordinates.
     */
    public MineralDeposit(
        int id,
        OreType ore,
        TerrainBiome biome,
        int gridX,
        int gridZ,
        float worldX,
        float worldY,
        float worldZ)
    {
        Id = id;
        Ore = ore;
        Biome = biome;
        GridX = gridX;
        GridZ = gridZ;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
    }

    /*
     * Extracts up to the requested amount from this infinite deposit, clamping negative inputs to 0.
     */
    public int Mine(int amount = 1)
    {
        return amount > 0 ? amount : 0;
    }

    /*
     * Returns the player-facing display name (including chemical/common label) for an ore type.
     */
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
        OreType.CrudeOil => "Crude Oil Seep",
        _ => "Unknown"
    };

    /*
     * Returns the pool of ore types that naturally spawn within the given terrain biome.
     */
    public static OreType[] GetBiomeMinerals(TerrainBiome biome) => biome switch
    {
        TerrainBiome.Plains => new[] { OreType.Ilmenite, OreType.Silicon, OreType.Coal },
        TerrainBiome.Mountains => new[] { OreType.Copper, OreType.Sphalerite, OreType.Galena, OreType.Molybdenite },
        TerrainBiome.SaltFlats => new[] { OreType.Halite, OreType.Lithium, OreType.Trona },
        TerrainBiome.Volcanic => new[] { OreType.Cobalt, OreType.Cassiterite, OreType.Tantalite, OreType.CrudeOil },
        _ => new[] { OreType.Ilmenite }
    };
}
