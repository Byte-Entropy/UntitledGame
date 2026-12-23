using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Builds flat water surface ArrayMeshes for terrain chunks that contain water or shoreline tiles.
 */
public static class WaterMeshBuilder
{
    /*
     * Constructs a world-space water plane ArrayMesh at chunk.WaterLevel covering all
     * water and shoreline tiles in chunk; returns null if the chunk is entirely dry.
     */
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

                float d00 = Mathf.Max(0.0f, waterY - chunk.VertexY[lx, lz]);
                float d10 = Mathf.Max(0.0f, waterY - chunk.VertexY[lx + 1, lz]);
                float d11 = Mathf.Max(0.0f, waterY - chunk.VertexY[lx + 1, lz + 1]);
                float d01 = Mathf.Max(0.0f, waterY - chunk.VertexY[lx, lz + 1]);

                float sh00 = 1.0f - Mathf.Clamp(d00 / 0.55f, 0.0f, 1.0f);
                float sh10 = 1.0f - Mathf.Clamp(d10 / 0.55f, 0.0f, 1.0f);
                float sh11 = 1.0f - Mathf.Clamp(d11 / 0.55f, 0.0f, 1.0f);
                float sh01 = 1.0f - Mathf.Clamp(d01 / 0.55f, 0.0f, 1.0f);

                float dp00 = Mathf.Clamp(d00 / 3.5f, 0.0f, 1.0f);
                float dp10 = Mathf.Clamp(d10 / 3.5f, 0.0f, 1.0f);
                float dp11 = Mathf.Clamp(d11 / 3.5f, 0.0f, 1.0f);
                float dp01 = Mathf.Clamp(d01 / 3.5f, 0.0f, 1.0f);

                AddWaterTri(st, v00, v10, v11, sh00, sh10, sh11, dp00, dp10, dp11, waterCol);
                AddWaterTri(st, v00, v11, v01, sh00, sh11, sh01, dp00, dp11, dp01, waterCol);
            }
        }

        return st.Commit();
    }

    /*
     * Returns the subtle per-biome vertex color tint applied to water surface triangles.
     */
    private static Color GetWaterTint(TerrainBiome biome) => biome switch
    {
        TerrainBiome.SaltFlats => new Color(0.95f, 1.0f, 1.0f),
        TerrainBiome.Volcanic => new Color(0.92f, 1.0f, 1.0f),
        TerrainBiome.Mountains => new Color(1.0f, 1.0f, 0.85f),
        _ => Colors.White
    };

    /*
     * Emits a single upward-facing water triangle with world-scaled tiling UVs (0.06x).
     */
    private static void AddWaterTri(
        SurfaceTool st,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        float shA,
        float shB,
        float shC,
        float dpA,
        float dpB,
        float dpC,
        Color color)
    {
        st.SetNormal(Vector3.Up);
        st.SetColor(color);
        st.SetUV(new Vector2(a.X * 0.06f, a.Z * 0.06f));
        st.AddVertex(a);
        st.SetUV(new Vector2(b.X * 0.06f, b.Z * 0.06f));
        st.AddVertex(b);
        st.SetUV(new Vector2(c.X * 0.06f, c.Z * 0.06f));
        st.AddVertex(c);
    }
}
