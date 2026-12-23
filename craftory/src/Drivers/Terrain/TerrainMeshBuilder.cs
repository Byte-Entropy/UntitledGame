using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Builds flat-shaded low-poly terrain chunk meshes from WorldChunkData grids,
 * separating worker-thread array generation from main-thread Godot ArrayMesh creation.
 */
public static class TerrainMeshBuilder
{
    /*
     * Immutable managed vertex/normal/color arrays produced off the main thread
     * and uploaded to a Godot ArrayMesh on the main thread.
     */
    public readonly struct ChunkMeshData
    {
        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Color[] Colors;

        /*
         * Wraps pre-allocated vertex, normal, and color arrays for a single terrain chunk.
         */
        public ChunkMeshData(Vector3[] vertices, Vector3[] normals, Color[] colors)
        {
            Vertices = vertices;
            Normals = normals;
            Colors = colors;
        }
    }

    /*
     * Worker-thread-safe builder that triangulates a chunk's tile grid into flat-shaded
     * vertex/normal/color arrays (2 triangles / 6 unshared vertices per tile).
     */
    public static ChunkMeshData BuildChunkMeshData(WorldChunkData chunk)
    {
        int size = chunk.ChunkSize;
        int startGx = chunk.ChunkX * size;
        int startGz = chunk.ChunkZ * size;
        int vertexCount = size * size * 6;

        var vertices = new Vector3[vertexCount];
        var normals = new Vector3[vertexCount];
        var colors = new Color[vertexCount];
        int idx = 0;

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

                // Alternate quad split diagonals in a checkerboard pattern to avoid directional striping.
                bool flipDiag = ((gx + gz) & 1) == 1;
                if (!flipDiag)
                {
                    AddFacetTriangle(vertices, normals, colors, ref idx, biome, v00, v10, v11, gx, gz, 0);
                    AddFacetTriangle(vertices, normals, colors, ref idx, biome, v00, v11, v01, gx, gz, 1);
                }
                else
                {
                    AddFacetTriangle(vertices, normals, colors, ref idx, biome, v00, v10, v01, gx, gz, 0);
                    AddFacetTriangle(vertices, normals, colors, ref idx, biome, v10, v11, v01, gx, gz, 1);
                }
            }
        }

        return new ChunkMeshData(vertices, normals, colors);
    }

    /*
     * Uploads precomputed ChunkMeshData arrays into a Godot ArrayMesh (main-thread only).
     */
    public static ArrayMesh CreateArrayMesh(ChunkMeshData data)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = data.Vertices;
        arrays[(int)Mesh.ArrayType.Normal] = data.Normals;
        arrays[(int)Mesh.ArrayType.Color] = data.Colors;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /*
     * Convenience helper that generates chunk mesh arrays and creates an ArrayMesh synchronously.
     */
    public static ArrayMesh BuildChunkMesh(WorldChunkData chunk) => CreateArrayMesh(BuildChunkMeshData(chunk));

    /*
     * Writes one flat-shaded triangle into the output buffers with a shared face normal
     * and biome/slope/height vertex color from WorldPalette.
     */
    private static void AddFacetTriangle(
        Vector3[] vertices,
        Vector3[] normals,
        Color[] colors,
        ref int idx,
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

        vertices[idx] = a;
        normals[idx] = normal;
        colors[idx] = color;
        idx++;

        vertices[idx] = b;
        normals[idx] = normal;
        colors[idx] = color;
        idx++;

        vertices[idx] = c;
        normals[idx] = normal;
        colors[idx] = color;
        idx++;
    }
}
