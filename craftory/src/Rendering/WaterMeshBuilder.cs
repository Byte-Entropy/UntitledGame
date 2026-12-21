using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class WaterMeshBuilder
{
    public static ArrayMesh? BuildChunkWaterMesh(WorldChunkData chunk)
    {
        int size = chunk.ChunkSize;
        bool hasWater = false;

        for (int lz = 0; lz < size && !hasWater; lz++)
        {
            for (int lx = 0; lx < size; lx++)
            {
                if (chunk.Tiles[lx, lz].IsWater || chunk.Tiles[lx, lz].IsShoreline)
                {
                    hasWater = true;
                    break;
                }
            }
        }

        if (!hasWater) return null;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float waterY = chunk.WaterLevel;
        float s = chunk.TileSize;
        int startGx = chunk.ChunkX * size;
        int startGz = chunk.ChunkZ * size;

        for (int lz = 0; lz < size; lz++)
        {
            for (int lx = 0; lx < size; lx++)
            {
                GridTile tile = chunk.Tiles[lx, lz];
                if (!tile.IsWater && !tile.IsShoreline) continue;

                Color waterCol = GetWaterTint(tile.Biome);
                float x0 = (startGx + lx) * s;
                float x1 = x0 + s;
                float z0 = (startGz + lz) * s;
                float z1 = z0 + s;

                Vector3 v00 = new(x0, waterY, z0);
                Vector3 v10 = new(x1, waterY, z0);
                Vector3 v11 = new(x1, waterY, z1);
                Vector3 v01 = new(x0, waterY, z1);

                float sh00 = 1.0f - Mathf.Clamp((waterY - chunk.VertexY[lx, lz]) / 1.45f, 0.0f, 1.0f);
                float sh10 = 1.0f - Mathf.Clamp((waterY - chunk.VertexY[lx + 1, lz]) / 1.45f, 0.0f, 1.0f);
                float sh11 = 1.0f - Mathf.Clamp((waterY - chunk.VertexY[lx + 1, lz + 1]) / 1.45f, 0.0f, 1.0f);
                float sh01 = 1.0f - Mathf.Clamp((waterY - chunk.VertexY[lx, lz + 1]) / 1.45f, 0.0f, 1.0f);

                AddWaterTri(st, v00, v10, v11, sh00, sh10, sh11, waterCol);
                AddWaterTri(st, v00, v11, v01, sh00, sh11, sh01, waterCol);
            }
        }

        return st.Commit();
    }

    private static Color GetWaterTint(TerrainBiome biome) => biome switch
    {
        TerrainBiome.SaltFlats => new Color(0.16f, 0.56f, 0.42f),
        TerrainBiome.Volcanic => new Color(0.54f, 0.19f, 0.13f),
        TerrainBiome.Mountains => new Color(0.17f, 0.32f, 0.42f),
        _ => new Color(0.20f, 0.42f, 0.44f)
    };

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
