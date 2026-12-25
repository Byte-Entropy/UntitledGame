using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Fixed-size bounded island terrain grid storing vertex heights, GridTile metadata, and MineralDeposits.
 * Used for bounded-map generation, unit tests, and grid-to-world height/coordinate queries.
 */
public sealed class WorldGrid
{
    public const float DefaultWaterLevel = -1.5f;

    public int Width { get; }
    public int Height { get; }
    public float TileSize { get; }
    public float VertexJitterAmount { get; }
    public float WaterLevel { get; }

    private readonly float[,] _vertexHeights;
    private readonly GridTile[,] _tiles;
    private readonly List<MineralDeposit> _deposits = new();
    private readonly Dictionary<int, MineralDeposit> _depositsById = new();

    public IReadOnlyList<MineralDeposit> Deposits => _deposits;

    /*
     * Allocates a bounded Width x Height terrain grid with (Width+1) x (Height+1) height vertices.
     */
    public WorldGrid(
        int width,
        int height,
        float tileSize = 2.5f,
        float vertexJitterAmount = 0.26f,
        float waterLevel = DefaultWaterLevel)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
        TileSize = tileSize;
        VertexJitterAmount = vertexJitterAmount;
        WaterLevel = waterLevel;

        _vertexHeights = new float[width + 1, height + 1];
        _tiles = new GridTile[width, height];
    }

    /*
     * Returns true if integer grid coordinates (x, z) lie within [0, Width) x [0, Height).
     */
    public bool InBounds(int x, int z) => x >= 0 && x < Width && z >= 0 && z < Height;

    /*
     * Returns a value copy of the GridTile at (x, z).
     */
    public GridTile GetTile(int x, int z) => _tiles[x, z];

    /*
     * Returns a mutable reference to the GridTile at (x, z) for in-place updates (e.g. BuildingId).
     */
    public ref GridTile GetTileRef(int x, int z) => ref _tiles[x, z];

    /*
     * Looks up a registered MineralDeposit by its unique ID, or null if not found.
     */
    public MineralDeposit? GetDepositById(int id) => _depositsById.GetValueOrDefault(id);

    /*
     * Computes normalized radial distance from the island center (0 at center, ~1 at island edge).
     */
    public float GetNormalizedIslandRadius(float worldX, float worldZ)
    {
        float halfW = Width * TileSize * 0.5f;
        float halfH = Height * TileSize * 0.5f;
        float nx = (worldX - halfW) / halfW;
        float nz = (worldZ - halfH) / halfH;
        return MathF.Sqrt(nx * nx + nz * nz);
    }

    /*
     * Returns the stored elevation at vertex (vx, vz), clamping indices to valid grid bounds.
     */
    public float GetVertexHeight(int vx, int vz)
    {
        int cx = Math.Clamp(vx, 0, Width);
        int cz = Math.Clamp(vz, 0, Height);
        return _vertexHeights[cx, cz];
    }

    /*
     * Returns the world-space (x, y, z) position of vertex (vx, vz), applying deterministic XZ jitter
     * to interior vertices for a low-poly faceted look while keeping perimeter edges aligned.
     */
    public (float x, float y, float z) GetVertexPosition(int vx, int vz)
    {
        float baseX = vx * TileSize;
        float baseZ = vz * TileSize;

        if (vx > 0 && vx < Width && vz > 0 && vz < Height)
        {
            float jx = (Hash01(vx, vz, 17) * 2.0f - 1.0f) * VertexJitterAmount * TileSize;
            float jz = (Hash01(vx, vz, 53) * 2.0f - 1.0f) * VertexJitterAmount * TileSize;
            baseX += jx;
            baseZ += jz;
        }

        return (baseX, _vertexHeights[vx, vz], baseZ);
    }

    /*
     * Bilinearly interpolates terrain height at arbitrary world coordinates (worldX, worldZ).
     */
    public float SampleHeightAtWorld(float worldX, float worldZ)
    {
        float fx = Math.Clamp(worldX / TileSize, 0f, Width - 0.001f);
        float fz = Math.Clamp(worldZ / TileSize, 0f, Height - 0.001f);

        int x0 = (int)MathF.Floor(fx);
        int z0 = (int)MathF.Floor(fz);
        float tx = fx - x0;
        float tz = fz - z0;

        float h00 = _vertexHeights[x0, z0];
        float h10 = _vertexHeights[x0 + 1, z0];
        float h01 = _vertexHeights[x0, z0 + 1];
        float h11 = _vertexHeights[x0 + 1, z0 + 1];

        float hx0 = h00 + (h10 - h00) * tx;
        float hx1 = h01 + (h11 - h01) * tx;
        return hx0 + (hx1 - hx0) * tz;
    }

    /*
     * Converts world (worldX, worldZ) coordinates into integer grid cell indices (x, z).
     */
    public (int x, int z) WorldToGrid(float worldX, float worldZ)
    {
        int gx = (int)MathF.Floor(worldX / TileSize);
        int gz = (int)MathF.Floor(worldZ / TileSize);
        return (gx, gz);
    }

    /*
     * Converts grid cell (x, z) to its world-space center (x, y, z) with interpolated ground height.
     */
    public (float x, float y, float z) GridToWorldCenter(int x, int z)
    {
        float wx = (x + 0.5f) * TileSize;
        float wz = (z + 0.5f) * TileSize;
        float wy = SampleHeightAtWorld(wx, wz);
        return (wx, wy, wz);
    }

    /*
     * Populates vertex heights and GridTile metadata for a four-biome island (Plains core surrounded by
     * Mountains, SaltFlats, and Volcanic lobes) with inland valley lakes, coastal drop-off, and shorelines.
     */
    public void GenerateFourBiomeWorld(
        Func<float, float, float> primaryNoise,
        Func<float, float, float> detailNoise,
        Func<float, float, float> warpNoise,
        Func<float, float, float> lakeNoise,
        float maxHillHeight = 18.0f)
    {
        float halfW = Width * 0.5f;
        float halfH = Height * 0.5f;

        (float nx, float nz, float radius, float depth)[] valleyLakes =
        {
            (0.14f, 0.08f, 0.095f, 4.6f),
            (-0.16f, -0.10f, 0.085f, 4.4f),
            (0.03f, -0.22f, 0.075f, 4.0f),
            (0.36f, 0.24f, 0.110f, 3.8f),
            (-0.34f, 0.18f, 0.080f, 4.2f)
        };

        for (int vz = 0; vz <= Height; vz++)
        {
            for (int vx = 0; vx <= Width; vx++)
            {
                var (wPlains, wMountains, wSalt, wVolcanic) = ComputeBiomeWeights(vx, vz, halfW, halfH, warpNoise);

                float n1 = primaryNoise(vx, vz);
                float n2 = detailNoise(vx, vz);

                float hPlains = 1.8f + n1 * 1.1f + n2 * 0.24f;

                float ridge = 1.0f - MathF.Abs(n1);
                float hMountains = 6.2f + MathF.Pow(ridge, 1.6f) * (maxHillHeight * 2.2f) + MathF.Max(0f, n2) * 4.0f;

                float hSalt = -0.85f + n2 * 0.10f + MathF.Min(0f, n1) * 0.65f;

                float crater = n1 < -0.22f ? (n1 + 0.22f) * 8.0f : 0.0f;
                float stepped = MathF.Floor(MathF.Abs(n1) * 4.0f) * 2.4f;
                float hVolcanic = 3.2f + stepped + n2 * 1.5f + crater;

                float y =
                    wPlains * hPlains +
                    wMountains * hMountains +
                    wSalt * hSalt +
                    wVolcanic * hVolcanic;

                float nx = (vx - halfW) / halfW;
                float nz = (vz - halfH) / halfH;

                float ln = lakeNoise(vx, vz);
                if (ln < -0.34f && (wPlains + wSalt) > 0.45f)
                {
                    float basinT = SmoothStep(-0.34f, -0.68f, ln);
                    y -= basinT * 5.2f * (wPlains + wSalt);
                }

                for (int i = 0; i < valleyLakes.Length; i++)
                {
                    float dx = nx - valleyLakes[i].nx;
                    float dz = nz - valleyLakes[i].nz;
                    float d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d < valleyLakes[i].radius)
                    {
                        float t = 1.0f - SmoothStep(0.0f, valleyLakes[i].radius, d);
                        y -= t * t * valleyLakes[i].depth;
                    }
                }

                float warpDist = MathF.Sqrt(
                    (nx + warpNoise(vx, vz) * 0.06f) * (nx + warpNoise(vx, vz) * 0.06f) +
                    (nz + warpNoise(vx + 211f, vz - 137f) * 0.06f) * (nz + warpNoise(vx + 211f, vz - 137f) * 0.06f)
                );

                // Carve coastal beach shelf (0.72..0.86) and deep ocean floor (0.86..0.96) around island edge.
                if (warpDist > 0.72f)
                {
                    float beachT = SmoothStep(0.72f, 0.86f, warpDist);
                    float dropT = SmoothStep(0.86f, 0.96f, warpDist);
                    float beachTarget = WaterLevel - 0.65f;
                    float deepFloor = WaterLevel - 13.5f;

                    y = y + (beachTarget - y) * beachT;
                    y = y + (deepFloor - y) * dropT;
                }

                _vertexHeights[vx, vz] = y;
            }
        }

        for (int z = 0; z < Height; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                float h00 = _vertexHeights[x, z];
                float h10 = _vertexHeights[x + 1, z];
                float h01 = _vertexHeights[x, z + 1];
                float h11 = _vertexHeights[x + 1, z + 1];

                float avg = (h00 + h10 + h01 + h11) * 0.25f;
                float minH = MathF.Min(MathF.Min(h00, h10), MathF.Min(h01, h11));
                float maxH = MathF.Max(MathF.Max(h00, h10), MathF.Max(h01, h11));
                float slope = (maxH - minH) / TileSize;

                var (wPlains, wMountains, wSalt, wVolcanic) = ComputeBiomeWeights(x + 0.5f, z + 0.5f, halfW, halfH, warpNoise);
                TerrainBiome biome = PickDominantBiome(wPlains, wMountains, wSalt, wVolcanic);

                bool isWater = avg < WaterLevel;
                WaterResource waterType = WaterResource.None;
                if (isWater)
                {
                    waterType = biome == TerrainBiome.SaltFlats ? WaterResource.Brine : WaterResource.FreshWater;
                }

                _tiles[x, z] = new GridTile
                {
                    CenterHeight = avg,
                    Slope = slope,
                    Biome = biome,
                    IsWater = isWater,
                    IsShoreline = false,
                    WaterType = waterType,
                    Ore = OreType.None,
                    BuildingId = 0
                };
            }
        }

        // Second pass: flag dry tiles orthogonally adjacent to water as shorelines for WaterPump placement.
        for (int z = 1; z < Height - 1; z++)
        {
            for (int x = 1; x < Width - 1; x++)
            {
                if (_tiles[x, z].IsWater) continue;

                bool touchesWater =
                    _tiles[x - 1, z].IsWater ||
                    _tiles[x + 1, z].IsWater ||
                    _tiles[x, z - 1].IsWater ||
                    _tiles[x, z + 1].IsWater;

                if (touchesWater)
                {
                    _tiles[x, z].IsShoreline = true;
                }
            }
        }
    }

    /*
     * Deterministically scatters nodesPerMineral deposits of every biome's ore types across valid dry tiles,
     * enforcing minimum 38 m spacing and excluding the central spawn area and outer coast.
     */
    public void GenerateMineralDeposits(int seed, int nodesPerMineral = 2)
    {
        _deposits.Clear();
        _depositsById.Clear();

        var rng = new Random(seed ^ 0x51A7F3);
        int nextId = 1;
        const float minNodeSpacingSq = 38.0f * 38.0f;

        TerrainBiome[] biomes =
        {
            TerrainBiome.Plains,
            TerrainBiome.Mountains,
            TerrainBiome.SaltFlats,
            TerrainBiome.Volcanic
        };

        var candidatesByBiome = new Dictionary<TerrainBiome, List<(int gx, int gz)>>();
        // Fisher-Yates shuffle each biome's candidate list for uniform seeded distribution.
        foreach (TerrainBiome b in biomes)
        {
            candidatesByBiome[b] = new List<(int, int)>();
        }

        int centerX = Width / 2;
        int centerZ = Height / 2;

        for (int z = 24; z < Height - 24; z += 3)
        {
            for (int x = 24; x < Width - 24; x += 3)
            {
                if (Math.Abs(x - centerX) < 7 && Math.Abs(z - centerZ) < 7) continue;

                GridTile tile = _tiles[x, z];
                if (tile.IsWater || tile.Slope > 0.72f) continue;

                var (wx, _, wz) = GridToWorldCenter(x, z);
                if (GetNormalizedIslandRadius(wx, wz) > 0.72f) continue;

                candidatesByBiome[tile.Biome].Add((x, z));
            }
        }

        // Fisher-Yates shuffle each biome's candidate list for uniform seeded distribution.
        foreach (TerrainBiome b in biomes)
        {
            var list = candidatesByBiome[b];
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        foreach (TerrainBiome biome in biomes)
        {
            OreType[] minerals = MineralDeposit.GetBiomeMinerals(biome);
            var candidates = candidatesByBiome[biome];
            int cursor = 0;

            foreach (OreType ore in minerals)
            {
                int placed = 0;
                while (placed < nodesPerMineral && cursor < candidates.Count)
                {
                    var (gx, gz) = candidates[cursor++];
                    if (_tiles[gx, gz].Ore != OreType.None) continue;

                    var (wx, _, wz) = GridToWorldCenter(gx, gz);
                    if (!IsFarEnoughFromDeposits(wx, wz, minNodeSpacingSq)) continue;

                    AddDeposit(ref nextId, gx, gz, ore);
                    placed++;
                }
            }
        }
    }

    /*
     * Returns true if world position (wx, wz) is at least sqrt(minDistSq) meters from all placed deposits.
     */
    private bool IsFarEnoughFromDeposits(float wx, float wz, float minDistSq)
    {
        for (int i = 0; i < _deposits.Count; i++)
        {
            float dx = _deposits[i].WorldX - wx;
            float dz = _deposits[i].WorldZ - wz;
            if (dx * dx + dz * dz < minDistSq) return false;
        }
        return true;
    }

    /*
     * Registers a new MineralDeposit at grid cell (gx, gz), updating both tile metadata and lookup collections.
     */
    private void AddDeposit(ref int nextId, int gx, int gz, OreType ore)
    {
        ref GridTile tile = ref _tiles[gx, gz];
        tile.Ore = ore;

        var (wx, wy, wz) = GridToWorldCenter(gx, gz);
        var deposit = new MineralDeposit(nextId++, ore, tile.Biome, gx, gz, wx, wy, wz);
        _deposits.Add(deposit);
        _depositsById[deposit.Id] = deposit;
    }

    /*
     * Computes normalized weights for the four island biomes at vertex (vx, vz):
     * central Plains basin transitioning radially into three 120-degree directional lobes.
     */
    private static (float plains, float mountains, float salt, float volcanic) ComputeBiomeWeights(
        float vx,
        float vz,
        float halfW,
        float halfH,
        Func<float, float, float> warpNoise)
    {
        float nx = (vx - halfW) / halfW;
        float nz = (vz - halfH) / halfH;

        float wx = nx + warpNoise(vx, vz) * 0.14f;
        float wz = nz + warpNoise(vx + 317.0f, vz - 191.0f) * 0.14f;

        float radial = MathF.Sqrt(wx * wx + wz * wz);
        float wPlains = 1.0f - SmoothStep(0.24f, 0.38f, radial);
        float outer = 1.0f - wPlains;

        float angle = MathF.Atan2(wz, wx);

        float lMountains = DirectionalLobe(angle, -MathF.PI * 0.5f);
        float lSalt = DirectionalLobe(angle, MathF.PI / 6.0f);
        float lVolcanic = DirectionalLobe(angle, 5.0f * MathF.PI / 6.0f);

        float lobeSum = lMountains + lSalt + lVolcanic;
        if (lobeSum < 0.0001f)
        {
            return (1.0f, 0.0f, 0.0f, 0.0f);
        }

        float wMountains = outer * (lMountains / lobeSum);
        float wSalt = outer * (lSalt / lobeSum);
        float wVolcanic = outer * (lVolcanic / lobeSum);

        return (wPlains, wMountains, wSalt, wVolcanic);
    }

    /*
     * Evaluates a raised-cosine angular lobe centered on targetAngle for partitioning outer biomes.
     */
    private static float DirectionalLobe(float angle, float targetAngle)
    {
        float cosDiff = MathF.Cos(angle - targetAngle);
        float mapped = Math.Clamp((cosDiff + 0.35f) / 1.35f, 0.0f, 1.0f);
        return MathF.Pow(mapped, 4.2f);
    }

    /*
     * Returns the TerrainBiome with the largest blend weight among the four biome weights.
     */
    private static TerrainBiome PickDominantBiome(float plains, float mountains, float salt, float volcanic)
    {
        TerrainBiome best = TerrainBiome.Plains;
        float maxW = plains;

        if (mountains > maxW) { maxW = mountains; best = TerrainBiome.Mountains; }
        if (salt > maxW) { maxW = salt; best = TerrainBiome.SaltFlats; }
        if (volcanic > maxW) { best = TerrainBiome.Volcanic; }

        return best;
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
