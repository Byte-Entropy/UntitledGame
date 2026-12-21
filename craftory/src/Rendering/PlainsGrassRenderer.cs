using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class PlainsGrassRenderer
{
    public static ArrayMesh BuildGrassTuftMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        for (int i = 0; i < 3; i++)
        {
            float angle = i * (Mathf.Pi / 3.0f);
            float dx = Mathf.Cos(angle) * 0.16f;
            float dz = Mathf.Sin(angle) * 0.16f;
            float h = 0.54f + (i % 2) * 0.12f;
            float leanX = -Mathf.Sin(angle) * 0.06f;
            float leanZ = Mathf.Cos(angle) * 0.06f;

            Vector3 bL = new(-dx, 0.0f, -dz);
            Vector3 bR = new(dx, 0.0f, dz);
            Vector3 mL = new(-dx * 0.55f + leanX * 0.4f, h * 0.52f, -dz * 0.55f + leanZ * 0.4f);
            Vector3 mR = new(dx * 0.55f + leanX * 0.4f, h * 0.52f, dz * 0.55f + leanZ * 0.4f);
            Vector3 tip = new(leanX, h, leanZ);

            AddBladeTri(st, bL, bR, mR, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.52f));
            AddBladeTri(st, bL, mR, mL, new Vector2(0f, 0f), new Vector2(1f, 0.52f), new Vector2(0f, 0.52f));
            AddBladeTri(st, mL, mR, tip, new Vector2(0f, 0.52f), new Vector2(1f, 0.52f), new Vector2(0.5f, 1.0f));
        }

        return st.Commit();
    }

    public static MultiMesh? BuildChunkGrassMultiMesh(
        WorldChunkData chunk,
        InfiniteWorldGenerator gen,
        int seed,
        ArrayMesh sharedTuftMesh,
        int tuftsPerPlainsChunk = 3000)
    {
        int size = chunk.ChunkSize;
        bool hasPlains = false;
        for (int z = 0; z < size && !hasPlains; z += 4)
        {
            for (int x = 0; x < size; x += 4)
            {
                if (chunk.Tiles[x, z].Biome == TerrainBiome.Plains && !chunk.Tiles[x, z].IsWater)
                {
                    hasPlains = true;
                    break;
                }
            }
        }
        if (!hasPlains) return null;

        var rng = new Random((seed ^ 0x2F6E2B1) + chunk.ChunkX * 73856093 + chunk.ChunkZ * 19349663);
        var transforms = new List<Transform3D>(tuftsPerPlainsChunk);
        var colors = new List<Color>(tuftsPerPlainsChunk);

        float minWX = chunk.ChunkX * size * chunk.TileSize;
        float maxWX = minWX + size * chunk.TileSize;
        float minWZ = chunk.ChunkZ * size * chunk.TileSize;
        float maxWZ = minWZ + size * chunk.TileSize;

        int attempts = tuftsPerPlainsChunk * 2;
        for (int i = 0; i < attempts && transforms.Count < tuftsPerPlainsChunk; i++)
        {
            float wx = minWX + (float)rng.NextDouble() * (maxWX - minWX);
            float wz = minWZ + (float)rng.NextDouble() * (maxWZ - minWZ);

            int lx = Mathf.Clamp((int)((wx - minWX) / chunk.TileSize), 0, size - 1);
            int lz = Mathf.Clamp((int)((wz - minWZ) / chunk.TileSize), 0, size - 1);

            GridTile tile = chunk.Tiles[lx, lz];
            if (tile.Biome != TerrainBiome.Plains || tile.IsWater || tile.Slope > 0.32f) continue;

            float wy = gen.SampleHeight(wx, wz);
            if (wy < chunk.WaterLevel + 0.15f) continue;

            float yaw = (float)rng.NextDouble() * Mathf.Tau;
            float tiltX = ((float)rng.NextDouble() - 0.5f) * 0.28f;
            float tiltZ = ((float)rng.NextDouble() - 0.5f) * 0.28f;
            float scaleXZ = 0.75f + (float)rng.NextDouble() * 0.70f;
            float scaleY = 0.65f + (float)rng.NextDouble() * 1.00f;

            Basis basis = Basis.FromEuler(new Vector3(tiltX, yaw, tiltZ)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
            transforms.Add(new Transform3D(basis, new Vector3(wx, wy - 0.03f, wz)));

            float shade = 0.80f + (float)rng.NextDouble() * 0.36f;
            colors.Add(new Color(shade, shade, shade * 0.95f));
        }

        if (transforms.Count == 0) return null;

        var multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = sharedTuftMesh,
            InstanceCount = transforms.Count
        };

        for (int i = 0; i < transforms.Count; i++)
        {
            multiMesh.SetInstanceTransform(i, transforms[i]);
            multiMesh.SetInstanceColor(i, colors[i]);
        }

        return multiMesh;
    }

    private static void AddBladeTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
    {
        Vector3 n = (c - a).Cross(b - a).Normalized();
        st.SetNormal(n);
        st.SetColor(Colors.White);
        st.SetUV(uvA);
        st.AddVertex(a);
        st.SetUV(uvB);
        st.AddVertex(b);
        st.SetUV(uvC);
        st.AddVertex(c);
    }
}
