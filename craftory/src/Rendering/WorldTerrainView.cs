using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

[Tool]
public partial class WorldTerrainView : Node3D
{
    private int _mapWidth = 384;
    private int _mapHeight = 384;
    private int _chunkSize = 32;
    private float _tileSize = 2.5f;
    private float _vertexJitterAmount = 0.26f;
    private float _maxHillHeight = 18.0f;
    private float _waterLevel = WorldGrid.DefaultWaterLevel;
    private int _seed = 1337;
    private float _primaryFrequency = 0.013f;
    private float _detailFrequency = 0.060f;
    private float _biomeWarpFrequency = 0.008f;
    private float _lakeFrequency = 0.015f;
    private ShaderMaterial? _worldMaterial;

    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public int LoadRadiusChunks { get; set; } = 3;
    [Export] public int UnloadRadiusChunks { get; set; } = 4;

    [Export]
    public int MapWidth
    {
        get => _mapWidth;
        set { _mapWidth = Mathf.Max(32, value); RequestEditorRebuild(); }
    }

    [Export]
    public int MapHeight
    {
        get => _mapHeight;
        set { _mapHeight = Mathf.Max(32, value); RequestEditorRebuild(); }
    }

    [Export]
    public int ChunkSize
    {
        get => _chunkSize;
        set { _chunkSize = Mathf.Max(8, value); RequestEditorRebuild(); }
    }

    [Export]
    public float TileSize
    {
        get => _tileSize;
        set { _tileSize = Mathf.Max(0.25f, value); RequestEditorRebuild(); }
    }

    [Export]
    public float VertexJitterAmount
    {
        get => _vertexJitterAmount;
        set { _vertexJitterAmount = Mathf.Clamp(value, 0.0f, 0.45f); RequestEditorRebuild(); }
    }

    [Export]
    public float MaxHillHeight
    {
        get => _maxHillHeight;
        set { _maxHillHeight = Mathf.Max(0.0f, value); RequestEditorRebuild(); }
    }

    [Export]
    public float WaterLevel
    {
        get => _waterLevel;
        set { _waterLevel = value; RequestEditorRebuild(); }
    }

    [Export]
    public int Seed
    {
        get => _seed;
        set { _seed = value; RequestEditorRebuild(); }
    }

    [Export]
    public bool RandomizeSeed
    {
        get => false;
        set
        {
            if (!value) return;
            _seed = Random.Shared.Next(1, 999999);
            NotifyPropertyListChanged();
            RequestEditorRebuild();
        }
    }

    [Export] public bool RandomizeOnPlay { get; set; } = false;

    [Export]
    public float PrimaryFrequency
    {
        get => _primaryFrequency;
        set { _primaryFrequency = Mathf.Max(0.001f, value); RequestEditorRebuild(); }
    }

    [Export]
    public float DetailFrequency
    {
        get => _detailFrequency;
        set { _detailFrequency = Mathf.Max(0.001f, value); RequestEditorRebuild(); }
    }

    [Export]
    public float BiomeWarpFrequency
    {
        get => _biomeWarpFrequency;
        set { _biomeWarpFrequency = Mathf.Max(0.001f, value); RequestEditorRebuild(); }
    }

    [Export]
    public float LakeFrequency
    {
        get => _lakeFrequency;
        set { _lakeFrequency = Mathf.Max(0.001f, value); RequestEditorRebuild(); }
    }

    [Export]
    public ShaderMaterial? WorldMaterial
    {
        get => _worldMaterial;
        set { _worldMaterial = value; RequestEditorRebuild(); }
    }

    public WorldGrid? Grid { get; private set; }
    public int LoadedChunkCount => _activeChunks.Count;

    private Node3D? _playerNode;
    private Node3D? _chunksRoot;
    private Node3D? _beaconsRoot;

    private ShaderMaterial _waterMaterial = null!;
    private ShaderMaterial _grassMaterial = null!;
    private ArrayMesh _sharedGrassTuft = null!;
    private FastNoiseLite _grassNoise = null!;

    private int _chunksX;
    private int _chunksZ;
    private int _lastPlayerCx = int.MinValue;
    private int _lastPlayerCz = int.MinValue;

    private readonly Dictionary<(int cx, int cz), Node3D> _activeChunks = new();
    private readonly Dictionary<(int cx, int cz), ChunkMeshCache> _chunkCache = new();
    private readonly Dictionary<(int cx, int cz), List<MineralDeposit>> _depositsByChunk = new();

    private sealed class ChunkMeshCache
    {
        public ArrayMesh TerrainMesh = null!;
        public Shape3D? TerrainCollider;
        public ArrayMesh? WaterMesh;
        public MultiMesh? GrassMultiMesh;
    }

    public override void _Ready()
    {
        if (!Engine.IsEditorHint() && RandomizeOnPlay)
        {
            _seed = Random.Shared.Next(1, 999999);
        }

        if (!Engine.IsEditorHint() && PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _playerNode = GetNodeOrNull<Node3D>(PlayerPath);
        }

        _worldMaterial ??= CreateDefaultMaterial();
        BuildWorld();
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint() || Grid == null || _chunksRoot == null) return;

        Vector3 focusPos = _playerNode != null
            ? _playerNode.GlobalPosition
            : new Vector3(_mapWidth * _tileSize * 0.5f, 0.0f, _mapHeight * _tileSize * 0.5f);

        int pcx = Mathf.Clamp(Mathf.FloorToInt(focusPos.X / (_chunkSize * _tileSize)), 0, _chunksX - 1);
        int pcz = Mathf.Clamp(Mathf.FloorToInt(focusPos.Z / (_chunkSize * _tileSize)), 0, _chunksZ - 1);

        if (pcx != _lastPlayerCx || pcz != _lastPlayerCz)
        {
            _lastPlayerCx = pcx;
            _lastPlayerCz = pcz;
            StreamChunksAround(pcx, pcz);
        }
    }

    private void RequestEditorRebuild()
    {
        if (!IsNodeReady()) return;
        BuildWorld();
    }

    public void BuildWorld()
    {
        foreach (Node child in GetChildren())
        {
            child.QueueFree();
        }

        _activeChunks.Clear();
        _chunkCache.Clear();
        _depositsByChunk.Clear();
        _lastPlayerCx = int.MinValue;
        _lastPlayerCz = int.MinValue;

        _worldMaterial ??= CreateDefaultMaterial();
        _waterMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lowpoly_water.gdshader") };
        _grassMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/plains_grass.gdshader") };
        _sharedGrassTuft = PlainsGrassRenderer.BuildGrassTuftMesh();

        _grassNoise = new FastNoiseLite
        {
            Seed = _seed + 4099,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.045f
        };

        var primaryNoise = new FastNoiseLite
        {
            Seed = _seed,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 3,
            Frequency = _primaryFrequency
        };

        var detailNoise = new FastNoiseLite
        {
            Seed = _seed + 7919,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 2,
            Frequency = _detailFrequency
        };

        var warpNoise = new FastNoiseLite
        {
            Seed = _seed + 15485,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 2,
            Frequency = _biomeWarpFrequency
        };

        var lakeNoise = new FastNoiseLite
        {
            Seed = _seed + 29173,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 2,
            Frequency = _lakeFrequency
        };

        Grid = new WorldGrid(_mapWidth, _mapHeight, _tileSize, _vertexJitterAmount, _waterLevel);
        Grid.GenerateFourBiomeWorld(
            (x, z) => primaryNoise.GetNoise2D(x, z),
            (x, z) => detailNoise.GetNoise2D(x, z),
            (x, z) => warpNoise.GetNoise2D(x, z),
            (x, z) => lakeNoise.GetNoise2D(x, z),
            _maxHillHeight
        );
        Grid.GenerateMineralDeposits(_seed);

        _chunksX = Mathf.CeilToInt((float)_mapWidth / _chunkSize);
        _chunksZ = Mathf.CeilToInt((float)_mapHeight / _chunkSize);

        foreach (MineralDeposit d in Grid.Deposits)
        {
            var key = (d.GridX / _chunkSize, d.GridZ / _chunkSize);
            if (!_depositsByChunk.TryGetValue(key, out var list))
            {
                list = new List<MineralDeposit>();
                _depositsByChunk[key] = list;
            }
            list.Add(d);
        }

        _chunksRoot = new Node3D { Name = "StreamedChunks" };
        AddChild(_chunksRoot);

        AddChild(CreateOuterOceanPlane(Grid));

        _beaconsRoot = new Node3D { Name = "ScannerBeacons" };
        AddChild(_beaconsRoot);

        if (Engine.IsEditorHint())
        {
            for (int cz = 0; cz < _chunksZ; cz++)
            {
                for (int cx = 0; cx < _chunksX; cx++)
                {
                    LoadChunk(cx, cz, createColliders: false, includeGrass: false);
                }
            }
        }
        else
        {
            int centerCx = _chunksX / 2;
            int centerCz = _chunksZ / 2;
            _lastPlayerCx = centerCx;
            _lastPlayerCz = centerCz;
            StreamChunksAround(centerCx, centerCz);
        }
    }

    private void StreamChunksAround(int centerCx, int centerCz)
    {
        var toUnload = new List<(int cx, int cz)>();
        foreach (var key in _activeChunks.Keys)
        {
            int dx = Mathf.Abs(key.cx - centerCx);
            int dz = Mathf.Abs(key.cz - centerCz);
            if (dx > UnloadRadiusChunks || dz > UnloadRadiusChunks)
            {
                toUnload.Add(key);
            }
        }

        foreach (var key in toUnload)
        {
            _activeChunks[key].QueueFree();
            _activeChunks.Remove(key);
        }

        int minX = Mathf.Max(0, centerCx - LoadRadiusChunks);
        int maxX = Mathf.Min(_chunksX - 1, centerCx + LoadRadiusChunks);
        int minZ = Mathf.Max(0, centerCz - LoadRadiusChunks);
        int maxZ = Mathf.Min(_chunksZ - 1, centerCz + LoadRadiusChunks);

        for (int cz = minZ; cz <= maxZ; cz++)
        {
            for (int cx = minX; cx <= maxX; cx++)
            {
                if (!_activeChunks.ContainsKey((cx, cz)))
                {
                    LoadChunk(cx, cz, createColliders: true, includeGrass: true);
                }
            }
        }
    }

    private void LoadChunk(int cx, int cz, bool createColliders, bool includeGrass)
    {
        if (Grid == null || _chunksRoot == null) return;

        var key = (cx, cz);
        if (!_chunkCache.TryGetValue(key, out ChunkMeshCache? cache))
        {
            int startX = cx * _chunkSize;
            int startZ = cz * _chunkSize;

            ArrayMesh terrainMesh = TerrainMeshBuilder.BuildChunkMesh(Grid, startX, startZ, _chunkSize);
            cache = new ChunkMeshCache
            {
                TerrainMesh = terrainMesh,
                TerrainCollider = createColliders ? terrainMesh.CreateTrimeshShape() : null,
                WaterMesh = WaterMeshBuilder.BuildChunkWaterMesh(Grid, startX, startZ, _chunkSize),
                GrassMultiMesh = includeGrass
                    ? PlainsGrassRenderer.BuildChunkGrassMultiMesh(Grid, _seed, cx, cz, _chunkSize, _sharedGrassTuft, _grassNoise)
                    : null
            };
            _chunkCache[key] = cache;
        }
        else if (createColliders && cache.TerrainCollider == null)
        {
            cache.TerrainCollider = cache.TerrainMesh.CreateTrimeshShape();
        }

        var chunkNode = new Node3D { Name = $"Chunk_{cx}_{cz}" };

        var terrainInst = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = cache.TerrainMesh,
            MaterialOverride = _worldMaterial
        };
        chunkNode.AddChild(terrainInst);

        if (createColliders && cache.TerrainCollider != null)
        {
            var body = new StaticBody3D { Name = "ColliderBody" };
            body.AddChild(new CollisionShape3D { Shape = cache.TerrainCollider });
            terrainInst.AddChild(body);
        }

        if (cache.WaterMesh != null)
        {
            chunkNode.AddChild(new MeshInstance3D
            {
                Name = "Water",
                Mesh = cache.WaterMesh,
                MaterialOverride = _waterMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        if (includeGrass && cache.GrassMultiMesh != null)
        {
            chunkNode.AddChild(new MultiMeshInstance3D
            {
                Name = "Grass",
                Multimesh = cache.GrassMultiMesh,
                MaterialOverride = _grassMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = 92.0f,
                VisibilityRangeEndMargin = 16.0f,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self
            });
        }

        if (_depositsByChunk.TryGetValue(key, out var deposits))
        {
            foreach (MineralDeposit d in deposits)
            {
                chunkNode.AddChild(MineralDepositView.CreateDepositNode(d, Grid, _worldMaterial, createColliders));
            }
        }

        _chunksRoot.AddChild(chunkNode);
        _activeChunks[key] = chunkNode;
    }

    private MeshInstance3D CreateOuterOceanPlane(WorldGrid grid)
    {
        float worldW = grid.Width * grid.TileSize;
        float worldH = grid.Height * grid.TileSize;
        float oceanSize = Mathf.Max(worldW, worldH) * 2.5f;

        var plane = new PlaneMesh
        {
            Size = new Vector2(oceanSize, oceanSize),
            SubdivideWidth = 80,
            SubdivideDepth = 80
        };

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color deepOcean = new(0.14f, 0.28f, 0.34f);

        float half = oceanSize * 0.5f;
        const int segs = 40;
        float step = oceanSize / segs;

        for (int z = 0; z < segs; z++)
        {
            for (int x = 0; x < segs; x++)
            {
                float x0 = -half + x * step;
                float x1 = x0 + step;
                float z0 = -half + z * step;
                float z1 = z0 + step;

                AddOceanTri(st, new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), deepOcean);
                AddOceanTri(st, new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z1), new Vector3(x0, 0f, z1), deepOcean);
            }
        }

        return new MeshInstance3D
        {
            Name = "OuterOceanPlane",
            Mesh = st.Commit(),
            MaterialOverride = _waterMaterial,
            Position = new Vector3(worldW * 0.5f, grid.WaterLevel - 0.04f, worldH * 0.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private static void AddOceanTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        st.SetNormal(Vector3.Up);
        st.SetColor(color);
        st.SetUV(Vector2.Zero);
        st.AddVertex(a);
        st.SetUV(Vector2.Zero);
        st.AddVertex(b);
        st.SetUV(Vector2.Zero);
        st.AddVertex(c);
    }

    public void HighlightMineral(OreType ore)
    {
        if (_beaconsRoot == null || Grid == null) return;

        foreach (Node child in _beaconsRoot.GetChildren())
        {
            child.QueueFree();
        }

        if (ore == OreType.None) return;

        foreach (MineralDeposit deposit in Grid.Deposits)
        {
            if (deposit.Ore != ore) continue;

            var beacon = new ScannerBeacon
            {
                Name = $"Beacon_{deposit.Id}",
                Position = new Vector3(deposit.WorldX, deposit.WorldY + 4.8f, deposit.WorldZ)
            };
            _beaconsRoot.AddChild(beacon);
        }
    }

    private static ShaderMaterial CreateDefaultMaterial()
    {
        var shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        return new ShaderMaterial { Shader = shader };
    }
}
