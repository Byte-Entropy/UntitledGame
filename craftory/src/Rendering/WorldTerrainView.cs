using System;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

[Tool]
public partial class WorldTerrainView : Node3D
{
    private int _mapWidth = 320;
    private int _mapHeight = 320;
    private int _chunkSize = 32;
    private float _tileSize = 2.5f;
    private float _vertexJitterAmount = 0.26f;
    private float _maxHillHeight = 18.0f;
    private float _waterLevel = WorldGrid.DefaultWaterLevel;
    private int _seed = 1337;
    private float _primaryFrequency = 0.015f;
    private float _detailFrequency = 0.065f;
    private float _biomeWarpFrequency = 0.009f;
    private float _lakeFrequency = 0.016f;
    private ShaderMaterial? _worldMaterial;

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
    private Node3D? _beaconsRoot;

    public override void _Ready()
    {
        if (!Engine.IsEditorHint() && RandomizeOnPlay)
        {
            _seed = Random.Shared.Next(1, 999999);
        }

        _worldMaterial ??= CreateDefaultMaterial();
        BuildWorld();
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

        _worldMaterial ??= CreateDefaultMaterial();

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

        int chunksX = Mathf.CeilToInt((float)_mapWidth / _chunkSize);
        int chunksZ = Mathf.CeilToInt((float)_mapHeight / _chunkSize);
        bool createColliders = !Engine.IsEditorHint();

        for (int cz = 0; cz < chunksZ; cz++)
        {
            for (int cx = 0; cx < chunksX; cx++)
            {
                int startX = cx * _chunkSize;
                int startZ = cz * _chunkSize;

                ArrayMesh mesh = TerrainMeshBuilder.BuildChunkMesh(Grid, startX, startZ, _chunkSize);

                var meshInstance = new MeshInstance3D
                {
                    Name = $"TerrainChunk_{cx}_{cz}",
                    Mesh = mesh,
                    MaterialOverride = _worldMaterial
                };

                if (createColliders)
                {
                    var body = new StaticBody3D { Name = "ColliderBody" };
                    var shape = new CollisionShape3D { Shape = mesh.CreateTrimeshShape() };
                    body.AddChild(shape);
                    meshInstance.AddChild(body);
                }

                AddChild(meshInstance);
            }
        }

        AddChild(CreateWaterPlane(Grid));

        var depositsRoot = new Node3D { Name = "MineralDeposits" };
        AddChild(depositsRoot);

        foreach (MineralDeposit deposit in Grid.Deposits)
        {
            Node3D node = MineralDepositView.CreateDepositNode(deposit, Grid, _worldMaterial, createColliders);
            depositsRoot.AddChild(node);
        }

        Node3D grassRoot = PlainsGrassRenderer.BuildChunkedPlainsGrass(Grid, _seed, _chunkSize);
        AddChild(grassRoot);

        _beaconsRoot = new Node3D { Name = "ScannerBeacons" };
        AddChild(_beaconsRoot);
    }

    private static MeshInstance3D CreateWaterPlane(WorldGrid grid)
    {
        float worldW = grid.Width * grid.TileSize;
        float worldH = grid.Height * grid.TileSize;
        float oceanSize = Mathf.Max(worldW, worldH) * 2.4f;

        var plane = new PlaneMesh
        {
            Size = new Vector2(oceanSize, oceanSize),
            SubdivideWidth = 140,
            SubdivideDepth = 140
        };

        var shader = GD.Load<Shader>("res://shaders/lowpoly_water.gdshader");
        var mat = new ShaderMaterial { Shader = shader };

        return new MeshInstance3D
        {
            Name = "WorldWaterPlane",
            Mesh = plane,
            MaterialOverride = mat,
            Position = new Vector3(worldW * 0.5f, grid.WaterLevel, worldH * 0.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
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
