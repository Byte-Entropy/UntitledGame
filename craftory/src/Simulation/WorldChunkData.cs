using System.Collections.Generic;

namespace Craftory.Simulation;

public sealed class WorldChunkData
{
    public int ChunkX { get; }
    public int ChunkZ { get; }
    public int ChunkSize { get; }
    public float TileSize { get; }
    public float WaterLevel { get; }

    public float[,] VertexX { get; }
    public float[,] VertexY { get; }
    public float[,] VertexZ { get; }
    public GridTile[,] Tiles { get; }
    public List<MineralDeposit> Deposits { get; } = new();

    public WorldChunkData(int chunkX, int chunkZ, int chunkSize, float tileSize, float waterLevel)
    {
        ChunkX = chunkX;
        ChunkZ = chunkZ;
        ChunkSize = chunkSize;
        TileSize = tileSize;
        WaterLevel = waterLevel;

        VertexX = new float[chunkSize + 1, chunkSize + 1];
        VertexY = new float[chunkSize + 1, chunkSize + 1];
        VertexZ = new float[chunkSize + 1, chunkSize + 1];
        Tiles = new GridTile[chunkSize, chunkSize];
    }
}
