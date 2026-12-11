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

    public WorldGrid(int width, int height, float tileSize = 2.0f, float vertexJitterAmount = 0.26f)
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

    public void GenerateRollingPlains(
        Func<float, float, float> primaryNoise,
        Func<float, float, float> detailNoise,
        float maxHillHeight = 10.0f)
    {
        float halfW = Width * 0.5f;
        float halfH = Height * 0.5f;

        for (int vz = 0; vz <= Height; vz++)
        {
            for (int vx = 0; vx <= Width; vx++)
            {
                float nx = (vx - halfW) / halfW;
                float nz = (vz - halfH) / halfH;
                float radialDist = MathF.Sqrt(nx * nx + nz * nz);

                float valleyMask = SmoothStep(0.18f, 0.95f, radialDist);

                float n1 = primaryNoise(vx, vz);
                float n2 = detailNoise(vx, vz);

                float basePlain = n1 * 0.85f + n2 * 0.22f;
                float outerHills = MathF.Max(0f, n1 * 0.5f + 0.5f) * maxHillHeight * valleyMask
                                   + MathF.Pow(MathF.Max(0f, radialDist - 0.55f), 1.8f) * 8.0f;

                _vertexHeights[vx, vz] = basePlain + outerHills;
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

                TerrainBiome biome;
                if (slope > 0.55f || avg > maxHillHeight * 0.72f)
                {
                    biome = TerrainBiome.Rock;
                }
                else if (slope > 0.34f)
                {
                    biome = TerrainBiome.Dirt;
                }
                else if (avg > 2.4f)
                {
                    biome = TerrainBiome.ForestFloor;
                }
                else
                {
                    biome = TerrainBiome.Meadow;
                }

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
