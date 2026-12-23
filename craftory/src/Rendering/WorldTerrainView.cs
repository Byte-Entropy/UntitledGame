using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

[Tool]
public partial class WorldTerrainView : Node3D
{
    private int _chunkSize = 32;
    private float _tileSize = InfiniteWorldGenerator.DefaultTileSize;
    private float _waterLevel = InfiniteWorldGenerator.DefaultWaterLevel;
    private int _seed = 1337;
    private ShaderMaterial? _worldMaterial;

    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public int LoadRadiusChunks { get; set; } = 3;
    [Export] public int UnloadRadiusChunks { get; set; } = 4;
    [Export] public int MaxCommitsPerFrame { get; set; } = 1;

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
    private StandardMaterial3D? _overcastCanopyMat;
    private WorldEnvironment? _worldEnv;
    private DirectionalLight3D? _sunLight;
    private float _overcastFactor;
    private MultiMeshInstance3D? _weatherInst;
    private MultiMesh? _weatherMm;
    private Vector3[] _weatherOffsets = Array.Empty<Vector3>();
    private float _weatherCycleTimer;
    private bool _plainsRaining = true;
    private StandardMaterial3D _rainMat = null!;
    private StandardMaterial3D _snowMat = null!;
    private StandardMaterial3D _ashMat = null!;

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
    private readonly ConcurrentQueue<WorldChunkData> _completedChunks = new();
    private readonly List<(float x, float z, float half)> _grassMasks = new();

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

    public float SampleHeightAtWorld(float wx, float wz) => Generator?.SampleHeight(wx, wz) ?? 0.0f;

    public TerrainBiome SampleBiomeAtWorld(float wx, float wz) =>
        Generator?.SampleBiome(wx, wz).Biome ?? TerrainBiome.Plains;

    public bool AreChunksReadyAround(float wx, float wz, int radiusChunks = 2)
    {
        GetChunkLoadProgressAround(wx, wz, radiusChunks, out int loaded, out int total);
        return total > 0 && loaded >= total;
    }

    public void GetChunkLoadProgressAround(float wx, float wz, int radiusChunks, out int loaded, out int total)
    {
        loaded = 0;
        total = 0;
        if (Generator == null) return;
        float chunkSpan = _chunkSize * _tileSize;
        int pcx = Mathf.FloorToInt(wx / chunkSpan);
        int pcz = Mathf.FloorToInt(wz / chunkSpan);
        for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
        {
            for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
            {
                total++;
                if (_activeChunks.ContainsKey((pcx + dx, pcz + dz))) loaded++;
            }
        }
    }

    public void EnsureStreamingAround(float wx, float wz)
    {
        if (Generator == null) return;
        float chunkSpan = _chunkSize * _tileSize;
        int pcx = Mathf.FloorToInt(wx / chunkSpan);
        int pcz = Mathf.FloorToInt(wz / chunkSpan);
        _lastPlayerCx = pcx;
        _lastPlayerCz = pcz;
        StreamChunksAround(pcx, pcz);
    }

    public bool IsWaterAtWorld(float wx, float wz) =>
        Generator != null && Generator.SampleHeight(wx, wz) < Generator.WaterLevel;

    public WaterResource SampleWaterResourceAtWorld(float wx, float wz)
    {
        if (Generator == null) return WaterResource.None;
        if (Generator.SampleHeight(wx, wz) >= Generator.WaterLevel) return WaterResource.None;
        return Generator.SampleBiome(wx, wz).Biome == TerrainBiome.SaltFlats
            ? WaterResource.Brine
            : WaterResource.FreshWater;
    }

    public (int gx, int gz) WorldToGrid(float wx, float wz) =>
        Generator?.WorldToGrid(wx, wz) ?? ((int)MathF.Floor(wx / _tileSize), (int)MathF.Floor(wz / _tileSize));

    public MineralDeposit? GetDepositById(int id) => _depositsById.GetValueOrDefault(id);

    public IEnumerable<MineralDeposit> GetLoadedDeposits() => _depositsById.Values;

    public void CullGrassUnderBox(Vector3 worldCenter, float halfExtent)
    {
        _grassMasks.Add((worldCenter.X, worldCenter.Z, halfExtent));
        float propHalf = halfExtent + 2.2f;
        float chunkSpan = _chunkSize * _tileSize;
        int minCx = Mathf.FloorToInt((worldCenter.X - propHalf) / chunkSpan);
        int maxCx = Mathf.FloorToInt((worldCenter.X + propHalf) / chunkSpan);
        int minCz = Mathf.FloorToInt((worldCenter.Z - propHalf) / chunkSpan);
        int maxCz = Mathf.FloorToInt((worldCenter.Z + propHalf) / chunkSpan);

        for (int cz = minCz; cz <= maxCz; cz++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                if (!_activeChunks.TryGetValue((cx, cz), out Node3D? chunkNode)) continue;

                if (chunkNode.GetNodeOrNull<MultiMeshInstance3D>("Grass") is MultiMeshInstance3D grassInst &&
                    grassInst.Multimesh != null)
                {
                    ApplyMaskToMultiMesh(grassInst.Multimesh, worldCenter.X, worldCenter.Z, halfExtent);
                }
                if (chunkNode.GetNodeOrNull<MultiMeshInstance3D>("PlainsTrees") is MultiMeshInstance3D treeInst &&
                    treeInst.Multimesh != null)
                {
                    ApplyMaskToMultiMesh(treeInst.Multimesh, worldCenter.X, worldCenter.Z, propHalf);
                }
                if (chunkNode.GetNodeOrNull<MultiMeshInstance3D>("Boulders") is MultiMeshInstance3D rockInst &&
                    rockInst.Multimesh != null)
                {
                    ApplyMaskToMultiMesh(rockInst.Multimesh, worldCenter.X, worldCenter.Z, propHalf);
                }
                if (chunkNode.GetNodeOrNull<Node3D>("NaturePropColliders") is Node3D propCols)
                {
                    foreach (Node c in propCols.GetChildren())
                    {
                        if (c is Node3D n && n.HasMeta("prop_x") && n.HasMeta("prop_z"))
                        {
                            float px = n.GetMeta("prop_x").AsSingle();
                            float pz = n.GetMeta("prop_z").AsSingle();
                            if (Mathf.Abs(px - worldCenter.X) <= propHalf && Mathf.Abs(pz - worldCenter.Z) <= propHalf)
                            {
                                n.QueueFree();
                            }
                        }
                    }
                }
            }
        }
    }

    public void ClearGrassMasks() => _grassMasks.Clear();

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

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint() || Generator == null || _chunksRoot == null) return;
        long t0 = FrameProfiler.Begin();

        int committed = 0;
        while (committed < MaxCommitsPerFrame && _completedChunks.TryDequeue(out WorldChunkData? data))
        {
            var key = (data.ChunkX, data.ChunkZ);
            _pendingJobs.Remove(key);

            if (Mathf.Abs(data.ChunkX - _lastPlayerCx) > UnloadRadiusChunks ||
                Mathf.Abs(data.ChunkZ - _lastPlayerCz) > UnloadRadiusChunks)
            {
                continue;
            }

            if (!_activeChunks.ContainsKey(key))
            {
                CommitChunkToScene(data, createColliders: true, includeGrass: true);
                committed++;
            }
        }

        Vector3 focusPos = _playerNode != null ? _playerNode.GlobalPosition : Vector3.Zero;
        float chunkSpan = _chunkSize * _tileSize;
        int pcx = Mathf.FloorToInt(focusPos.X / chunkSpan);
        int pcz = Mathf.FloorToInt(focusPos.Z / chunkSpan);

        if (pcx != _lastPlayerCx || pcz != _lastPlayerCz)
        {
            _lastPlayerCx = pcx;
            _lastPlayerCz = pcz;
            StreamChunksAround(pcx, pcz);
        }

        UpdateCloudDrift((float)delta, focusPos);
        UpdateWeatherParticles((float)delta, focusPos);
        FrameProfiler.EndTerrain(t0);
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
        _chunkData.Clear();
        _depositsById.Clear();
        _pendingJobs.Clear();
        while (_completedChunks.TryDequeue(out _)) { }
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
                    CommitChunkToScene(data, createColliders: false, includeGrass: false);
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
                    CommitChunkToScene(data, createColliders: true, includeGrass: true);
                }
            }
            StreamChunksAround(0, 0);
        }
    }

    private void StreamChunksAround(int centerCx, int centerCz)
    {
        if (Generator == null) return;

        var toUnload = new List<(int cx, int cz)>();
        foreach (var key in _activeChunks.Keys)
        {
            if (Mathf.Abs(key.cx - centerCx) > UnloadRadiusChunks ||
                Mathf.Abs(key.cz - centerCz) > UnloadRadiusChunks)
            {
                toUnload.Add(key);
            }
        }

        foreach (var key in toUnload)
        {
            _activeChunks[key].QueueFree();
            _activeChunks.Remove(key);
            if (_chunkData.TryGetValue(key, out WorldChunkData? oldData))
            {
                foreach (MineralDeposit d in oldData.Deposits)
                {
                    _depositsById.Remove(d.Id);
                }
                _chunkData.Remove(key);
            }
        }

        for (int cz = centerCz - LoadRadiusChunks; cz <= centerCz + LoadRadiusChunks; cz++)
        {
            for (int cx = centerCx - LoadRadiusChunks; cx <= centerCx + LoadRadiusChunks; cx++)
            {
                var key = (cx, cz);
                if (_activeChunks.ContainsKey(key) || _pendingJobs.Contains(key)) continue;

                _pendingJobs.Add(key);
                InfiniteWorldGenerator gen = Generator;
                int size = _chunkSize;
                int capX = cx;
                int capZ = cz;

                Task.Run(() =>
                {
                    WorldChunkData data = gen.GenerateChunk(capX, capZ, size);
                    _completedChunks.Enqueue(data);
                });
            }
        }
    }

    private void CommitChunkToScene(WorldChunkData data, bool createColliders, bool includeGrass)
    {
        if (Generator == null || _chunksRoot == null) return;

        var key = (data.ChunkX, data.ChunkZ);
        _chunkData[key] = data;

        var chunkNode = new Node3D { Name = $"Chunk_{data.ChunkX}_{data.ChunkZ}" };

        ArrayMesh terrainMesh = TerrainMeshBuilder.BuildChunkMesh(data);
        var terrainInst = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = terrainMesh,
            MaterialOverride = _worldMaterial
        };
        chunkNode.AddChild(terrainInst);

        if (createColliders)
        {
            var body = new StaticBody3D { Name = "ColliderBody" };
            body.AddChild(new CollisionShape3D { Shape = terrainMesh.CreateTrimeshShape() });
            terrainInst.AddChild(body);
        }

        ArrayMesh? waterMesh = WaterMeshBuilder.BuildChunkWaterMesh(data);
        if (waterMesh != null)
        {
            chunkNode.AddChild(new MeshInstance3D
            {
                Name = "Water",
                Mesh = waterMesh,
                MaterialOverride = _waterMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        if (includeGrass)
        {
            MultiMesh? grassMm = PlainsGrassRenderer.BuildChunkGrassMultiMesh(data, Generator, _seed, _sharedGrassTuft);
            if (grassMm != null)
            {
                for (int i = 0; i < _grassMasks.Count; i++)
                {
                    ApplyMaskToMultiMesh(grassMm, _grassMasks[i].x, _grassMasks[i].z, _grassMasks[i].half);
                }
                chunkNode.AddChild(new MultiMeshInstance3D
                {
                    Name = "Grass",
                    Multimesh = grassMm,
                    MaterialOverride = _grassMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    VisibilityRangeEnd = 100.0f,
                    VisibilityRangeEndMargin = 8.0f,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self
                });
            }
        }

        foreach (MineralDeposit d in data.Deposits)
        {
            _depositsById[d.Id] = d;
            chunkNode.AddChild(MineralDepositView.CreateDepositNode(d, Generator, _worldMaterial, createColliders));
        }

        if (includeGrass)
        {
            AddChunkNatureProps(chunkNode, data);
        }

        _chunksRoot.AddChild(chunkNode);
        _activeChunks[key] = chunkNode;
    }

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

    private void BuildOvercastCanopy()
    {
        if (_cloudsRoot == null) return;
        var st = Structures.MeshBuilderUtil.BeginFlatMesh();
        const int rings = 6;
        const int segs = 16;
        const float maxR = 280.0f;
        var rng = new Random(_seed ^ 0x9C11);

        var ringPts = new Vector3[rings + 1, segs];
        for (int r = 0; r <= rings; r++)
        {
            float frac = r / (float)rings;
            float rad = frac * maxR;
            for (int s = 0; s < segs; s++)
            {
                float a = (s / (float)segs) * Mathf.Tau;
                float bump = (float)(rng.NextDouble() * 4.5 - 2.25) * (0.4f + frac);
                float domeDrop = frac * frac * 14.0f;
                ringPts[r, s] = new Vector3(Mathf.Cos(a) * rad, 56.0f - domeDrop + bump, Mathf.Sin(a) * rad);
            }
        }

        Color cLight = new(0.60f, 0.63f, 0.66f);
        Color cDark = new(0.46f, 0.50f, 0.54f);
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int sn = (s + 1) % segs;
                Color col = (r + s) % 2 == 0 ? cLight : cDark;
                Vector3 a = ringPts[r, s];
                Vector3 b = ringPts[r + 1, s];
                Vector3 c = ringPts[r + 1, sn];
                Vector3 d = ringPts[r, sn];
                st.SetColor(col);
                st.AddVertex(a);
                st.AddVertex(b);
                st.AddVertex(c);
                st.AddVertex(a);
                st.AddVertex(c);
                st.AddVertex(d);
            }
        }
        st.GenerateNormals();

        _overcastCanopyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.60f, 0.64f, 0.0f),
            VertexColorUseAsAlbedo = true,
            Roughness = 1.0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        _overcastCanopy = new MeshInstance3D
        {
            Name = "OvercastCloudCanopy",
            Mesh = st.Commit(),
            MaterialOverride = _overcastCanopyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _cloudsRoot.AddChild(_overcastCanopy);

        _worldEnv ??= GetNodeOrNull<WorldEnvironment>("../WorldEnvironment");
        _sunLight ??= GetNodeOrNull<DirectionalLight3D>("../Sun");
    }

    private void UpdateOvercastSky(float dt, bool overcastActive)
    {
        float target = overcastActive ? 1.0f : 0.0f;
        _overcastFactor = Mathf.Lerp(_overcastFactor, target, Mathf.Clamp(dt * 0.65f, 0.0f, 1.0f));

        if (_overcastCanopy != null && _overcastCanopyMat != null)
        {
            _overcastCanopy.Visible = _overcastFactor > 0.02f;
            _overcastCanopyMat.AlbedoColor = new Color(0.54f, 0.58f, 0.62f, _overcastFactor * 0.78f);
        }

        if (_worldEnv?.Environment?.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
        {
            sky.SkyTopColor = new Color(0.30f, 0.44f, 0.56f).Lerp(new Color(0.32f, 0.36f, 0.40f), _overcastFactor);
            sky.SkyHorizonColor = new Color(0.56f, 0.62f, 0.58f).Lerp(new Color(0.45f, 0.48f, 0.50f), _overcastFactor);
            sky.GroundHorizonColor = new Color(0.50f, 0.55f, 0.51f).Lerp(new Color(0.38f, 0.41f, 0.43f), _overcastFactor);
        }

        if (_sunLight != null)
        {
            _sunLight.LightEnergy = Mathf.Lerp(1.45f, 0.88f, _overcastFactor);
        }
    }

    private void UpdateCloudDrift(float dt, Vector3 focusPos)
    {
        if (_cloudsRoot == null || !IsInstanceValid(_cloudsRoot)) return;
        _cloudDriftTime += dt;
        _cloudsRoot.Position = new Vector3(focusPos.X, 0.0f, focusPos.Z);
        _cloudsRoot.RotateY(0.006f * dt);
    }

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
            InstanceCount = count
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

    private void UpdateWeatherParticles(float dt, Vector3 focusPos)
    {
        if (_weatherInst == null || _weatherMm == null || Generator == null) return;

        _weatherCycleTimer += dt;
        if (_weatherCycleTimer >= 75.0f)
        {
            _weatherCycleTimer = 0.0f;
            _plainsRaining = !_plainsRaining;
        }

        TerrainBiome b = Generator.SampleBiome(focusPos.X, focusPos.Z).Biome;
        bool isPrecipOvercast = b == TerrainBiome.Mountains || (b == TerrainBiome.Plains && _plainsRaining);
        UpdateOvercastSky(dt, isPrecipOvercast);
        bool active = isPrecipOvercast || b == TerrainBiome.Volcanic;
        _weatherInst.Visible = active;
        if (!active) return;

        float fallSpeed;
        Vector3 scale;
        float sway;
        if (b == TerrainBiome.Mountains)
        {
            _weatherInst.MaterialOverride = _snowMat;
            fallSpeed = 2.6f;
            scale = new Vector3(1.8f, 0.42f, 1.8f);
            sway = 1.1f;
        }
        else if (b == TerrainBiome.Volcanic)
        {
            _weatherInst.MaterialOverride = _ashMat;
            fallSpeed = -1.4f;
            scale = new Vector3(1.5f, 0.38f, 1.5f);
            sway = 0.9f;
        }
        else
        {
            _weatherInst.MaterialOverride = _rainMat;
            fallSpeed = 16.5f;
            scale = new Vector3(0.55f, 1.45f, 0.55f);
            sway = 0.15f;
        }

        Basis scaledBasis = Basis.Identity.Scaled(scale);
        for (int i = 0; i < _weatherOffsets.Length; i++)
        {
            Vector3 o = _weatherOffsets[i];
            o.Y -= fallSpeed * dt;
            o.X += Mathf.Sin(_cloudDriftTime * 1.6f + i) * sway * dt;
            if (o.Y < -1.0f) o.Y += 18.0f;
            else if (o.Y > 17.5f) o.Y -= 18.0f;
            _weatherOffsets[i] = o;
            _weatherMm.SetInstanceTransform(i, new Transform3D(scaledBasis, focusPos + o));
        }
    }

    private void AddChunkNatureProps(Node3D chunkNode, WorldChunkData data)
    {
        if (Generator == null) return;
        var trees = new List<Transform3D>();
        var boulders = new List<Transform3D>();

        int hash = data.ChunkX * 73856093 ^ data.ChunkZ * 19349663 ^ _seed;
        var rng = new Random(hash);
        float span = _chunkSize * _tileSize;
        float baseX = data.ChunkX * span;
        float baseZ = data.ChunkZ * span;

        for (int i = 0; i < 22; i++)
        {
            float wx = baseX + (float)rng.NextDouble() * span;
            float wz = baseZ + (float)rng.NextDouble() * span;
            if (wx * wx + wz * wz < 22.0f * 22.0f) continue;

            float h = Generator.SampleHeight(wx, wz);
            if (h < Generator.WaterLevel + 0.65f) continue;

            bool nearDeposit = false;
            foreach (MineralDeposit d in data.Deposits)
            {
                float dx = d.WorldX - wx;
                float dz = d.WorldZ - wz;
                if (dx * dx + dz * dz < 11.0f * 11.0f) { nearDeposit = true; break; }
            }
            if (nearDeposit) continue;

            bool masked = false;
            for (int m = 0; m < _grassMasks.Count; m++)
            {
                float mh = _grassMasks[m].half + 2.2f;
                if (Mathf.Abs(wx - _grassMasks[m].x) <= mh && Mathf.Abs(wz - _grassMasks[m].z) <= mh)
                {
                    masked = true;
                    break;
                }
            }
            if (masked) continue;

            TerrainBiome biome = Generator.SampleBiome(wx, wz).Biome;
            float yaw = (float)rng.NextDouble() * Mathf.Tau;
            if (biome == TerrainBiome.Plains && i < 14)
            {
                float sc = 0.85f + (float)rng.NextDouble() * 0.65f;
                Basis b = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(new Vector3(sc, sc * (0.9f + (float)rng.NextDouble() * 0.35f), sc));
                trees.Add(new Transform3D(b, new Vector3(wx, h - 0.15f, wz)));
            }
            else if (biome is TerrainBiome.Plains or TerrainBiome.Mountains)
            {
                float sc = 0.65f + (float)rng.NextDouble() * 0.95f;
                Basis b = Basis.FromEuler(new Vector3((float)rng.NextDouble() * 0.3f, yaw, (float)rng.NextDouble() * 0.3f)).Scaled(new Vector3(sc, sc * 0.72f, sc));
                boulders.Add(new Transform3D(b, new Vector3(wx, h - 0.12f, wz)));
            }
        }

        var propColliders = new Node3D { Name = "NaturePropColliders" };
        chunkNode.AddChild(propColliders);

        if (trees.Count > 0)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = _sharedTreeMesh,
                InstanceCount = trees.Count
            };
            for (int i = 0; i < trees.Count; i++)
            {
                mm.SetInstanceTransform(i, trees[i]);
                var tb = new StaticBody3D { Position = trees[i].Origin + Vector3.Up * 1.6f };
                tb.SetMeta("prop_x", trees[i].Origin.X);
                tb.SetMeta("prop_z", trees[i].Origin.Z);
                tb.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.42f, Height = 3.2f } });
                propColliders.AddChild(tb);
            }
            chunkNode.AddChild(new MultiMeshInstance3D
            {
                Name = "PlainsTrees",
                Multimesh = mm,
                MaterialOverride = _worldMaterial,
                VisibilityRangeEnd = 145.0f
            });
        }

        if (boulders.Count > 0)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = _sharedBoulderMesh,
                InstanceCount = boulders.Count
            };
            for (int i = 0; i < boulders.Count; i++)
            {
                mm.SetInstanceTransform(i, boulders[i]);
                var bb = new StaticBody3D { Position = boulders[i].Origin + Vector3.Up * 0.45f };
                bb.SetMeta("prop_x", boulders[i].Origin.X);
                bb.SetMeta("prop_z", boulders[i].Origin.Z);
                bb.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.85f } });
                propColliders.AddChild(bb);
            }
            chunkNode.AddChild(new MultiMeshInstance3D
            {
                Name = "Boulders",
                Multimesh = mm,
                MaterialOverride = _worldMaterial,
                VisibilityRangeEnd = 135.0f
            });
        }
    }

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

    private static ArrayMesh BuildLowPolyBoulderMesh()
    {
        var st = Structures.MeshBuilderUtil.BeginFlatMesh();
        Color rock = new(0.40f, 0.42f, 0.39f);
        Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.0f, 0.45f, 0.0f), 0.95f, 97, rock);
        Structures.MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.65f, 0.28f, 0.35f), 0.52f, 131, rock * 0.92f);
        return st.Commit();
    }

    private static ShaderMaterial CreateDefaultMaterial()
    {
        var shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        return new ShaderMaterial { Shader = shader };
    }
}
