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

        const int bladeCount = 5;
        for (int i = 0; i < bladeCount; i++)
        {
            float angle = (i / (float)bladeCount) * Mathf.Tau + 0.35f;
            float offsetR = i == 0 ? 0.0f : 0.14f + (i % 2) * 0.08f;
            float ox = Mathf.Cos(angle) * offsetR;
            float oz = Mathf.Sin(angle) * offsetR;

            float bladeYaw = angle + 0.6f;
            float rx = Mathf.Cos(bladeYaw);
            float rz = Mathf.Sin(bladeYaw);
            float leanX = -rz;
            float leanZ = rx;

            float h = 0.62f + (i % 3) * 0.14f;
            float baseHalfW = 0.038f;
            float arch = 0.16f + (i % 2) * 0.07f;

            const int segs = 3;
            for (int s = 0; s < segs; s++)
            {
                float t0 = s / (float)segs;
                float t1 = (s + 1) / (float)segs;

                float w0 = baseHalfW * (1.0f - t0 * 0.82f);
                float w1 = baseHalfW * (1.0f - t1 * 0.95f);

                float y0 = h * t0;
                float y1 = h * t1;
                float bend0 = t0 * t0 * arch;
                float bend1 = t1 * t1 * arch;

                Vector3 c0 = new(ox + leanX * bend0, y0, oz + leanZ * bend0);
                Vector3 c1 = new(ox + leanX * bend1, y1, oz + leanZ * bend1);

                Vector3 l0 = c0 - new Vector3(rx * w0, 0f, rz * w0);
                Vector3 r0 = c0 + new Vector3(rx * w0, 0f, rz * w0);

                if (s == segs - 1)
                {
                    AddBladeTri(st, l0, r0, c1, new Vector2(0f, t0), new Vector2(1f, t0), new Vector2(0.5f, 1.0f));
                }
                else
                {
                    Vector3 l1 = c1 - new Vector3(rx * w1, 0f, rz * w1);
                    Vector3 r1 = c1 + new Vector3(rx * w1, 0f, rz * w1);
                    AddBladeTri(st, l0, r0, r1, new Vector2(0f, t0), new Vector2(1f, t0), new Vector2(1f, t1));
                    AddBladeTri(st, l0, r1, l1, new Vector2(0f, t0), new Vector2(1f, t1), new Vector2(0f, t1));
                }
            }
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
