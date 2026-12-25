using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Deterministically spawns harvestable wild berry bushes (Plains), oasis palm trees
 * (SaltFlats/Desert oases), and damaging cactuses with rare flowers & CactusFruit (SaltFlats).
 * - Culled permanently under placed foundations/structures via WorldTerrainView.FootprintMasked.
 * - Harvested fruits regrow after rain clears (WorldTerrainView.IsRaining transitions true -> false).
 */
public partial class FruitBushManager : Node3D
{
    private const int ChunkRadius = 2;
    private const int UnloadRadius = 3;
    private const int BushesPerChunk = 3;
    private const int PalmsPerChunk = 3;
    private const int CactusesPerChunk = 2;
    private const float CactusDamage = 6.0f;
    private const float CactusDamageCooldown = 0.85f;

    private enum FloraKind : byte
    {
        BerryBush = 0,
        Cactus = 1
    }

    private sealed class FloraEntry
    {
        public int Id;
        public FloraKind Kind;
        public (int cx, int cz) Chunk;
        public Vector3 Position;
        public Node3D Node = null!;
        public MeshInstance3D? FruitMesh;
        public bool HasFruit;
        public bool IsRipe;
    }

    public event Action<string>? BushToast;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private readonly Dictionary<int, FloraEntry> _floraById = new();
    private readonly Dictionary<(int cx, int cz), List<int>> _floraByChunk = new();
    private readonly Dictionary<(int cx, int cz), List<Node3D>> _palmsByChunk = new();
    private readonly List<Vector3> _cactusPositions = new();
    private readonly HashSet<(int cx, int cz)> _visitedChunks = new();

    private ArrayMesh _shrubMesh = null!;
    private ArrayMesh _berryMesh = null!;
    private ArrayMesh _palmMesh = null!;
    private ArrayMesh _cactusMesh = null!;
    private ArrayMesh _cactusFlowerMesh = null!;
    private ArrayMesh _cactusFruitMesh = null!;

    private Material _shrubMat = null!;
    private Material _berryMat = null!;
    private Material _cactusMat = null!;
    private Material _flowerMat = null!;

    private int _lastPlayerCx = int.MinValue;
    private int _lastPlayerCz = int.MinValue;
    private int _nextId = 1;
    private bool _wasRaining;
    private float _cactusHitTimer;

    /*
     * Binds references to the player and terrain view used for chunk streaming, rain, and masks.
     */
    public void Initialize(PlayerController? player, WorldTerrainView? terrain)
    {
        _player = player;
        _terrain = terrain;
    }

    /*
     * Builds shared outlined meshes and materials reused across all flora instances.
     */
    public override void _Ready()
    {
        Material baseWorld = MeshBuilderUtil.LoadWorldMaterial();
        _shrubMat = OutlineUtil.WithOutline(baseWorld, 0.026f, 70.0f);
        _cactusMat = OutlineUtil.WithOutline(baseWorld, 0.028f, 75.0f);
        _berryMat = OutlineUtil.WithOutline(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            EmissionEnabled = true,
            Emission = new Color(0.55f, 0.08f, 0.22f),
            EmissionEnergyMultiplier = 0.22f
        }, 0.015f, 45.0f);
        _flowerMat = OutlineUtil.WithOutline(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.6f,
            EmissionEnabled = true,
            Emission = new Color(0.88f, 0.35f, 0.56f),
            EmissionEnergyMultiplier = 0.25f
        }, 0.014f, 45.0f);

        _shrubMesh = BuildShrubMesh();
        _berryMesh = BuildBerryClusterMesh();
        _palmMesh = BuildPalmTreeMesh();
        _cactusMesh = BuildCactusMesh();
        _cactusFlowerMesh = BuildCactusFlowerMesh();
        _cactusFruitMesh = BuildCactusFruitMesh();
    }

    /*
     * Returns true if the bush/cactus with the given id exists and currently has ripe fruit.
     */
    public bool IsBushRipe(int id) => _floraById.TryGetValue(id, out FloraEntry? b) && b.HasFruit && b.IsRipe;

    /*
     * Returns the display label for the HUD [F] prompt ("WILD BERRY BUSH" or "CACTUS").
     */
    public string GetInteractLabel(int id)
    {
        if (!_floraById.TryGetValue(id, out FloraEntry? b)) return "WILD FLORA";
        if (b.Kind == FloraKind.Cactus)
        {
            if (!b.HasFruit) return "PRICKLY CACTUS";
            return b.IsRipe ? "CACTUS FRUIT" : "CACTUS (NEEDS RAIN)";
        }
        return b.IsRipe ? "WILD BERRY BUSH" : "BERRY BUSH (NEEDS RAIN)";
    }

    /*
     * Removes any berry bushes, cactuses, and palm trees inside a placed structure's footprint.
     * Because WorldTerrainView persists the mask, they will not respawn when chunks reload.
     */
    public void CullUnderBox(Vector3 worldCenter, float halfExtent)
    {
        float pad = halfExtent + 1.4f;

        List<int>? removeFlora = null;
        foreach (FloraEntry f in _floraById.Values)
        {
            if (Mathf.Abs(f.Position.X - worldCenter.X) <= pad && Mathf.Abs(f.Position.Z - worldCenter.Z) <= pad)
            {
                (removeFlora ??= new List<int>()).Add(f.Id);
            }
        }
        if (removeFlora != null)
        {
            for (int i = 0; i < removeFlora.Count; i++)
            {
                int id = removeFlora[i];
                if (_floraById.Remove(id, out FloraEntry? f))
                {
                    if (_floraByChunk.TryGetValue(f.Chunk, out List<int>? list)) list.Remove(id);
                    if (IsInstanceValid(f.Node)) f.Node.QueueFree();
                }
            }
            RebuildCactusList();
        }

        foreach (var kvp in _palmsByChunk)
        {
            List<Node3D> list = kvp.Value;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Node3D p = list[i];
                if (!IsInstanceValid(p) ||
                    (Mathf.Abs(p.Position.X - worldCenter.X) <= pad + 1.2f && Mathf.Abs(p.Position.Z - worldCenter.Z) <= pad + 1.2f))
                {
                    if (IsInstanceValid(p)) p.QueueFree();
                    list.RemoveAt(i);
                }
            }
        }
    }

    /*
     * Harvests ripe berries or cactus fruit and marks the plant empty until rain clears.
     */
    public bool TryHarvestBush(int id, PlayerController player)
    {
        if (!_floraById.TryGetValue(id, out FloraEntry? f)) return false;
        if (!f.HasFruit)
        {
            BushToast?.Invoke("NO FRUIT ON THIS CACTUS");
            return false;
        }
        if (!f.IsRipe)
        {
            BushToast?.Invoke(f.Kind == FloraKind.Cactus ? "CACTUS REGROWS AFTER RAIN" : "BERRY BUSH REGROWS AFTER RAIN");
            return false;
        }

        f.IsRipe = false;
        if (f.FruitMesh != null && IsInstanceValid(f.FruitMesh)) f.FruitMesh.Visible = false;

        if (f.Kind == FloraKind.Cactus)
        {
            player.AddItem(ItemId.CactusFruit, 1);
            IndustrialAudioManager.PlayUiClick();
            BushToast?.Invoke("PICKED 1x CACTUS FRUIT (+24 HP)");
        }
        else
        {
            int gained = 2 + (id & 1);
            player.AddItem(ItemId.WildBerry, gained);
            IndustrialAudioManager.PlayUiClick();
            BushToast?.Invoke($"PICKED {gained}x WILD BERRY (+18 HP EACH)");
        }
        return true;
    }

    /*
     * Finds the closest ripe berry bush within maxRadius of pos for passive wildlife grazing.
     */
    public bool TryFindNearestRipeBush(Vector3 pos, float maxRadius, out Vector3 bushPos)
    {
        bushPos = Vector3.Zero;
        float bestSq = maxRadius * maxRadius;
        bool found = false;

        foreach (FloraEntry b in _floraById.Values)
        {
            if (b.Kind != FloraKind.BerryBush || !b.HasFruit || !b.IsRipe) continue;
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
     * Checks rain transitions to regrow fruits after rain, applies cactus contact damage,
     * and streams flora chunks in/out when the player crosses chunk boundaries.
     */
    public override void _Process(double delta)
    {
        if (_player == null || _terrain?.Generator == null) return;
        float dt = (float)delta;

        bool raining = _terrain.IsRaining;
        if (_wasRaining && !raining)
        {
            RegrowAllFruits();
        }
        _wasRaining = raining;

        if (_cactusHitTimer > 0.0f) _cactusHitTimer -= dt;
        else CheckCactusDamage();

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

    private void RegrowAllFruits()
    {
        int regrown = 0;
        foreach (FloraEntry f in _floraById.Values)
        {
            if (!f.HasFruit || f.IsRipe) continue;
            // Double-check against foundation masks so nothing regrows under a built floor.
            if (_terrain != null && _terrain.IsPosMasked(f.Position.X, f.Position.Z, 1.0f)) continue;
            f.IsRipe = true;
            if (f.FruitMesh != null && IsInstanceValid(f.FruitMesh)) f.FruitMesh.Visible = true;
            regrown++;
        }
        if (regrown > 0) BushToast?.Invoke($"RAIN CLEARED — {regrown} PLANT{(regrown == 1 ? "" : "S")} REGROWN");
    }

    private void CheckCactusDamage()
    {
        if (_player == null || _player.IsNoclip || _player.IsDying) return;
        Vector3 p = _player.GlobalPosition;
        for (int i = 0; i < _cactusPositions.Count; i++)
        {
            Vector3 c = _cactusPositions[i];
            float dx = p.X - c.X;
            float dz = p.Z - c.Z;
            if (dx * dx + dz * dz <= 1.05f * 1.05f && p.Y >= c.Y - 0.5f && p.Y <= c.Y + 2.8f)
            {
                _cactusHitTimer = CactusDamageCooldown;
                _player.TakeDamage(CactusDamage);
                BushToast?.Invoke($"PRICKED BY CACTUS (-{CactusDamage:F0} HP)");
                return;
            }
        }
    }

    private void RebuildCactusList()
    {
        _cactusPositions.Clear();
        foreach (FloraEntry f in _floraById.Values)
        {
            if (f.Kind == FloraKind.Cactus) _cactusPositions.Add(f.Position);
        }
    }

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
                if (_floraByChunk.Remove(key, out List<int>? ids))
                {
                    for (int j = 0; j < ids.Count; j++)
                    {
                        if (_floraById.Remove(ids[j], out FloraEntry? f) && IsInstanceValid(f.Node))
                        {
                            f.Node.QueueFree();
                        }
                    }
                }
                if (_palmsByChunk.Remove(key, out List<Node3D>? palms))
                {
                    for (int j = 0; j < palms.Count; j++)
                    {
                        if (IsInstanceValid(palms[j])) palms[j].QueueFree();
                    }
                }
            }
            RebuildCactusList();
        }

        InfiniteWorldGenerator gen = _terrain.Generator;
        for (int dz = -ChunkRadius; dz <= ChunkRadius; dz++)
        {
            for (int dx = -ChunkRadius; dx <= ChunkRadius; dx++)
            {
                var key = (pcx + dx, pcz + dz);
                if (_visitedChunks.Contains(key)) continue;
                _visitedChunks.Add(key);
                SpawnChunkFlora(key, gen, chunkSpan);
            }
        }
    }

    private void SpawnChunkFlora((int cx, int cz) key, InfiniteWorldGenerator gen, float chunkSpan)
    {
        int hash = key.cx * 92837111 ^ key.cz * 689287499 ^ gen.Seed ^ 0x4B17F;
        var rng = new Random(hash);
        float baseX = key.cx * chunkSpan;
        float baseZ = key.cz * chunkSpan;
        List<int>? floraIds = null;
        List<Node3D>? palmNodes = null;

        int bushCount = 0;
        int cactusCount = 0;
        int palmCount = 0;

        for (int attempt = 0; attempt < 24; attempt++)
        {
            float wx = baseX + (float)rng.NextDouble() * chunkSpan;
            float wz = baseZ + (float)rng.NextDouble() * chunkSpan;
            if (wx * wx + wz * wz < 16.0f * 16.0f) continue;

            // Never spawn flora on top of placed foundations/structures.
            if (_terrain != null && _terrain.IsPosMasked(wx, wz, 1.2f)) continue;

            float gy = gen.SampleHeight(wx, wz);
            if (gy < gen.WaterLevel + 0.35f) continue;

            float hX = gen.SampleHeight(wx + 1.2f, wz);
            float hZ = gen.SampleHeight(wx, wz + 1.2f);
            if (Mathf.Abs(hX - gy) > 0.72f || Mathf.Abs(hZ - gy) > 0.72f) continue;

            BiomeSample sample = gen.SampleBiome(wx, wz);

            if (sample.Biome == TerrainBiome.Plains && bushCount < BushesPerChunk && gy >= gen.WaterLevel + 0.55f)
            {
                int id = SpawnBerryBush(key, wx, gy, wz, rng);
                (floraIds ??= new List<int>()).Add(id);
                bushCount++;
            }
            else if (sample.Biome == TerrainBiome.SaltFlats)
            {
                // Palm trees cluster around oases and shallow desert shorelines.
                bool oasisSpot = sample.IsOasis || gy <= gen.WaterLevel + 2.6f;
                if (oasisSpot && palmCount < PalmsPerChunk)
                {
                    Node3D palm = SpawnPalmTree(wx, gy, wz, rng);
                    (palmNodes ??= new List<Node3D>()).Add(palm);
                    palmCount++;
                }
                else if (cactusCount < CactusesPerChunk && gy >= gen.WaterLevel + 0.55f)
                {
                    int id = SpawnCactus(key, wx, gy, wz, rng);
                    (floraIds ??= new List<int>()).Add(id);
                    cactusCount++;
                }
            }
        }

        if (floraIds != null) _floraByChunk[key] = floraIds;
        if (palmNodes != null) _palmsByChunk[key] = palmNodes;
    }

    private int SpawnBerryBush((int cx, int cz) key, float wx, float gy, float wz, Random rng)
    {
        int id = _nextId++;
        var node = new Node3D
        {
            Name = $"FruitBush_{id}",
            Position = new Vector3(wx, gy - 0.06f, wz),
            Rotation = new Vector3(0.0f, (float)rng.NextDouble() * Mathf.Tau, 0.0f)
        };
        float sc = 0.88f + (float)rng.NextDouble() * 0.34f;
        node.Scale = new Vector3(sc, sc, sc);

        node.AddChild(new MeshInstance3D { Name = "ShrubMesh", Mesh = _shrubMesh, MaterialOverride = _shrubMat });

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

        _floraById[id] = new FloraEntry
        {
            Id = id,
            Kind = FloraKind.BerryBush,
            Chunk = key,
            Position = node.Position,
            Node = node,
            FruitMesh = berries,
            HasFruit = true,
            IsRipe = true
        };
        return id;
    }

    private int SpawnCactus((int cx, int cz) key, float wx, float gy, float wz, Random rng)
    {
        int id = _nextId++;
        bool hasFlower = rng.NextDouble() < 0.55;
        bool hasFruit = rng.NextDouble() < 0.35;

        var node = new Node3D
        {
            Name = $"Cactus_{id}",
            Position = new Vector3(wx, gy - 0.08f, wz),
            Rotation = new Vector3(0.0f, (float)rng.NextDouble() * Mathf.Tau, 0.0f)
        };
        float sc = 0.82f + (float)rng.NextDouble() * 0.46f;
        node.Scale = new Vector3(sc, sc, sc);

        node.AddChild(new MeshInstance3D { Name = "CactusMesh", Mesh = _cactusMesh, MaterialOverride = _cactusMat });

        if (hasFlower)
        {
            node.AddChild(new MeshInstance3D
            {
                Name = "CactusFlower",
                Mesh = _cactusFlowerMesh,
                MaterialOverride = _flowerMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        MeshInstance3D? fruitMesh = null;
        if (hasFruit)
        {
            fruitMesh = new MeshInstance3D
            {
                Name = "CactusFruit",
                Mesh = _cactusFruitMesh,
                MaterialOverride = _berryMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            node.AddChild(fruitMesh);
        }

        var body = new StaticBody3D { Name = "CactusCollider", Position = new Vector3(0.0f, 1.25f, 0.0f) };
        body.SetMeta("bush_id", id);
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.42f, Height = 2.5f } });
        node.AddChild(body);
        AddChild(node);

        _floraById[id] = new FloraEntry
        {
            Id = id,
            Kind = FloraKind.Cactus,
            Chunk = key,
            Position = node.Position,
            Node = node,
            FruitMesh = fruitMesh,
            HasFruit = hasFruit,
            IsRipe = hasFruit
        };
        _cactusPositions.Add(node.Position);
        return id;
    }

    private Node3D SpawnPalmTree(float wx, float gy, float wz, Random rng)
    {
        var node = new Node3D
        {
            Name = "OasisPalmTree",
            Position = new Vector3(wx, gy - 0.14f, wz),
            Rotation = new Vector3(0.0f, (float)rng.NextDouble() * Mathf.Tau, 0.0f)
        };
        float sc = 0.85f + (float)rng.NextDouble() * 0.50f;
        node.Scale = new Vector3(sc, sc, sc);

        node.AddChild(new MeshInstance3D { Name = "PalmMesh", Mesh = _palmMesh, MaterialOverride = _shrubMat });

        var body = new StaticBody3D { Name = "PalmCollider", Position = new Vector3(0.0f, 2.2f, 0.0f) };
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.36f, Height = 4.4f } });
        node.AddChild(body);
        AddChild(node);
        return node;
    }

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

    private static ArrayMesh BuildPalmTreeMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color trunkA = new(0.46f, 0.34f, 0.22f);
        Color trunkB = new(0.38f, 0.28f, 0.18f);
        Color frondA = new(0.24f, 0.52f, 0.22f);
        Color frondB = new(0.32f, 0.60f, 0.24f);
        Color coconut = new(0.30f, 0.20f, 0.12f);

        // Curved segmented trunk
        Vector3 cur = Vector3.Zero;
        for (int i = 0; i < 6; i++)
        {
            float r0 = Mathf.Lerp(0.32f, 0.16f, i / 6.0f);
            float r1 = Mathf.Lerp(0.32f, 0.16f, (i + 1) / 6.0f);
            Vector3 next = cur + new Vector3(0.12f + i * 0.04f, 0.92f, 0.04f);
            MeshBuilderUtil.AddFrustumY(st, cur, 0.94f, r0, r1, 6, (i & 1) == 0 ? trunkA : trunkB);
            cur = next;
        }

        // Crown coconuts
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.Tau / 3.0f;
            MeshBuilderUtil.AddFacetedCloud(st, cur + new Vector3(Mathf.Cos(a) * 0.24f, -0.18f, Mathf.Sin(a) * 0.24f), 0.14f, 41 + i * 9, coconut);
        }

        // Radiating drooping palm fronds
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.Tau / 7.0f;
            Vector3 dir = new(Mathf.Cos(a), 0.0f, Mathf.Sin(a));
            Vector3 mid = cur + dir * 1.45f + Vector3.Up * 0.42f;
            Vector3 tip = cur + dir * 2.85f + Vector3.Down * 0.48f;
            Color fc = (i & 1) == 0 ? frondA : frondB;
            MeshBuilderUtil.AddStrut(st, cur, mid, 0.18f, fc);
            MeshBuilderUtil.AddStrut(st, mid, tip, 0.12f, fc * 0.94f);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCactusMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color green = new(0.22f, 0.48f, 0.24f);
        Color dark = new(0.17f, 0.40f, 0.19f);

        // Main saguaro trunk
        MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, 2.55f, 0.28f, 0.24f, 7, green);
        // Left arm
        MeshBuilderUtil.AddStrut(st, new Vector3(-0.20f, 1.15f, 0.0f), new Vector3(-0.74f, 1.25f, 0.0f), 0.22f, dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-0.74f, 1.15f, 0.0f), 0.95f, 0.18f, 0.15f, 6, green);
        // Right arm
        MeshBuilderUtil.AddStrut(st, new Vector3(0.20f, 1.45f, 0.0f), new Vector3(0.70f, 1.55f, 0.0f), 0.20f, dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.70f, 1.45f, 0.0f), 0.72f, 0.16f, 0.14f, 6, green);
        return st.Commit();
    }

    private static ArrayMesh BuildCactusFlowerMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color petal = new(0.96f, 0.78f, 0.24f);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.0f, 2.66f, 0.0f), 0.16f, 211, petal);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(-0.74f, 2.18f, 0.0f), 0.12f, 223, petal);
        return st.Commit();
    }

    private static ArrayMesh BuildCactusFruitMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color fruit = new(0.92f, 0.22f, 0.44f);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.18f, 2.58f, 0.14f), 0.14f, 307, fruit);
        MeshBuilderUtil.AddFacetedCloud(st, new Vector3(0.70f, 2.24f, 0.06f), 0.12f, 313, fruit);
        return st.Commit();
    }
}
