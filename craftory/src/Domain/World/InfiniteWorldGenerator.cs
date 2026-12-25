using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Result of sampling biome distribution at a world (x, z) coordinate,
 * including dominant biome, environmental harshness, Rite-of-Passage ridge factor, and oasis flag.
 */
public readonly struct BiomeSample
{
    public readonly TerrainBiome Biome;
    public readonly float Harshness;
    public readonly float RidgeFactor;
    public readonly bool IsOasis;

    /*
     * Constructs an immutable biome sample for terrain generation and visual tinting.
     */
    public BiomeSample(TerrainBiome biome, float harshness, float ridgeFactor, bool isOasis)
    {
        Biome = biome;
        Harshness = harshness;
        RidgeFactor = ridgeFactor;
        IsOasis = isOasis;
    }
}

/*
 * Deterministic infinite world generator (pure C#).
 * Maps world (x, z) to radial progression biomes around Spawn Basin (0, 0),
 * the Rite-of-Passage ridge, terraced terrain height, water basins, and ore deposits.
 * Safe to invoke concurrently from background chunk worker threads in WorldTerrainView.
 */
public sealed class InfiniteWorldGenerator
{
    public const float DefaultTileSize = 2.5f;
    public const float DefaultWaterLevel = 0.25f;
    public const float VertexJitterAmount = 0.24f;
    public const float SpawnLushRadius = 175.0f;
    public const float RiteRidgeInner = 172.0f;
    public const float RiteRidgePeak = 212.0f;
    public const float RiteRidgeOuter = 262.0f;
    public const float VoronoiCellSize = 310.0f;
    public const float BiomeBlendSharpness = 0.022f;

    private static readonly float[] RitePassAngles = { 0.45f, 2.55f, -1.75f };

    public int Seed { get; }
    public float TileSize { get; }
    public float WaterLevel { get; }

    /*
     * Initializes the deterministic world generator with a seed, tile size (meters), and water elevation.
     */
    public InfiniteWorldGenerator(int seed = 1337, float tileSize = DefaultTileSize, float waterLevel = DefaultWaterLevel)
    {
        Seed = seed;
        TileSize = tileSize;
        WaterLevel = waterLevel;
    }

    /*
     * Converts world (wx, wz) coordinates into integer grid cell coordinates (gx, gz).
     */
    public (int gx, int gz) WorldToGrid(float wx, float wz) =>
        ((int)MathF.Floor(wx / TileSize), (int)MathF.Floor(wz / TileSize));

    /* Returns the jittered low-poly terrain vertex world position for integer vertex coords. */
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

    /*
     * Returns the dominant BiomeSample at world (wx, wz) after Voronoi blending and spawn-basin override.
     */
    public BiomeSample SampleBiome(float wx, float wz)
    {
        EvaluateBlendedBiomes(wx, wz, out _, out _, out _, out _, out BiomeSample dominant);
        return dominant;
    }

    /*
     * Evaluates deterministic terrain height Y at world (wx, wz) by blending all four biome heightfields
     * and adding the Rite-of-Passage mountain ring ridge when present.
     */
    public float SampleHeight(float wx, float wz)
    {
        EvaluateBlendedBiomes(
            wx, wz,
            out float wPlains,
            out float wMountains,
            out float wSalt,
            out float wVolcanic,
            out BiomeSample dominant);

        float nPrimary = Fbm(wx * 0.0055f, wz * 0.0055f, Seed + 11, 3);
        float nDetail = Fbm(wx * 0.022f, wz * 0.022f, Seed + 37, 2);
        float nLake = Fbm(wx * 0.0065f, wz * 0.0065f, Seed + 73, 2);

        float hPlains = ComputePlainsHeight(wx, wz, nPrimary, nDetail, nLake, dominant.IsOasis);
        float hMountains = ComputeMountainsHeight(nPrimary, nDetail);
        float hSalt = ComputeSaltFlatsHeight(nPrimary, nDetail, nLake);
        float hVolcanic = ComputeVolcanicHeight(nPrimary, nDetail);

        float y =
            wPlains * hPlains +
            wMountains * hMountains +
            wSalt * hSalt +
            wVolcanic * hVolcanic;

        if (dominant.RidgeFactor > 0.001f)
        {
            float crag = (1.0f - MathF.Abs(nDetail)) * 3.5f;
            y += dominant.RidgeFactor * (13.5f + crag);
        }

        return y;
    }

    /*
     * Computes normalized biome blend weights and dominant BiomeSample at (wx, wz) using
     * domain-warped 3x3 Voronoi cell sampling with exponential distance falloff, overridden near spawn.
     */
    private void EvaluateBlendedBiomes(
        float wx,
        float wz,
        out float wPlains,
        out float wMountains,
        out float wSalt,
        out float wVolcanic,
        out BiomeSample dominant)
    {
        float dist = MathF.Sqrt(wx * wx + wz * wz);
        float ridge = ComputeRiteOfPassageRidge(wx, wz, dist);

        // Keep the central SpawnLushRadius guaranteed Plains so early-game progression is safe.
        float spawnBlend = 1.0f - SmoothStep(SpawnLushRadius - 30.0f, SpawnLushRadius + 45.0f, dist);
        if (spawnBlend >= 0.999f)
        {
            wPlains = 1.0f;
            wMountains = 0.0f;
            wSalt = 0.0f;
            wVolcanic = 0.0f;
            dominant = new BiomeSample(TerrainBiome.Plains, 0.0f, ridge, false);
            return;
        }

        // Domain-warp world coords before Voronoi lookup to break up straight geometric cell borders.
        float warpX = wx + Fbm(wx * 0.0042f, wz * 0.0042f, Seed + 101, 2) * 72.0f;
        float warpZ = wz + Fbm(wx * 0.0042f + 41.0f, wz * 0.0042f - 29.0f, Seed + 202, 2) * 72.0f;

        int cellX = (int)MathF.Floor(warpX / VoronoiCellSize);
        int cellZ = (int)MathF.Floor(warpZ / VoronoiCellSize);

        float accP = 0f, accM = 0f, accS = 0f, accV = 0f;
        float totalW = 0f;
        float bestDist = float.MaxValue;
        BiomeSample bestCell = new(TerrainBiome.Plains, 0f, ridge, false);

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
                float d = MathF.Sqrt(ddx * ddx + ddz * ddz);

                BiomeSample cellSample = ClassifyVoronoiCell(cx, cz, sx, sz, ridge);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestCell = cellSample;
                }

                float w = MathF.Exp(-d * BiomeBlendSharpness);
                totalW += w;

                switch (cellSample.Biome)
                {
                    case TerrainBiome.Plains: accP += w; break;
                    case TerrainBiome.Mountains: accM += w; break;
                    case TerrainBiome.SaltFlats: accS += w; break;
                    case TerrainBiome.Volcanic: accV += w; break;
                }
            }
        }

        if (totalW > 0.00001f)
        {
            accP /= totalW;
            accM /= totalW;
            accS /= totalW;
            accV /= totalW;
        }
        else
        {
            accP = 1.0f;
        }

        float outer = 1.0f - spawnBlend;
        wPlains = spawnBlend + outer * accP;
        wMountains = outer * accM;
        wSalt = outer * accS;
        wVolcanic = outer * accV;

        TerrainBiome domBiome = TerrainBiome.Plains;
        float maxW = wPlains;
        if (wMountains > maxW) { maxW = wMountains; domBiome = TerrainBiome.Mountains; }
        if (wSalt > maxW) { maxW = wSalt; domBiome = TerrainBiome.SaltFlats; }
        if (wVolcanic > maxW) { domBiome = TerrainBiome.Volcanic; }

        dominant = new BiomeSample(domBiome, bestCell.Harshness * outer, ridge, bestCell.IsOasis && domBiome == TerrainBiome.Plains);
    }

    /*
     * Assigns a deterministic biome, harshness, and oasis flag to a Voronoi cell (cx, cz),
     * ramping volcanic/mountain probability outward from the spawn basin.
     */
    private BiomeSample ClassifyVoronoiCell(int cx, int cz, float sx, float sz, float ridge)
    {
        float siteDist = MathF.Sqrt(sx * sx + sz * sz);
        if (siteDist < SpawnLushRadius * 1.15f)
        {
            return new BiomeSample(TerrainBiome.Plains, 0.0f, ridge, false);
        }

        float radialTier = Math.Clamp((siteDist - 180.0f) / 900.0f, 0.0f, 1.0f);
        float roll = Hash01(cx, cz, Seed ^ 4409);

        if (roll < 0.075f)
        {
            return new BiomeSample(TerrainBiome.Plains, 0.15f, ridge, true);
        }

        float volcanicChance = 0.14f + radialTier * 0.34f;
        float mountainChance = 0.34f + radialTier * 0.04f;
        float saltChance = 0.30f;

        float rem = roll - 0.075f;
        if (rem < volcanicChance)
            return new BiomeSample(TerrainBiome.Volcanic, 0.75f + radialTier * 0.25f, ridge, false);
        rem -= volcanicChance;
        if (rem < mountainChance)
            return new BiomeSample(TerrainBiome.Mountains, 0.45f + radialTier * 0.25f, ridge, false);
        rem -= mountainChance;
        if (rem < saltChance)
            return new BiomeSample(TerrainBiome.SaltFlats, 0.40f + radialTier * 0.20f, ridge, false);

        return new BiomeSample(TerrainBiome.Plains, 0.20f * radialTier, ridge, false);
    }

    /*
     * Evaluates Plains biome height with procedural lakes, three guaranteed starter ponds near spawn,
     * oasis depressions, and a flat dry safety pad around (0, 0).
     */
    private float ComputePlainsHeight(float wx, float wz, float n1, float n2, float nLake, bool isOasis)
    {
        float y = 1.65f + n1 * 1.45f + n2 * 0.28f;

        if (nLake < -0.14f)
        {
            float t = SmoothStep(-0.14f, -0.52f, nLake);
            y -= t * 4.8f;
        }

        // Carve three fixed freshwater ponds near spawn so WaterPumps are always reachable in Era 0.
        float d1 = MathF.Sqrt((wx - 48f) * (wx - 48f) + (wz - 34f) * (wz - 34f));
        if (d1 < 36f)
        {
            float t = 1.0f - SmoothStep(0f, 36f, d1);
            y -= t * t * 4.8f;
        }

        float d2 = MathF.Sqrt((wx + 56f) * (wx + 56f) + (wz + 32f) * (wz + 32f));
        if (d2 < 32f)
        {
            float t = 1.0f - SmoothStep(0f, 32f, d2);
            y -= t * t * 4.4f;
        }

        float d3 = MathF.Sqrt((wx + 36f) * (wx + 36f) + (wz - 48f) * (wz - 48f));
        if (d3 < 26f)
        {
            float t = 1.0f - SmoothStep(0f, 26f, d3);
            y -= t * t * 4.0f;
        }

        if (isOasis && nLake < -0.05f)
        {
            y -= SmoothStep(-0.05f, -0.40f, nLake) * 4.0f;
        }

        // Keep the immediate spawn point (radius 22m) safely above WaterLevel.
        float spawnDist = MathF.Sqrt(wx * wx + wz * wz);
        if (spawnDist < 22f)
        {
            float safe = 1.0f - SmoothStep(10f, 22f, spawnDist);
            y = MathF.Max(y, 1.55f * safe + y * (1.0f - safe));
        }

        return y;
    }

    /*
     * Evaluates Mountains biome height using ridged absolute-noise peaks (up to ~38 m).
     */
    private static float ComputeMountainsHeight(float n1, float n2)
    {
        float ridge = 1.0f - MathF.Abs(n1);
        return 4.5f + MathF.Pow(ridge, 1.75f) * 30.0f + MathF.Max(0f, n2) * 3.8f;
    }

    /*
     * Evaluates SaltFlats biome height: flat alkaline pans punctuated by brine basins and salt mesas.
     */
    private static float ComputeSaltFlatsHeight(float n1, float n2, float nLake)
    {
        float y = 0.85f + n2 * 0.14f;
        if (nLake < -0.10f)
        {
            y -= SmoothStep(-0.10f, -0.48f, nLake) * 2.8f;
        }
        else if (n1 > 0.42f)
        {
            y += SmoothStep(0.42f, 0.72f, n1) * 6.0f;
        }
        return y;
    }

    /*
     * Evaluates Volcanic biome height: terraced basalt shelves with sunken caldera depressions.
     */
    private static float ComputeVolcanicHeight(float n1, float n2)
    {
        float terraces = MathF.Abs(n1) * 11.5f + MathF.Sin(MathF.Abs(n1) * 12.0f) * 0.6f;
        float caldera = n1 < -0.24f ? (n1 + 0.24f) * 9.5f : 0.0f;
        return 3.0f + terraces + n2 * 1.4f + caldera;
    }

    /*
     * Computes the [0, 1] elevation factor for the circular Rite-of-Passage mountain ring around spawn,
     * carving three traversable mountain passes at RitePassAngles.
     */
    private float ComputeRiteOfPassageRidge(float wx, float wz, float dist)
    {
        if (dist <= RiteRidgeInner || dist >= RiteRidgeOuter) return 0.0f;

        float band = dist < RiteRidgePeak
            ? SmoothStep(RiteRidgeInner, RiteRidgePeak, dist)
            : 1.0f - SmoothStep(RiteRidgePeak, RiteRidgeOuter, dist);

        float angle = MathF.Atan2(wz, wx);
        float passCut = 1.0f;

        for (int i = 0; i < RitePassAngles.Length; i++)
        {
            float diff = MathF.Abs(WrapAngle(angle - RitePassAngles[i]));
            if (diff < 0.28f)
            {
                float cut = SmoothStep(0.06f, 0.28f, diff);
                if (cut < passCut) passCut = cut;
            }
        }

        return band * passCut;
    }

    /*
     * Generates a complete WorldChunkData at chunk coordinates (chunkX, chunkZ):
     * jittered vertices, tile slopes/water/shorelines, and deterministic mineral deposits.
     */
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

    /*
     * Populates ore deposits in a chunk: guarantees starter Ilmenite, Coal, and Silicon near spawn,
     * and spawns at most one biome-appropriate deposit in ~42% of outer chunks.
     */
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

    /*
     * Places a single MineralDeposit on a dry tile within the chunk and tags the tile's Ore field.
     */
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

    /*
     * Computes a deterministic positive 30-bit deposit ID from global grid coordinates (gx, gz).
     */
    private static int MakeDepositId(int gx, int gz)
    {
        unchecked
        {
            int h = gx * 73856093 ^ gz * 19349663;
            return (h & 0x3FFFFFFF) + 1;
        }
    }

    /*
     * Wraps an angle in radians into the [-PI, PI] interval for shortest angular difference checks.
     */
    private static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    /*
     * Computes multi-octave fractal Brownian motion (fBm) value noise normalized to [-1, 1].
     */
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

    /*
     * Evaluates smooth Hermite-interpolated 2D value noise in [0, 1] from integer lattice hashes.
     */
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

    /*
     * Fast deterministic spatial hash mapping integer (x, z, salt) to a uniform float in [0, 1].
     */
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

    /*
     * Standard cubic Hermite smoothstep mapping x from [edge0, edge1] smoothly into [0, 1].
     */
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
