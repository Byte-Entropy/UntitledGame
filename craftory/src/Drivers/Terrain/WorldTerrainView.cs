using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Root 3D world terrain node (split across WorldTerrainView.cs and WorldTerrainView.Streaming.cs).
 * Owns InfiniteWorldGenerator, shared terrain/water/grass/prop materials, cloud sky layer,
 * weather system, and mineral scanner beacons.
 */
[Tool]
public partial class WorldTerrainView : Node3D
{
    private int _chunkSize = 32;
    private float _tileSize = InfiniteWorldGenerator.DefaultTileSize;
    private float _waterLevel = InfiniteWorldGenerator.DefaultWaterLevel;
    private int _seed = 1337;
    private ShaderMaterial? _worldMaterial;

    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public int SimRadiusChunks { get; set; } = 2;
    [Export] public int RenderRadiusChunks { get; set; } = 5;
    [Export] public float CommitBudgetMs { get; set; } = 2.5f;
    [Export] public float ChunkRiseDepth { get; set; } = 24.0f;
    [Export] public float ChunkRiseSeconds { get; set; } = 1.1f;
    public bool ChunkRiseEnabled { get; set; } = true;
    public WeatherMode WeatherOverride { get; set; } = WeatherMode.Auto;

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
    public ShaderMaterial? WorldMaterial
    {
        get => _worldMaterial;
        set { _worldMaterial = value; RequestEditorRebuild(); }
    }

    public InfiniteWorldGenerator? Generator { get; private set; }
    public int LoadedChunkCount => _activeChunks.Count;
    public OreType ActiveHighlightedOre { get; private set; } = OreType.None;

    private Node3D? _playerNode;
    private Node3D? _chunksRoot;
    private Node3D? _beaconsRoot;
    private Node3D? _cloudsRoot;
    private MeshInstance3D? _overcastCanopy;
    private ShaderMaterial? _overcastCanopyMat;
    private WorldEnvironment? _worldEnv;
    private DirectionalLight3D? _sunLight;
    private float _overcastFactor;
    private MultiMeshInstance3D? _weatherInst;
    private MultiMesh? _weatherMm;
    private Vector3[] _weatherOffsets = Array.Empty<Vector3>();
    private float _weatherCycleTimer;
    private bool _plainsRaining = true;
    private float _glorpTimer;
    private float _glorpFactor;
    private CanvasLayer? _glorpOverlayLayer;
    private ShaderMaterial? _glorpOverlayMat;
    private StandardMaterial3D _rainMat = null!;
    private StandardMaterial3D _snowMat = null!;
    private StandardMaterial3D _ashMat = null!;
    private StandardMaterial3D _glorpRainMat = null!;

    public event Action<Vector3, float>? FootprintMasked;
    public event Action<string>? WeatherToast;

    private ShaderMaterial _waterMaterial = null!;
    private ShaderMaterial _grassMaterial = null!;
    private ArrayMesh _sharedGrassTuft = null!;
    private ArrayMesh _sharedTreeMesh = null!;
    private ArrayMesh _sharedBoulderMesh = null!;
    private float _cloudDriftTime;

    private int _lastPlayerCx = int.MinValue;
    private int _lastPlayerCz = int.MinValue;

    private readonly Dictionary<(int cx, int cz), Node3D> _activeChunks = new();
    private readonly Dictionary<(int cx, int cz), WorldChunkData> _chunkData = new();
    private readonly Dictionary<int, MineralDeposit> _depositsById = new();
    private readonly HashSet<(int cx, int cz)> _pendingJobs = new();
    private readonly ConcurrentQueue<PreparedChunk> _completedChunks = new();
    private readonly List<(float x, float z, float half)> _grassMasks = new();

    /*
     * Initializes seed/player references, ensures a world shader material exists,
     * and triggers initial synchronous + streamed terrain generation.
     */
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

    /*
     * Samples the procedural terrain height at world coordinates (wx, wz).
     */
    public float SampleHeightAtWorld(float wx, float wz) => Generator?.SampleHeight(wx, wz) ?? 0.0f;

    /*
     * Samples the dominant TerrainBiome at world coordinates (wx, wz).
     */
    public TerrainBiome SampleBiomeAtWorld(float wx, float wz) =>
        Generator?.SampleBiome(wx, wz).Biome ?? TerrainBiome.Plains;

    /*
     * Returns true if the terrain at (wx, wz) lies below the generator's WaterLevel.
     */
    public bool IsWaterAtWorld(float wx, float wz) =>
        Generator != null && Generator.SampleHeight(wx, wz) < Generator.WaterLevel;

    /*
     * Returns whether (wx, wz) is dry (None), Brine (SaltFlats water), or FreshWater.
     */
    public WaterResource SampleWaterResourceAtWorld(float wx, float wz)
    {
        if (Generator == null) return WaterResource.None;
        if (Generator.SampleHeight(wx, wz) >= Generator.WaterLevel) return WaterResource.None;
        return Generator.SampleBiome(wx, wz).Biome == TerrainBiome.SaltFlats
            ? WaterResource.Brine
            : WaterResource.FreshWater;
    }

    /*
     * Converts world (wx, wz) coordinates into integer tile grid indices (gx, gz).
     */
    public (int gx, int gz) WorldToGrid(float wx, float wz) =>
        Generator?.WorldToGrid(wx, wz) ?? ((int)MathF.Floor(wx / _tileSize), (int)MathF.Floor(wz / _tileSize));

    /*
     * Looks up a currently loaded MineralDeposit by its unique id, or null if unloaded.
     */
    public MineralDeposit? GetDepositById(int id) => _depositsById.GetValueOrDefault(id);

    /*
     * Enumerates all MineralDeposits belonging to currently loaded terrain chunks.
     */
    public IEnumerable<MineralDeposit> GetLoadedDeposits() => _depositsById.Values;

    /*
     * Clears all recorded structure footprint grass/prop exclusion masks.
     */
    public bool IsPosMasked(float wx, float wz, float pad = 0.0f)
    {
        for (int i = 0; i < _grassMasks.Count; i++)
        {
            float half = _grassMasks[i].half + pad;
            if (Mathf.Abs(wx - _grassMasks[i].x) <= half && Mathf.Abs(wz - _grassMasks[i].z) <= half)
            {
                return true;
            }
        }
        return false;
    }

    public void ClearGrassMasks() => _grassMasks.Clear();

    /*
     * Hides instances in a MultiMesh whose XZ origin falls within [mx ± half, mz ± half]
     * by replacing their transform with a zero-scale matrix.
     */
    private static void ApplyMaskToMultiMesh(MultiMesh mm, float mx, float mz, float half)
    {
        int count = mm.InstanceCount;
        Transform3D zero = new(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);
        for (int i = 0; i < count; i++)
        {
            Transform3D xf = mm.GetInstanceTransform(i);
            if (Mathf.Abs(xf.Origin.X - mx) <= half && Mathf.Abs(xf.Origin.Z - mz) <= half)
            {
                mm.SetInstanceTransform(i, zero);
            }
        }
    }

    /*
     * Rebuilds the terrain in-editor when exported generation properties change.
     */
    private void RequestEditorRebuild()
    {
        if (!IsNodeReady()) return;
        BuildWorld();
    }

    /*
     * Tears down existing child nodes, reloads shared terrain/water/grass/prop assets,
     * recreates InfiniteWorldGenerator, and commits the initial spawn ring of chunks.
     */
    public void BuildWorld()
    {
        foreach (Node child in GetChildren())
        {
            child.QueueFree();
        }

        ResetStreamingState();
        _lastPlayerCx = int.MinValue;
        _lastPlayerCz = int.MinValue;

        _worldMaterial ??= CreateDefaultMaterial();
        const string extWaterMatPath = "res://assets/external/Water/Materials/EA_Water_Lagoon.tres";
        const string extWaterPath = "res://assets/external/water/stylized_water.gdshader";
        if (ResourceLoader.Exists(extWaterMatPath) && GD.Load<ShaderMaterial>(extWaterMatPath) is ShaderMaterial extWaterMat)
        {
            _waterMaterial = (ShaderMaterial)extWaterMat.Duplicate();
            _waterMaterial.SetShaderParameter("shallow_color", new Color(0.20f, 0.54f, 0.56f, 0.86f));
            _waterMaterial.SetShaderParameter("deep_color", new Color(0.06f, 0.24f, 0.30f, 0.96f));
            _waterMaterial.SetShaderParameter("water_depth", 1.2f);
            _waterMaterial.SetShaderParameter("shore_glow_color", new Color(0.65f, 0.80f, 0.78f, 1.0f));
            _waterMaterial.SetShaderParameter("shore_glow_width", 0.04f);
            _waterMaterial.SetShaderParameter("specular_intensity", 0.12f);
            _waterMaterial.SetShaderParameter("sparkle_boost", 0.06f);
            _waterMaterial.SetShaderParameter("foam_cutoff", 0.58f);
            _waterMaterial.SetShaderParameter("foam_depth", 0.22f);
            _waterMaterial.SetShaderParameter("foam_color", new Color(0.76f, 0.84f, 0.82f, 0.75f));
            _waterMaterial.SetShaderParameter("caustics_strength", 0.22f);
        }
        else
        {
            Shader waterShader = ResourceLoader.Exists(extWaterPath)
                ? GD.Load<Shader>(extWaterPath)
                : GD.Load<Shader>("res://shaders/lowpoly_water.gdshader");
            _waterMaterial = new ShaderMaterial { Shader = waterShader };
        }
        _grassMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/plains_grass.gdshader") };
        _sharedGrassTuft = PlainsGrassRenderer.BuildGrassTuftMesh();
        _sharedTreeMesh = BuildLowPolyTreeMesh();
        _sharedBoulderMesh = BuildLowPolyBoulderMesh();

        Generator = new InfiniteWorldGenerator(_seed, _tileSize, _waterLevel);

        _chunksRoot = new Node3D { Name = "StreamedChunks" };
        AddChild(_chunksRoot);

        _beaconsRoot = new Node3D { Name = "ScannerBeacons" };
        AddChild(_beaconsRoot);

        if (!Engine.IsEditorHint())
        {
            BuildCloudSkyLayer();
            BuildWeatherSystem();
        }

        if (Engine.IsEditorHint())
        {
            for (int cz = -2; cz <= 2; cz++)
            {
                for (int cx = -2; cx <= 2; cx++)
                {
                    WorldChunkData data = Generator.GenerateChunk(cx, cz, _chunkSize);
                    CommitChunkImmediate(data, near: false);
                }
            }
        }
        else
        {
            _lastPlayerCx = 0;
            _lastPlayerCz = 0;
            for (int cz = -1; cz <= 1; cz++)
            {
                for (int cx = -1; cx <= 1; cx++)
                {
                    WorldChunkData data = Generator.GenerateChunk(cx, cz, _chunkSize);
                    CommitChunkImmediate(data, near: true);
                }
            }
            StreamChunksAround(0, 0);
        }
    }

    /*
     * Clears existing scanner beacons and spawns a floating ScannerBeacon above every
     * loaded MineralDeposit matching ore (or none when ore == OreType.None).
     */
    public void HighlightMineral(OreType ore)
    {
        ActiveHighlightedOre = ore;
        if (_beaconsRoot == null) return;

        foreach (Node child in _beaconsRoot.GetChildren())
        {
            child.QueueFree();
        }

        if (ore == OreType.None) return;

        foreach (MineralDeposit deposit in _depositsById.Values)
        {
            if (deposit.Ore != ore) continue;

            _beaconsRoot.AddChild(new ScannerBeacon
            {
                Name = $"Beacon_{deposit.Id}",
                Position = new Vector3(deposit.WorldX, deposit.WorldY + 4.8f, deposit.WorldZ)
            });
        }
    }

    /*
     * Creates the rotating ring of 28 low-poly sky clouds plus the overcast canopy dome.
     */
    private void BuildCloudSkyLayer()
    {
        if (_cloudsRoot != null && IsInstanceValid(_cloudsRoot)) _cloudsRoot.QueueFree();
        _cloudsRoot = new Node3D { Name = "CloudSkyLayer" };
        AddChild(_cloudsRoot);

        var cloudMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.88f, 0.90f, 0.87f, 0.82f),
            EmissionEnabled = true,
            Emission = new Color(0.75f, 0.78f, 0.74f),
            EmissionEnergyMultiplier = 0.25f,
            Roughness = 0.95f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };

        var rng = new Random(_seed ^ 0x51A7);
        for (int i = 0; i < 28; i++)
        {
            var st = Structures.MeshBuilderUtil.BeginFlatMesh();
            Color col = new(0.90f, 0.92f, 0.89f);
            float baseR = 5.5f + (float)rng.NextDouble() * 5.0f;
            Structures.MeshBuilderUtil.AddFacetedCloud(st, Vector3.Zero, baseR, i * 13 + 7, col);
            Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(baseR * 0.95f, -0.5f, 0.8f), baseR * 0.72f, i * 29 + 3, col * 0.96f);
            Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(-baseR * 0.85f, -0.4f, -0.6f), baseR * 0.68f, i * 41 + 11, col * 0.95f);

            float angle = (i / 28.0f) * Mathf.Tau + (float)rng.NextDouble() * 0.25f;
            float dist = 35.0f + (float)rng.NextDouble() * 190.0f;
            float y = 66.0f + (float)rng.NextDouble() * 18.0f;

            var mi = new MeshInstance3D
            {
                Name = $"Cloud_{i}",
                Position = new Vector3(Mathf.Cos(angle) * dist, y, Mathf.Sin(angle) * dist),
                Scale = new Vector3(1.55f, 0.45f, 1.15f),
                Mesh = st.Commit(),
                MaterialOverride = cloudMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _cloudsRoot.AddChild(mi);
        }

        BuildOvercastCanopy();
    }

    /*
     * Keeps the cloud ring centered over focusPos in XZ and slowly rotates it over time.
     */
    private void UpdateCloudDrift(float dt, Vector3 focusPos)
    {
        if (_cloudsRoot == null || !IsInstanceValid(_cloudsRoot)) return;
        _cloudDriftTime += dt;
        _cloudsRoot.Position = new Vector3(focusPos.X, 0.0f, focusPos.Z);
        _cloudsRoot.RotateY(0.006f * dt);
    }

    /*
     * Allocates the 220-instance weather particle MultiMesh (with huge CustomAabb to prevent
     * frustum culling) and creates shared rain, snow, and volcanic ash materials.
     */
    private void BuildWeatherSystem()
    {
        if (_weatherInst != null && IsInstanceValid(_weatherInst)) _weatherInst.QueueFree();

        const int count = 220;
        _weatherOffsets = new Vector3[count];
        var rng = new Random(_seed ^ 0x7713);
        for (int i = 0; i < count; i++)
        {
            _weatherOffsets[i] = new Vector3(
                ((float)rng.NextDouble() - 0.5f) * 32.0f,
                (float)rng.NextDouble() * 18.0f,
                ((float)rng.NextDouble() - 0.5f) * 32.0f);
        }

        _weatherMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.34f, 0.06f) },
            InstanceCount = count,
            CustomAabb = new Aabb(new Vector3(-100000.0f, -10000.0f, -100000.0f), new Vector3(200000.0f, 20000.0f, 200000.0f))
        };

        _rainMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.66f, 0.78f, 0.84f, 0.52f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _snowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.94f, 0.96f, 0.98f, 0.82f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _ashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.92f, 0.44f, 0.16f, 0.72f),
            EmissionEnabled = true,
            Emission = new Color(0.96f, 0.42f, 0.12f),
            EmissionEnergyMultiplier = 1.6f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        _weatherInst = new MultiMeshInstance3D
        {
            Name = "BiomeWeatherParticles",
            Multimesh = _weatherMm,
            MaterialOverride = _rainMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_weatherInst);
    }

    /*
     * Builds the shared 5-sided low-poly conifer tree ArrayMesh instanced on Plains chunks.
     */
    private static ArrayMesh BuildLowPolyTreeMesh()
    {
        var st = Structures.MeshBuilderUtil.BeginFlatMesh();
        Color trunk = new(0.32f, 0.23f, 0.16f);
        Color leafDark = new(0.18f, 0.34f, 0.19f);
        Color leafMid = new(0.24f, 0.42f, 0.22f);
        Structures.MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, 1.8f, 0.28f, 0.16f, 5, trunk);
        Structures.MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.55f, 0.0f), 2.8f, 1.65f, 0.18f, 5, leafDark);
        Structures.MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 3.25f, 0.0f), 2.3f, 1.20f, 0.04f, 5, leafMid);
        return st.Commit();
    }

    /*
     * Builds the shared two-cluster low-poly boulder ArrayMesh instanced on Plains/Mountains.
     */
    private static ArrayMesh BuildLowPolyBoulderMesh()
    {
        var st = Structures.MeshBuilderUtil.BeginFlatMesh();
        Color rock = new(0.40f, 0.42f, 0.39f);
        Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.0f, 0.45f, 0.0f), 0.95f, 97, rock);
        Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.65f, 0.28f, 0.35f), 0.52f, 131, rock * 0.92f);
        return st.Commit();
    }

    /*
     * Loads the default lowpoly_world.gdshader material when no custom WorldMaterial is set.
     */
    private static ShaderMaterial CreateDefaultMaterial()
    {
        var shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        return new ShaderMaterial { Shader = shader };
    }
}
