using System;
using System.Buffers;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural grass tuft mesh builder and per-chunk MultiMesh/buffer generator
 * for Plains biome foliage, supporting worker-thread buffer preparation and footprint masking.
 */
public static class PlainsGrassRenderer
{
    /*
     * Builds the shared 5-blade arched grass tuft ArrayMesh with vertical UV.y in [0, 1]
     * used by the grass shader for wind sway and tip tinting.
     */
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

    /*
     * Synchronously builds a populated Godot MultiMesh of grass tufts for a Plains chunk.
     * Must be called on the main thread; returns null if the chunk has no valid Plains tiles.
     */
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

    public const int FloatsPerInstance = 16;

    /*
     * Worker-thread-safe generator that packs grass instance transforms and colors into
     * a flat float[] matching Godot's MultiMesh.Buffer layout (12-float 3x4 basis/origin + 4-float RGBA).
     */
    public static float[]? PrepareChunkGrassBuffer(
        WorldChunkData chunk,
        InfiniteWorldGenerator gen,
        int seed,
        (float x, float z, float half)[] masks,
        out int count,
        int tuftsPerPlainsChunk = 3000)
    {
        count = 0;
        int size = chunk.ChunkSize;
        bool hasPlains = false;
        // Quick coarse probe every 4 tiles to skip non-Plains chunks early.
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

        float minWX = chunk.ChunkX * size * chunk.TileSize;
        float maxWX = minWX + size * chunk.TileSize;
        float minWZ = chunk.ChunkZ * size * chunk.TileSize;
        float maxWZ = minWZ + size * chunk.TileSize;

        List<(float x, float z, float half)>? relevant = null;
        for (int i = 0; i < masks.Length; i++)
        {
            var m = masks[i];
            if (m.x + m.half < minWX || m.x - m.half > maxWX || m.z + m.half < minWZ || m.z - m.half > maxWZ) continue;
            (relevant ??= new List<(float x, float z, float half)>()).Add(m);
        }

        var rng = new Random((seed ^ 0x2F6E2B1) + chunk.ChunkX * 73856093 + chunk.ChunkZ * 19349663);
        float[] scratch = ArrayPool<float>.Shared.Rent(tuftsPerPlainsChunk * FloatsPerInstance);
        try
        {
            int n = 0;

            int attempts = tuftsPerPlainsChunk * 2;
            for (int i = 0; i < attempts && n < tuftsPerPlainsChunk; i++)
            {
                float wx = minWX + (float)rng.NextDouble() * (maxWX - minWX);
                float wz = minWZ + (float)rng.NextDouble() * (maxWZ - minWZ);

                int lx = Mathf.Clamp((int)((wx - minWX) / chunk.TileSize), 0, size - 1);
                int lz = Mathf.Clamp((int)((wz - minWZ) / chunk.TileSize), 0, size - 1);

                GridTile tile = chunk.Tiles[lx, lz];
                if (tile.Biome != TerrainBiome.Plains || tile.IsWater || tile.Slope > 0.32f) continue;

                // Bilinearly interpolate height from the chunk's vertex grid instead of calling noise again.
                float fx = Mathf.Clamp((wx - minWX) / chunk.TileSize - lx, 0.0f, 1.0f);
                float fz = Mathf.Clamp((wz - minWZ) / chunk.TileSize - lz, 0.0f, 1.0f);
                float h00 = chunk.VertexY[lx, lz];
                float h10 = chunk.VertexY[lx + 1, lz];
                float h01 = chunk.VertexY[lx, lz + 1];
                float h11 = chunk.VertexY[lx + 1, lz + 1];
                float wy = h00 * (1.0f - fx) * (1.0f - fz)
                         + h10 * fx * (1.0f - fz)
                         + h01 * (1.0f - fx) * fz
                         + h11 * fx * fz;
                if (wy < chunk.WaterLevel + 0.15f) continue;

                bool masked = false;
                if (relevant != null)
                {
                    for (int m = 0; m < relevant.Count; m++)
                    {
                        if (Mathf.Abs(wx - relevant[m].x) <= relevant[m].half && Mathf.Abs(wz - relevant[m].z) <= relevant[m].half)
                        {
                            masked = true;
                            break;
                        }
                    }
                }
                if (masked)
                {
                    // Consume the same 6 RNG draws a placed tuft uses so masking never shifts other tufts.
                    for (int d = 0; d < 6; d++) rng.NextDouble();
                    continue;
                }

                float yaw = (float)rng.NextDouble() * Mathf.Tau;
                float tiltX = ((float)rng.NextDouble() - 0.5f) * 0.28f;
                float tiltZ = ((float)rng.NextDouble() - 0.5f) * 0.28f;
                float scaleXZ = 0.75f + (float)rng.NextDouble() * 0.70f;
                float scaleY = 0.65f + (float)rng.NextDouble() * 1.00f;

                Basis basis = Basis.FromEuler(new Vector3(tiltX, yaw, tiltZ)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
                float shade = 0.80f + (float)rng.NextDouble() * 0.36f;

                // Layout per instance: 3x4 row-major transform (origin in cols 3,7,11) + RGBA color (12..15).
                int o = n * FloatsPerInstance;
                scratch[o + 0] = basis.Row0.X;
                scratch[o + 1] = basis.Row0.Y;
                scratch[o + 2] = basis.Row0.Z;
                scratch[o + 3] = wx;
                scratch[o + 4] = basis.Row1.X;
                scratch[o + 5] = basis.Row1.Y;
                scratch[o + 6] = basis.Row1.Z;
                scratch[o + 7] = wy - 0.03f;
                scratch[o + 8] = basis.Row2.X;
                scratch[o + 9] = basis.Row2.Y;
                scratch[o + 10] = basis.Row2.Z;
                scratch[o + 11] = wz;
                scratch[o + 12] = shade;
                scratch[o + 13] = shade;
                scratch[o + 14] = shade * 0.95f;
                scratch[o + 15] = 1.0f;
                n++;
            }

            if (n == 0) return null;
            int floatCount = n * FloatsPerInstance;
            var result = new float[floatCount];
            Buffer.BlockCopy(scratch, 0, result, 0, floatCount * sizeof(float));
            count = n;
            return result;
        }
        finally
        {
            ArrayPool<float>.Shared.Return(scratch);
        }
    }

    /*
     * Hides grass instances inside the square [mx ± half, mz ± half] in-place by
     * zeroing their 3x3 basis scale; returns true if any instance was modified.
     */
    public static bool MaskGrassBuffer(float[] buf, float mx, float mz, float half)
    {
        bool changed = false;
        int count = buf.Length / FloatsPerInstance;
        for (int i = 0; i < count; i++)
        {
            int o = i * FloatsPerInstance;
            if (Mathf.Abs(buf[o + 3] - mx) <= half && Mathf.Abs(buf[o + 11] - mz) <= half)
            {
                if (buf[o] == 0.0f && buf[o + 5] == 0.0f && buf[o + 10] == 0.0f) continue;
                buf[o + 0] = 0.0f; buf[o + 1] = 0.0f; buf[o + 2] = 0.0f;
                buf[o + 4] = 0.0f; buf[o + 5] = 0.0f; buf[o + 6] = 0.0f;
                buf[o + 8] = 0.0f; buf[o + 9] = 0.0f; buf[o + 10] = 0.0f;
                changed = true;
            }
        }
        return changed;
    }

    /*
     * Emits a single grass blade triangle with a computed face normal and UVs.
     */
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
