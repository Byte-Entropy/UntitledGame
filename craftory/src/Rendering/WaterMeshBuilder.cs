using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class WaterMeshBuilder
{
    public static ArrayMesh? BuildChunkWaterMesh(WorldGrid grid, int startX, int startZ, int chunkSize)
    {
        int endX = Mathf.Min(startX + chunkSize, grid.Width);
        int endZ = Mathf.Min(startZ + chunkSize, grid.Height);

        bool hasWater = false;
        for (int z = startZ; z < endZ && !hasWater; z++)
        {
            for (int x = startX; x < endX; x++)
            {
                if (grid.GetTile(x, z).IsWater || grid.GetTile(x, z).IsShoreline)
                {
                    hasWater = true;
                    break;
                }
            }
        }

        if (!hasWater) return null;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float waterY = grid.WaterLevel;
        float s = grid.TileSize;

        for (int z = startZ; z < endZ; z++)
        {
            for (int x = startX; x < endX; x++)
            {
                GridTile tile = grid.GetTile(x, z);
                if (!tile.IsWater && !tile.IsShoreline) continue;

                Color waterCol = GetWaterTint(grid, tile, x, z);

                Vector3 v00 = new(x * s, waterY, z * s);
                Vector3 v10 = new((x + 1) * s, waterY, z * s);
                Vector3 v11 = new((x + 1) * s, waterY, (z + 1) * s);
                Vector3 v01 = new(x * s, waterY, (z + 1) * s);

                float sh00 = ComputeShoreFactor(grid, x, z);
                float sh10 = ComputeShoreFactor(grid, x + 1, z);
                float sh11 = ComputeShoreFactor(grid, x + 1, z + 1);
                float sh01 = ComputeShoreFactor(grid, x, z + 1);

                AddWaterTri(st, v00, v10, v11, sh00, sh10, sh11, waterCol);
                AddWaterTri(st, v00, v11, v01, sh00, sh11, sh01, waterCol);
            }
        }

        return st.Commit();
    }

    private static float ComputeShoreFactor(WorldGrid grid, int vx, int vz)
    {
        float h = grid.GetVertexHeight(vx, vz);
        float depth = grid.WaterLevel - h;
        return 1.0f - Mathf.Clamp(depth / 1.45f, 0.0f, 1.0f);
    }

    private static Color GetWaterTint(WorldGrid grid, GridTile tile, int gx, int gz)
    {
        float wx = (gx + 0.5f) * grid.TileSize;
        float wz = (gz + 0.5f) * grid.TileSize;
        float normR = grid.GetNormalizedIslandRadius(wx, wz);

        if (normR > 0.74f)
        {
            return new Color(0.14f, 0.28f, 0.34f);
        }

        return tile.Biome switch
        {
            TerrainBiome.SaltFlats => new Color(0.16f, 0.56f, 0.42f),
            TerrainBiome.Volcanic => new Color(0.54f, 0.19f, 0.13f),
            TerrainBiome.Mountains => new Color(0.17f, 0.32f, 0.42f),
            _ => new Color(0.20f, 0.42f, 0.44f)
        };
    }

    private static void AddWaterTri(
        SurfaceTool st,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        float shA,
        float shB,
        float shC,
        Color color)
    {
        st.SetNormal(Vector3.Up);
        st.SetColor(color);
        st.SetUV(new Vector2(shA, 0.0f));
        st.AddVertex(a);
        st.SetUV(new Vector2(shB, 0.0f));
        st.AddVertex(b);
        st.SetUV(new Vector2(shC, 0.0f));
        st.AddVertex(c);
    }
}
