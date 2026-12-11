using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class WorldPalette
{
    public static readonly Color PlainsMeadow = new(0.30f, 0.39f, 0.22f);
    public static readonly Color PlainsForest = new(0.24f, 0.32f, 0.19f);
    public static readonly Color PlainsDirt = new(0.38f, 0.33f, 0.25f);

    public static readonly Color MountainSlate = new(0.41f, 0.43f, 0.44f);
    public static readonly Color MountainCrag = new(0.30f, 0.32f, 0.34f);
    public static readonly Color MountainPeak = new(0.60f, 0.62f, 0.61f);

    public static readonly Color SaltCrust = new(0.75f, 0.74f, 0.68f);
    public static readonly Color CoastalSand = new(0.62f, 0.58f, 0.46f);
    public static readonly Color CoastalBrine = new(0.25f, 0.40f, 0.42f);

    public static readonly Color VolcanicBasalt = new(0.21f, 0.20f, 0.21f);
    public static readonly Color VolcanicAsh = new(0.30f, 0.28f, 0.27f);
    public static readonly Color VolcanicGeothermal = new(0.54f, 0.29f, 0.15f);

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

    private static Color PickPlainsColor(float slope, float avgHeight)
    {
        if (slope > 0.14f) return PlainsDirt;
        if (avgHeight > 2.3f) return PlainsForest;
        return PlainsMeadow;
    }

    private static Color PickMountainsColor(float slope, float avgHeight)
    {
        if (avgHeight > 14.5f && slope < 0.26f) return MountainPeak;
        if (slope > 0.20f) return MountainCrag;
        return MountainSlate;
    }

    private static Color PickSaltFlatsColor(float slope, float avgHeight)
    {
        if (avgHeight < -1.95f) return CoastalBrine;
        if (slope > 0.05f || avgHeight > -0.8f) return CoastalSand;
        return SaltCrust;
    }

    private static Color PickVolcanicColor(float slope, float avgHeight)
    {
        if (avgHeight < 1.2f) return VolcanicGeothermal;
        if (slope > 0.16f) return VolcanicBasalt;
        return VolcanicAsh;
    }
}
