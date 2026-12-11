using System;

namespace Craftory.Simulation;

public sealed class WorldGrid
{
    public int Width { get; }
    public int Height { get; }
    public float TileSize { get; }
    public float VertexJitterAmount { get; }

    private readonly float[,] _vertexHeights;
    private readonly GridTile[,] _tiles;

    public WorldGrid(int width, int height, float tileSize = 2.5f, float vertexJitterAmount = 0.26f)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
        TileSize = tileSize;
        VertexJitterAmount = vertexJitterAmount;

        _vertexHeights = new float[width + 1, height + 1];
        _tiles = new GridTile[width, height];
    }

    public bool InBounds(int x, int z) => x >= 0 && x < Width && z >= 0 && z < Height;

    public GridTile GetTile(int x, int z) => _tiles[x, z];

    public ref GridTile GetTileRef(int x, int z) => ref _tiles[x, z];

    public float GetVertexHeight(int vx, int vz)
    {
        int cx = Math.Clamp(vx, 0, Width);
        int cz = Math.Clamp(vz, 0, Height);
        return _vertexHeights[cx, cz];
    }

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

    public (int x, int z) WorldToGrid(float worldX, float worldZ)
    {
        int gx = (int)MathF.Floor(worldX / TileSize);
        int gz = (int)MathF.Floor(worldZ / TileSize);
        return (gx, gz);
    }

    public (float x, float y, float z) GridToWorldCenter(int x, int z)
    {
        float wx = (x + 0.5f) * TileSize;
        float wz = (z + 0.5f) * TileSize;
        float wy = SampleHeightAtWorld(wx, wz);
        return (wx, wy, wz);
    }

    public void GenerateFourBiomeWorld(
        Func<float, float, float> primaryNoise,
        Func<float, float, float> detailNoise,
        Func<float, float, float> warpNoise,
        float maxHillHeight = 14.0f)
    {
        float halfW = Width * 0.5f;
        float halfH = Height * 0.5f;

        for (int vz = 0; vz <= Height; vz++)
        {
            for (int vx = 0; vx <= Width; vx++)
            {
                var (wPlains, wMountains, wSalt, wVolcanic) = ComputeBiomeWeights(vx, vz, halfW, halfH, warpNoise);

                float n1 = primaryNoise(vx, vz);
                float n2 = detailNoise(vx, vz);

                float hPlains = 1.6f + n1 * 1.15f + n2 * 0.25f;

                float ridge = 1.0f - MathF.Abs(n1);
                float hMountains = 3.2f + MathF.Pow(ridge, 1.5f) * (maxHillHeight * 1.65f) + MathF.Max(0f, n2) * 3.0f;

                float hSalt = -1.75f + n2 * 0.14f + MathF.Min(0f, n1) * 0.45f;

                float crater = n1 < -0.28f ? (n1 + 0.28f) * 5.0f : 0.0f;
                float hVolcanic = 2.0f + MathF.Abs(n1) * (maxHillHeight * 0.65f) + n2 * 1.35f + crater;

                _vertexHeights[vx, vz] =
                    wPlains * hPlains +
                    wMountains * hMountains +
                    wSalt * hSalt +
                    wVolcanic * hVolcanic;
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

                _tiles[x, z] = new GridTile
                {
                    CenterHeight = avg,
                    Slope = slope,
                    Biome = biome,
                    Ore = OreType.None,
                    BuildingId = 0
                };
            }
        }
    }

    private static (float plains, float mountains, float salt, float volcanic) ComputeBiomeWeights(
        float vx,
        float vz,
        float halfW,
        float halfH,
        Func<float, float, float> warpNoise)
    {
        float nx = (vx - halfW) / halfW;
        float nz = (vz - halfH) / halfH;

        float wx = nx + warpNoise(vx, vz) * 0.22f;
        float wz = nz + warpNoise(vx + 317.0f, vz - 191.0f) * 0.22f;

        float radial = MathF.Sqrt(wx * wx + wz * wz);
        float wPlains = 1.0f - SmoothStep(0.28f, 0.56f, radial);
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

    private static float DirectionalLobe(float angle, float targetAngle)
    {
        float cosDiff = MathF.Cos(angle - targetAngle);
        float mapped = Math.Clamp((cosDiff + 0.45f) / 1.45f, 0.0f, 1.0f);
        return MathF.Pow(mapped, 2.6f);
    }

    private static TerrainBiome PickDominantBiome(float plains, float mountains, float salt, float volcanic)
    {
        TerrainBiome best = TerrainBiome.Plains;
        float maxW = plains;

        if (mountains > maxW) { maxW = mountains; best = TerrainBiome.Mountains; }
        if (salt > maxW) { maxW = salt; best = TerrainBiome.SaltFlats; }
        if (volcanic > maxW) { best = TerrainBiome.Volcanic; }

        return best;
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
