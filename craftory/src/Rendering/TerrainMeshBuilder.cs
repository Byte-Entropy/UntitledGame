using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class TerrainMeshBuilder
{
    public static ArrayMesh BuildChunkMesh(WorldGrid grid, int startX, int startZ, int chunkSize)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        int endX = Mathf.Min(startX + chunkSize, grid.Width);
        int endZ = Mathf.Min(startZ + chunkSize, grid.Height);

        for (int z = startZ; z < endZ; z++)
        {
            for (int x = startX; x < endX; x++)
            {
                TerrainBiome biome = grid.GetTile(x, z).Biome;

                Vector3 v00 = ToVec3(grid.GetVertexPosition(x, z));
                Vector3 v10 = ToVec3(grid.GetVertexPosition(x + 1, z));
                Vector3 v11 = ToVec3(grid.GetVertexPosition(x + 1, z + 1));
                Vector3 v01 = ToVec3(grid.GetVertexPosition(x, z + 1));

                bool flipDiag = ((x + z) & 1) == 1;
                if (!flipDiag)
                {
                    AddFacetTriangle(st, biome, v00, v10, v11, x, z, 0);
                    AddFacetTriangle(st, biome, v00, v11, v01, x, z, 1);
                }
                else
                {
                    AddFacetTriangle(st, biome, v00, v10, v01, x, z, 0);
                    AddFacetTriangle(st, biome, v10, v11, v01, x, z, 1);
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

    private static Vector3 ToVec3((float x, float y, float z) p) => new(p.x, p.y, p.z);
}
