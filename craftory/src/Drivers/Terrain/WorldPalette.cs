using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Central color palette for biome terrain faces (slope/elevation-driven) and mineral ores.
 */
public static class WorldPalette
{
    public static readonly Color PlainsMeadow = new(0.32f, 0.44f, 0.22f);
    public static readonly Color PlainsForest = new(0.24f, 0.35f, 0.18f);
    public static readonly Color PlainsDirt = new(0.41f, 0.34f, 0.24f);

    public static readonly Color MountainSlate = new(0.38f, 0.42f, 0.46f);
    public static readonly Color MountainCrag = new(0.24f, 0.27f, 0.31f);
    public static readonly Color MountainSnow = new(0.76f, 0.79f, 0.81f);

    public static readonly Color SaltCrust = new(0.84f, 0.83f, 0.77f);
    public static readonly Color CoastalSand = new(0.68f, 0.61f, 0.45f);
    public static readonly Color CoastalBrine = new(0.20f, 0.44f, 0.47f);

    public static readonly Color VolcanicBasalt = new(0.14f, 0.13f, 0.15f);
    public static readonly Color VolcanicAsh = new(0.23f, 0.21f, 0.22f);
    public static readonly Color VolcanicGeothermal = new(0.68f, 0.26f, 0.09f);

    /*
     * Computes a deterministic, per-triangle-jittered vertex color for a terrain face
     * from its biome, surface slope, average elevation, and triangle grid coordinates.
     */
    public static Color GetTriangleColor(
        TerrainBiome biome,
        Vector3 faceNormal,
        float avgHeight,
        int triSeedX,
        int triSeedZ,
        int triIndex)
    {
        float slope = 1.0f - Mathf.Clamp(faceNormal.Y, 0.0f, 1.0f);

        Color baseColor = biome switch
        {
            TerrainBiome.Plains => PickPlainsColor(slope, avgHeight),
            TerrainBiome.Mountains => PickMountainsColor(slope, avgHeight),
            TerrainBiome.SaltFlats => PickSaltFlatsColor(slope, avgHeight),
            TerrainBiome.Volcanic => PickVolcanicColor(slope, avgHeight),
            _ => PlainsMeadow
        };

        float jitter = (WorldGrid.Hash01(triSeedX * 2 + triIndex, triSeedZ, 91) - 0.5f) * 0.09f;
        return new Color(
            Mathf.Clamp(baseColor.R + jitter, 0f, 1f),
            Mathf.Clamp(baseColor.G + jitter, 0f, 1f),
            Mathf.Clamp(baseColor.B + jitter * 0.85f, 0f, 1f)
        );
    }

    /*
     * Returns the primary mineral color used for deposit crystal spires and highlights.
     */
    public static Color GetOreColor(OreType ore) => ore switch
    {
        OreType.Ilmenite => new Color(0.62f, 0.65f, 0.70f),
        OreType.Silicon => new Color(0.86f, 0.85f, 0.80f),
        OreType.Coal => new Color(0.13f, 0.13f, 0.14f),
        OreType.Copper => new Color(0.28f, 0.56f, 0.45f),
        OreType.Sphalerite => new Color(0.66f, 0.46f, 0.20f),
        OreType.Galena => new Color(0.46f, 0.52f, 0.60f),
        OreType.Molybdenite => new Color(0.32f, 0.36f, 0.44f),
        OreType.Halite => new Color(0.92f, 0.87f, 0.85f),
        OreType.Lithium => new Color(0.56f, 0.80f, 0.78f),
        OreType.Trona => new Color(0.86f, 0.81f, 0.62f),
        OreType.Cobalt => new Color(0.18f, 0.34f, 0.74f),
        OreType.Cassiterite => new Color(0.48f, 0.34f, 0.24f),
        OreType.Tantalite => new Color(0.24f, 0.16f, 0.30f),
        OreType.CrudeOil => new Color(0.10f, 0.09f, 0.07f),
        _ => Colors.Magenta
    };

    /*
     * Selects Plains terrain color: steep slopes use dirt, higher elevations use forest green.
     */
    private static Color PickPlainsColor(float slope, float avgHeight)
    {
        if (slope > 0.14f) return PlainsDirt;
        if (avgHeight > 2.4f) return PlainsForest;
        return PlainsMeadow;
    }

    /*
     * Selects Mountains terrain color: high flat peaks get snow, steep cliffs get dark crag.
     */
    private static Color PickMountainsColor(float slope, float avgHeight)
    {
        if (avgHeight > 16.0f && slope < 0.32f) return MountainSnow;
        if (slope > 0.18f) return MountainCrag;
        return MountainSlate;
    }

    /*
     * Selects SaltFlats terrain color: low basins get brine, sloped/raised edges get coastal sand.
     */
    private static Color PickSaltFlatsColor(float slope, float avgHeight)
    {
        if (avgHeight < -3.25f) return CoastalBrine;
        if (slope > 0.045f || avgHeight > -1.2f) return CoastalSand;
        return SaltCrust;
    }

    /*
     * Selects Volcanic terrain color: low rifts glow geothermal, steep faces use dark basalt.
     */
    private static Color PickVolcanicColor(float slope, float avgHeight)
    {
        if (avgHeight < 1.2f) return VolcanicGeothermal;
        if (slope > 0.14f) return VolcanicBasalt;
        return VolcanicAsh;
    }
}
