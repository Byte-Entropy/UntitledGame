using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Deterministically spawns harvestable wild berry bushes across Plains chunks around the player.
 * Harvested via [F] in BuildController (grants ItemId.WildBerry, regrows after 75s)
 * and queried by BiomeWildlifeManager to attract grazing wildlife.
 */
public partial class FruitBushManager : Node3D
{
    private const int ChunkRadius = 2;
    private const int UnloadRadius = 3;
    private const int BushesPerChunk = 3;
    private const float RegrowSeconds = 75.0f;

    /*
     * Tracks a spawned berry bush node, its owning chunk, berry cluster mesh, and regrowth timer.
     */
    private sealed class BushEntry
    {
        public int Id;
        public (int cx, int cz) Chunk;
        public Vector3 Position;
        public Node3D Node = null!;
        public MeshInstance3D BerriesMesh = null!;
        public float RegrowTimer;
        public bool IsRipe => RegrowTimer <= 0.0f;
    }

    public event Action<string>? BushToast;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private readonly Dictionary<int, BushEntry> _bushesById = new();
    private readonly Dictionary<(int cx, int cz), List<int>> _bushesByChunk = new();
    private readonly HashSet<(int cx, int cz)> _visitedChunks = new();
    private ArrayMesh _shrubMesh = null!;
    private ArrayMesh _berryMesh = null!;
    private Material _shrubMat = null!;
    private Material _berryMat = null!;
    private int _lastPlayerCx = int.MinValue;
    private int _lastPlayerCz = int.MinValue;
    private int _nextId = 1;

    /*
     * Binds references to the player and terrain view used for chunk streaming and placement.
     */
    public void Initialize(PlayerController? player, WorldTerrainView? terrain)
    {
        _player = player;
        _terrain = terrain;
    }

    /*
     * Builds shared shrub and berry cluster ArrayMeshes and materials reused by all bush instances.
     */
    public override void _Ready()
    {
        _shrubMat = MeshBuilderUtil.LoadWorldMaterial();
        _berryMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            EmissionEnabled = true,
            Emission = new Color(0.55f, 0.08f, 0.22f),
            EmissionEnergyMultiplier = 0.22f
        };
        _shrubMesh = BuildShrubMesh();
        _berryMesh = BuildBerryClusterMesh();
    }

    /*
     * Returns true if the bush with the given id exists and currently has ripe berries.
     */
    public bool IsBushRipe(int id) => _bushesById.TryGetValue(id, out BushEntry? b) && b.IsRipe;

    /*
     * Harvests a ripe bush, hides its berry cluster mesh for RegrowSeconds, and adds
     * 2-3 wild berries to the player's inventory.
     */
    public bool TryHarvestBush(int id, PlayerController player)
    {
        if (!_bushesById.TryGetValue(id, out BushEntry? b)) return false;
        if (!b.IsRipe)
        {
            BushToast?.Invoke("BERRY BUSH IS REGROWING");
            return false;
        }

        b.RegrowTimer = RegrowSeconds;
        if (IsInstanceValid(b.BerriesMesh)) b.BerriesMesh.Visible = false;

        int gained = 2 + (id & 1);
        player.AddItem(ItemId.WildBerry, gained);
        IndustrialAudioManager.PlayUiClick();
        BushToast?.Invoke($"PICKED {gained}x WILD BERRY (+18 HP EACH)");
        return true;
    }

    /*
     * Finds the closest ripe bush within maxRadius of pos for passive wildlife grazing.
     */
    public bool TryFindNearestRipeBush(Vector3 pos, float maxRadius, out Vector3 bushPos)
    {
        bushPos = Vector3.Zero;
        float bestSq = maxRadius * maxRadius;
        bool found = false;

        foreach (BushEntry b in _bushesById.Values)
        {
            if (!b.IsRipe) continue;
            float dSq = b.Position.DistanceSquaredTo(pos);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bushPos = b.Position;
                found = true;
            }
        }
        return found;
    }

    /*
     * Advances berry regrowth timers and streams bush chunks in/out when the player
     * crosses a terrain chunk boundary.
     */
    public override void _Process(double delta)
    {
        if (_player == null || _terrain?.Generator == null) return;
        float dt = (float)delta;

        foreach (BushEntry b in _bushesById.Values)
        {
            if (b.RegrowTimer > 0.0f)
            {
                b.RegrowTimer -= dt;
                if (b.RegrowTimer <= 0.0f)
                {
                    b.RegrowTimer = 0.0f;
                    if (IsInstanceValid(b.BerriesMesh)) b.BerriesMesh.Visible = true;
                }
            }
        }

        float chunkSpan = _terrain.ChunkSize * _terrain.TileSize;
        int pcx = Mathf.FloorToInt(_player.GlobalPosition.X / chunkSpan);
        int pcz = Mathf.FloorToInt(_player.GlobalPosition.Z / chunkSpan);
        if (pcx != _lastPlayerCx || pcz != _lastPlayerCz)
        {
            _lastPlayerCx = pcx;
            _lastPlayerCz = pcz;
            RefreshChunksAround(pcx, pcz, chunkSpan);
        }
    }

    /*
     * Unloads bush chunks beyond UnloadRadius and deterministically populates new
     * chunks within ChunkRadius around the player's current chunk (pcx, pcz).
     */
    private void RefreshChunksAround(int pcx, int pcz, float chunkSpan)
    {
        if (_terrain?.Generator == null) return;

        List<(int cx, int cz)>? toRemove = null;
        foreach (var key in _visitedChunks)
        {
            int dist = Math.Max(Math.Abs(key.cx - pcx), Math.Abs(key.cz - pcz));
            if (dist > UnloadRadius) (toRemove ??= new List<(int, int)>()).Add(key);
        }
        if (toRemove != null)
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                var key = toRemove[i];
                _visitedChunks.Remove(key);
                if (_bushesByChunk.Remove(key, out List<int>? ids))
                {
                    for (int j = 0; j < ids.Count; j++)
                    {
                        if (_bushesById.Remove(ids[j], out BushEntry? b) && IsInstanceValid(b.Node))
                        {
                            b.Node.QueueFree();
                        }
                    }
                }
            }
        }

        InfiniteWorldGenerator gen = _terrain.Generator;
        for (int dz = -ChunkRadius; dz <= ChunkRadius; dz++)
        {
            for (int dx = -ChunkRadius; dx <= ChunkRadius; dx++)
            {
                var key = (pcx + dx, pcz + dz);
                if (_visitedChunks.Contains(key)) continue;
                _visitedChunks.Add(key);
                SpawnChunkBushes(key, gen, chunkSpan);
            }
        }
    }

    /*
     * Deterministically places up to BushesPerChunk berry bushes on flat, dry Plains
     * spots within the given chunk, attaching shared meshes and a StaticBody3D collider.
     */
    private void SpawnChunkBushes((int cx, int cz) key, InfiniteWorldGenerator gen, float chunkSpan)
    {
        // Seed RNG from chunk coordinates and world seed for deterministic placement.
        int hash = key.cx * 92837111 ^ key.cz * 689287499 ^ gen.Seed ^ 0x4B17F;
        var rng = new Random(hash);
        float baseX = key.cx * chunkSpan;
        float baseZ = key.cz * chunkSpan;
        List<int>? ids = null;

        for (int attempt = 0; attempt < 12 && (ids == null || ids.Count < BushesPerChunk); attempt++)
        {
            float wx = baseX + (float)rng.NextDouble() * chunkSpan;
            float wz = baseZ + (float)rng.NextDouble() * chunkSpan;
            // Keep the initial spawn clearing free of bushes.
            if (wx * wx + wz * wz < 16.0f * 16.0f) continue;

            float gy = gen.SampleHeight(wx, wz);
            if (gy < gen.WaterLevel + 0.55f) continue;

            TerrainBiome biome = gen.SampleBiome(wx, wz).Biome;
            if (biome != TerrainBiome.Plains) continue;

            // Reject steep slopes by finite-difference height check.
            float hX = gen.SampleHeight(wx + 1.2f, wz);
            float hZ = gen.SampleHeight(wx, wz + 1.2f);
            if (Mathf.Abs(hX - gy) > 0.65f || Mathf.Abs(hZ - gy) > 0.65f) continue;

            int id = _nextId++;
            var node = new Node3D
            {
                Name = $"FruitBush_{id}",
                Position = new Vector3(wx, gy - 0.06f, wz),
                Rotation = new Vector3(0.0f, (float)rng.NextDouble() * Mathf.Tau, 0.0f)
            };
            float sc = 0.88f + (float)rng.NextDouble() * 0.34f;
            node.Scale = new Vector3(sc, sc, sc);

            node.AddChild(new MeshInstance3D
            {
                Name = "ShrubMesh",
                Mesh = _shrubMesh,
                MaterialOverride = _shrubMat
            });

            var berries = new MeshInstance3D
            {
                Name = "BerriesMesh",
                Mesh = _berryMesh,
                MaterialOverride = _berryMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            node.AddChild(berries);

            var body = new StaticBody3D { Name = "BushCollider", Position = new Vector3(0.0f, 0.45f, 0.0f) };
            body.SetMeta("bush_id", id);
            body.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.85f } });
            node.AddChild(body);

            AddChild(node);

            var entry = new BushEntry
            {
                Id = id,
                Chunk = key,
                Position = node.Position,
                Node = node,
                BerriesMesh = berries,
                RegrowTimer = 0.0f
            };
            _bushesById[id] = entry;
            (ids ??= new List<int>()).Add(id);
        }

        if (ids != null) _bushesByChunk[key] = ids;
    }

    /*
     * Builds the shared flat-shaded foliage ArrayMesh composed of four faceted clouds.
     */
    private static ArrayMesh BuildShrubMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color leafDark = new(0.16f, 0.34f, 0.16f);
        Color leafMid = new(0.22f, 0.44f, 0.19f);
        Color leafLight = new(0.28f, 0.50f, 0.22f);

        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.0f, 0.44f, 0.0f), 0.58f, 11, leafDark);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(-0.36f, 0.34f, 0.18f), 0.42f, 23, leafMid);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.34f, 0.36f, -0.14f), 0.44f, 37, leafMid);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.08f, 0.66f, 0.10f), 0.36f, 53, leafLight);
        return st.Commit();
    }

    /*
     * Builds the shared berry cluster ArrayMesh toggled off while a bush is regrowing.
     */
    private static ArrayMesh BuildBerryClusterMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color berryA = new(0.84f, 0.14f, 0.34f);
        Color berryB = new(0.68f, 0.12f, 0.42f);
        Vector3[] spots =
        {
            new(-0.38f, 0.52f, 0.34f),
            new(0.42f, 0.48f, 0.22f),
            new(0.04f, 0.84f, 0.26f),
            new(-0.18f, 0.68f, -0.34f),
            new(0.30f, 0.58f, -0.36f),
            new(-0.48f, 0.34f, -0.06f),
            new(0.18f, 0.42f, 0.48f),
            new(-0.08f, 0.78f, -0.04f),
            new(0.48f, 0.38f, 0.02f)
        };
        for (int i = 0; i < spots.Length; i++)
        {
            MeshBuilderUtil.AddFacetedCloud(st, spots[i], 0.075f, 101 + i * 17, (i & 1) == 0 ? berryA : berryB);
        }
        return st.Commit();
    }
}
