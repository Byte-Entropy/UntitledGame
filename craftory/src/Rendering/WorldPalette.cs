using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class WorldPalette
{
    public static readonly Color Meadow = new(0.30f, 0.38f, 0.22f);
    public static readonly Color ForestFloor = new(0.24f, 0.31f, 0.19f);
    public static readonly Color Dirt = new(0.38f, 0.33f, 0.26f);
    public static readonly Color Rock = new(0.37f, 0.38f, 0.37f);

    public static Color GetTriangleColor(Vector3 faceNormal, float avgHeight, int triSeedX, int triSeedZ, int triIndex)
    {
        float slope = 1.0f - Mathf.Clamp(faceNormal.Y, 0.0f, 1.0f);

        Color baseColor;
        if (slope > 0.18f || avgHeight > 7.5f)
        {
            baseColor = Rock;
        }
        else if (slope > 0.08f)
        {
            baseColor = Dirt;
        }
        else if (avgHeight > 2.2f)
        {
            baseColor = ForestFloor;
        }
        else
        {
            baseColor = Meadow;
        }

        float jitter = (WorldGrid.Hash01(triSeedX * 2 + triIndex, triSeedZ, 91) - 0.5f) * 0.10f;
        return new Color(
            Mathf.Clamp(baseColor.R + jitter, 0f, 1f),
            Mathf.Clamp(baseColor.G + jitter, 0f, 1f),
            Mathf.Clamp(baseColor.B + jitter * 0.85f, 0f, 1f)
        );
    }
}
