using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class TerrainMeshBuilder
{
    public static ArrayMesh BuildChunkMesh(WorldChunkData chunk)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        int size = chunk.ChunkSize;
        int startGx = chunk.ChunkX * size;
        int startGz = chunk.ChunkZ * size;

        for (int lz = 0; lz < size; lz++)
        {
            for (int lx = 0; lx < size; lx++)
            {
                TerrainBiome biome = chunk.Tiles[lx, lz].Biome;

                Vector3 v00 = new(chunk.VertexX[lx, lz], chunk.VertexY[lx, lz], chunk.VertexZ[lx, lz]);
                Vector3 v10 = new(chunk.VertexX[lx + 1, lz], chunk.VertexY[lx + 1, lz], chunk.VertexZ[lx + 1, lz]);
                Vector3 v11 = new(chunk.VertexX[lx + 1, lz + 1], chunk.VertexY[lx + 1, lz + 1], chunk.VertexZ[lx + 1, lz + 1]);
                Vector3 v01 = new(chunk.VertexX[lx, lz + 1], chunk.VertexY[lx, lz + 1], chunk.VertexZ[lx, lz + 1]);

                int gx = startGx + lx;
                int gz = startGz + lz;

                bool flipDiag = ((gx + gz) & 1) == 1;
                if (!flipDiag)
                {
                    AddFacetTriangle(st, biome, v00, v10, v11, gx, gz, 0);
                    AddFacetTriangle(st, biome, v00, v11, v01, gx, gz, 1);
                }
                else
                {
                    AddFacetTriangle(st, biome, v00, v10, v01, gx, gz, 0);
                    AddFacetTriangle(st, biome, v10, v11, v01, gx, gz, 1);
                }
            }
        }

        return st.Commit();
    }

    private static void AddFacetTriangle(
        SurfaceTool st,
        TerrainBiome biome,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        int cellX,
        int cellZ,
        int triIndex)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        float avgY = (a.Y + b.Y + c.Y) / 3.0f;
        Color color = WorldPalette.GetTriangleColor(biome, normal, avgY, cellX, cellZ, triIndex);

        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }
}
