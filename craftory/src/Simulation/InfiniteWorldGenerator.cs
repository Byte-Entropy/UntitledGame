using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public readonly struct BiomeSample
{
    public readonly TerrainBiome Biome;
    public readonly float Harshness;
    public readonly float RidgeFactor;
    public readonly bool IsOasis;

    public BiomeSample(TerrainBiome biome, float harshness, float ridgeFactor, bool isOasis)
    {
        Biome = biome;
        Harshness = harshness;
        RidgeFactor = ridgeFactor;
        IsOasis = isOasis;
    }
}

public sealed class InfiniteWorldGenerator
{
    public const float DefaultTileSize = 2.5f;
    public const float DefaultWaterLevel = -1.5f;
    public const float VertexJitterAmount = 0.25f;
    public const float SpawnLushRadius = 175.0f;
    public const float RiteRidgeInner = 172.0f;
    public const float RiteRidgePeak = 205.0f;
    public const float RiteRidgeOuter = 245.0f;
    public const float VoronoiCellSize = 310.0f;

    public int Seed { get; }
    public float TileSize { get; }
    public float WaterLevel { get; }

    public InfiniteWorldGenerator(int seed = 1337, float tileSize = DefaultTileSize, float waterLevel = DefaultWaterLevel)
    {
        Seed = seed;
        TileSize = tileSize;
        WaterLevel = waterLevel;
    }

    public (int gx, int gz) WorldToGrid(float wx, float wz) =>
        ((int)MathF.Floor(wx / TileSize), (int)MathF.Floor(wz / TileSize));

    public (float x, float y, float z) GetVertexPosition(int vx, int vz)
    {
        float wx = vx * TileSize;
        float wz = vz * TileSize;

        float jx = (Hash01(vx, vz, Seed ^ 17) * 2.0f - 1.0f) * VertexJitterAmount * TileSize;
        float jz = (Hash01(vx, vz, Seed ^ 53) * 2.0f - 1.0f) * VertexJitterAmount * TileSize;
        wx += jx;
        wz += jz;

        float wy = SampleHeight(wx, wz);
        return (wx, wy, wz);
    }

    public BiomeSample SampleBiome(float wx, float wz)
    {
        float dist = MathF.Sqrt(wx * wx + wz * wz);

        float ridge = ComputeRiteOfPassageRidge(wx, wz, dist);
        if (dist < SpawnLushRadius)
        {
            return new BiomeSample(TerrainBiome.Plains, 0.0f, ridge, false);
        }

        float warpX = wx + Fbm(wx * 0.0045f, wz * 0.0045f, Seed + 101, 2) * 78.0f;
        float warpZ = wz + Fbm(wx * 0.0045f + 41.0f, wz * 0.0045f - 29.0f, Seed + 202, 2) * 78.0f;

        int cellX = (int)MathF.Floor(warpX / VoronoiCellSize);
        int cellZ = (int)MathF.Floor(warpZ / VoronoiCellSize);

        float bestDistSq = float.MaxValue;
        int bestCx = cellX;
        int bestCz = cellZ;
        float bestSiteX = 0f;
        float bestSiteZ = 0f;

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = cellX + dx;
                int cz = cellZ + dz;

                float rx = 0.18f + Hash01(cx, cz, Seed ^ 911) * 0.64f;
                float rz = 0.18f + Hash01(cx, cz, Seed ^ 1307) * 0.64f;
                float sx = (cx + rx) * VoronoiCellSize;
                float sz = (cz + rz) * VoronoiCellSize;

                float ddx = warpX - sx;
                float ddz = warpZ - sz;
                float dSq = ddx * ddx + ddz * ddz;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestCx = cx;
                    bestCz = cz;
                    bestSiteX = sx;
                    bestSiteZ = sz;
                }
            }
        }

        float siteDist = MathF.Sqrt(bestSiteX * bestSiteX + bestSiteZ * bestSiteZ);
        if (siteDist < SpawnLushRadius * 1.15f)
        {
            return new BiomeSample(TerrainBiome.Plains, 0.0f, ridge, false);
        }

        float radialTier = Math.Clamp((siteDist - 180.0f) / 900.0f, 0.0f, 1.0f);
        float roll = Hash01(bestCx, bestCz, Seed ^ 4409);

        if (roll < 0.075f)
        {
            return new BiomeSample(TerrainBiome.Plains, 0.15f, ridge, true);
        }

        float volcanicChance = 0.14f + radialTier * 0.34f;
        float mountainChance = 0.34f + radialTier * 0.04f;
        float saltChance = 0.30f;

        float rem = roll - 0.075f;
        if (rem < volcanicChance)
        {
            return new BiomeSample(TerrainBiome.Volcanic, 0.75f + radialTier * 0.25f, ridge, false);
        }
        rem -= volcanicChance;
        if (rem < mountainChance)
        {
            return new BiomeSample(TerrainBiome.Mountains, 0.45f + radialTier * 0.25f, ridge, false);
        }
        rem -= mountainChance;
        if (rem < saltChance)
        {
            return new BiomeSample(TerrainBiome.SaltFlats, 0.40f + radialTier * 0.20f, ridge, false);
        }

        return new BiomeSample(TerrainBiome.Plains, 0.20f * radialTier, ridge, false);
    }

    public float SampleHeight(float wx, float wz)
    {
        BiomeSample bs = SampleBiome(wx, wz);

        float nPrimary = Fbm(wx * 0.0055f, wz * 0.0055f, Seed + 11, 3);
        float nDetail = Fbm(wx * 0.022f, wz * 0.022f, Seed + 37, 2);
        float nLake = Fbm(wx * 0.0065f, wz * 0.0065f, Seed + 73, 2);

        float y = bs.Biome switch
        {
            TerrainBiome.Plains => ComputePlainsHeight(wx, wz, nPrimary, nDetail, nLake, bs.IsOasis),
            TerrainBiome.Mountains => ComputeMountainsHeight(nPrimary, nDetail),
            TerrainBiome.SaltFlats => ComputeSaltFlatsHeight(nPrimary, nDetail, nLake),
            TerrainBiome.Volcanic => ComputeVolcanicHeight(nPrimary, nDetail),
            _ => 1.5f
        };

        if (bs.RidgeFactor > 0.001f)
        {
            float crag = (1.0f - MathF.Abs(nDetail)) * 5.0f;
            y += bs.RidgeFactor * (16.5f + crag);
        }

        return y;
    }

    private float ComputePlainsHeight(float wx, float wz, float n1, float n2, float nLake, bool isOasis)
    {
        float y = 1.8f + n1 * 1.45f + n2 * 0.28f;

        if (nLake < -0.32f)
        {
            float t = SmoothStep(-0.32f, -0.66f, nLake);
            y -= t * 5.2f;
        }

        float d1 = MathF.Sqrt((wx - 58f) * (wx - 58f) + (wz - 42f) * (wz - 42f));
        if (d1 < 34f)
        {
            float t = 1.0f - SmoothStep(0f, 34f, d1);
            y -= t * t * 4.6f;
        }

        float d2 = MathF.Sqrt((wx + 66f) * (wx + 66f) + (wz + 38f) * (wz + 38f));
        if (d2 < 28f)
        {
            float t = 1.0f - SmoothStep(0f, 28f, d2);
            y -= t * t * 4.2f;
        }

        if (isOasis && nLake < -0.10f)
        {
            y -= SmoothStep(-0.10f, -0.45f, nLake) * 3.8f;
        }

        return y;
    }

    private static float ComputeMountainsHeight(float n1, float n2)
    {
        float ridge = 1.0f - MathF.Abs(n1);
        return 6.0f + MathF.Pow(ridge, 1.55f) * 36.0f + MathF.Max(0f, n2) * 5.2f;
    }

    private static float ComputeSaltFlatsHeight(float n1, float n2, float nLake)
    {
        float y = -0.75f + n2 * 0.12f;
        if (nLake < -0.22f)
        {
            y -= SmoothStep(-0.22f, -0.55f, nLake) * 2.8f;
        }
        else if (n1 > 0.42f)
        {
            y += SmoothStep(0.42f, 0.72f, n1) * 7.5f;
        }
        return y;
    }

    private static float ComputeVolcanicHeight(float n1, float n2)
    {
        float stepped = MathF.Floor(MathF.Abs(n1) * 4.5f) * 3.1f;
        float caldera = n1 < -0.24f ? (n1 + 0.24f) * 12.0f : 0.0f;
        return 3.5f + stepped + n2 * 1.8f + caldera;
    }

    private float ComputeRiteOfPassageRidge(float wx, float wz, float dist)
    {
        if (dist <= RiteRidgeInner || dist >= RiteRidgeOuter) return 0.0f;

        float band = dist < RiteRidgePeak
            ? SmoothStep(RiteRidgeInner, RiteRidgePeak, dist)
            : 1.0f - SmoothStep(RiteRidgePeak, RiteRidgeOuter, dist);

        float angle = MathF.Atan2(wz, wx);
        float[] passAngles = { 0.45f, 2.55f, -1.75f };
        float passCut = 1.0f;

        for (int i = 0; i < passAngles.Length; i++)
        {
            float diff = MathF.Abs(WrapAngle(angle - passAngles[i]));
            if (diff < 0.26f)
            {
                float cut = SmoothStep(0.05f, 0.26f, diff);
                if (cut < passCut) passCut = cut;
            }
        }

        return band * passCut;
    }

    public WorldChunkData GenerateChunk(int chunkX, int chunkZ, int chunkSize)
    {
        var chunk = new WorldChunkData(chunkX, chunkZ, chunkSize, TileSize, WaterLevel);

        int startGx = chunkX * chunkSize;
        int startGz = chunkZ * chunkSize;

        for (int lz = 0; lz <= chunkSize; lz++)
        {
            for (int lx = 0; lx <= chunkSize; lx++)
            {
                var (vx, vy, vz) = GetVertexPosition(startGx + lx, startGz + lz);
                chunk.VertexX[lx, lz] = vx;
                chunk.VertexY[lx, lz] = vy;
                chunk.VertexZ[lx, lz] = vz;
            }
        }

        for (int lz = 0; lz < chunkSize; lz++)
        {
            for (int lx = 0; lx < chunkSize; lx++)
            {
                float h00 = chunk.VertexY[lx, lz];
                float h10 = chunk.VertexY[lx + 1, lz];
                float h01 = chunk.VertexY[lx, lz + 1];
                float h11 = chunk.VertexY[lx + 1, lz + 1];

                float avg = (h00 + h10 + h01 + h11) * 0.25f;
                float minH = MathF.Min(MathF.Min(h00, h10), MathF.Min(h01, h11));
                float maxH = MathF.Max(MathF.Max(h00, h10), MathF.Max(h01, h11));
                float slope = (maxH - minH) / TileSize;

                float wx = (startGx + lx + 0.5f) * TileSize;
                float wz = (startGz + lz + 0.5f) * TileSize;
                BiomeSample bs = SampleBiome(wx, wz);

                bool isWater = avg < WaterLevel;
                WaterResource waterType = WaterResource.None;
                if (isWater)
                {
                    waterType = bs.Biome == TerrainBiome.SaltFlats ? WaterResource.Brine : WaterResource.FreshWater;
                }

                chunk.Tiles[lx, lz] = new GridTile
                {
                    CenterHeight = avg,
                    Slope = slope,
                    Biome = bs.Biome,
                    IsWater = isWater,
                    IsShoreline = false,
                    WaterType = waterType,
                    Ore = OreType.None,
                    BuildingId = 0
                };
            }
        }

        for (int lz = 0; lz < chunkSize; lz++)
        {
            for (int lx = 0; lx < chunkSize; lx++)
            {
                if (chunk.Tiles[lx, lz].IsWater) continue;
                bool touchesWater =
                    (lx > 0 && chunk.Tiles[lx - 1, lz].IsWater) ||
                    (lx < chunkSize - 1 && chunk.Tiles[lx + 1, lz].IsWater) ||
                    (lz > 0 && chunk.Tiles[lx, lz - 1].IsWater) ||
                    (lz < chunkSize - 1 && chunk.Tiles[lx, lz + 1].IsWater);
                if (touchesWater) chunk.Tiles[lx, lz].IsShoreline = true;
            }
        }

        PopulateChunkDeposits(chunk, startGx, startGz, chunkSize);
        return chunk;
    }

    private void PopulateChunkDeposits(WorldChunkData chunk, int startGx, int startGz, int chunkSize)
    {
        if (chunk.ChunkX == 0 && chunk.ChunkZ == 0)
        {
            TryPlaceChunkDeposit(chunk, startGx, startGz, 10, 8, OreType.Ilmenite);
            TryPlaceChunkDeposit(chunk, startGx, startGz, 20, 14, OreType.Coal);
            return;
        }
        if (chunk.ChunkX == -1 && chunk.ChunkZ == 0)
        {
            TryPlaceChunkDeposit(chunk, startGx, startGz, 22, 12, OreType.Silicon);
            return;
        }

        float chance = Hash01(chunk.ChunkX, chunk.ChunkZ, Seed ^ 7129);
        if (chance > 0.42f) return;

        int lx = 4 + (int)(Hash01(chunk.ChunkX, chunk.ChunkZ, Seed ^ 8231) * (chunkSize - 8));
        int lz = 4 + (int)(Hash01(chunk.ChunkX, chunk.ChunkZ, Seed ^ 9311) * (chunkSize - 8));

        GridTile tile = chunk.Tiles[lx, lz];
        if (tile.IsWater || tile.Slope > 0.75f) return;

        OreType[] pool = MineralDeposit.GetBiomeMinerals(tile.Biome);
        int idx = (int)(Hash01(chunk.ChunkX, chunk.ChunkZ, Seed ^ 10457) * pool.Length) % pool.Length;
        TryPlaceChunkDeposit(chunk, startGx, startGz, lx, lz, pool[idx]);
    }

    private void TryPlaceChunkDeposit(WorldChunkData chunk, int startGx, int startGz, int lx, int lz, OreType ore)
    {
        if (lx < 0 || lx >= chunk.ChunkSize || lz < 0 || lz >= chunk.ChunkSize) return;
        ref GridTile tile = ref chunk.Tiles[lx, lz];
        if (tile.IsWater) return;

        int gx = startGx + lx;
        int gz = startGz + lz;
        float wx = (gx + 0.5f) * TileSize;
        float wz = (gz + 0.5f) * TileSize;
        float wy = SampleHeight(wx, wz);

        int id = MakeDepositId(gx, gz);
        tile.Ore = ore;
        chunk.Deposits.Add(new MineralDeposit(id, ore, tile.Biome, gx, gz, wx, wy, wz));
    }

    private static int MakeDepositId(int gx, int gz)
    {
        unchecked
        {
            int h = gx * 73856093 ^ gz * 19349663;
            return (h & 0x3FFFFFFF) + 1;
        }
    }

    private static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    private static float Fbm(float x, float z, int seed, int octaves)
    {
        float sum = 0.0f;
        float amp = 0.5f;
        float freq = 1.0f;
        float norm = 0.0f;

        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise2D(x * freq, z * freq, seed + i * 1013) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }

        return (sum / norm) * 2.0f - 1.0f;
    }

    private static float ValueNoise2D(float x, float z, int seed)
    {
        int x0 = (int)MathF.Floor(x);
        int z0 = (int)MathF.Floor(z);
        float tx = x - x0;
        float tz = z - z0;

        float sx = tx * tx * (3.0f - 2.0f * tx);
        float sz = tz * tz * (3.0f - 2.0f * tz);

        float v00 = Hash01(x0, z0, seed);
        float v10 = Hash01(x0 + 1, z0, seed);
        float v01 = Hash01(x0, z0 + 1, seed);
        float v11 = Hash01(x0 + 1, z0 + 1, seed);

        float ix0 = v00 + (v10 - v00) * sx;
        float ix1 = v01 + (v11 - v01) * sx;
        return ix0 + (ix1 - ix0) * sz;
    }

    public static float Hash01(int x, int z, int salt)
    {
        unchecked
        {
            int h = x * 374761393 + z * 668265263 + salt * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7FFFFFFF) / (float)0x7FFFFFFF;
        }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
