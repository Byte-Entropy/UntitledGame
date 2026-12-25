using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Selects automatic biome-driven weather or forces a specific weather condition.
 */
public enum WeatherMode
{
    Auto = 0,
    Clear = 1,
    Rain = 2,
    Snow = 3,
    Ash = 4,
    Glorp = 5
}

/*
 * Async chunk streaming pipeline for WorldTerrainView.
 * Splits nearby simulation chunks (SimRadiusChunks: colliders, grass, trees, deposits)
 * from distant visual chunks (RenderRadiusChunks: terrain + water only), running generation
 * on background threads and time-slicing main-thread commits within CommitBudgetMs.
 */
public partial class WorldTerrainView
{
    public const float DefaultCommitBudgetMs = 2.5f;
    public const float BurstCommitBudgetMs = 8.0f;
    private const int UnloadMargin = 1;

    private static readonly NodePath TerrainPath = "Terrain";
    private static readonly NodePath ColliderBodyPath = "ColliderBody";
    private static readonly NodePath NaturePropCollidersPath = "NaturePropColliders";
    private static readonly StringName PropXMeta = "prop_x";
    private static readonly StringName PropZMeta = "prop_z";

    /*
     * Active precipitation visual style resolved each frame from WeatherOverride or biome.
     */
    private enum Precip
    {
        None,
        Rain,
        Snow,
        Ash,
        Glorp
    }

    /*
     * Off-thread chunk generation payload queued from worker tasks to the main thread
     * for time-sliced Godot node and mesh creation.
     */
    private sealed class PreparedChunk
    {
        public (int cx, int cz) Key;
        public WorldChunkData Data = null!;
        public bool Near;
        public bool Upgrade;
        public bool Failed;
        public int Generation;
        public int MasksApplied;
        public float[]? GrassBuffer;
        public int GrassCount;
        public TerrainMeshBuilder.ChunkMeshData? TerrainMeshData;
        public List<Transform3D>? Trees;
        public List<Transform3D>? Boulders;
    }

    /*
     * Tracks a newly spawned distant chunk animating upward from -ChunkRiseDepth to Y=0,
     * deferring any near-tier collider/grass upgrade until the rise finishes.
     */
    private sealed class RisingChunk
    {
        public (int cx, int cz) Key;
        public Node3D Node = null!;
        public float T;
        public PreparedChunk? PendingNear;
    }

    private readonly List<PreparedChunk> _readyChunks = new();
    private readonly Queue<Action> _stepQueue = new();
    private readonly Queue<Node> _freeQueue = new();
    private readonly List<RisingChunk> _rising = new();
    private readonly HashSet<(int cx, int cz)> _nearRequested = new();
    private readonly HashSet<(int cx, int cz)> _nearReady = new();
    private readonly Dictionary<(int cx, int cz), float[]> _grassBuffers = new();
    private int _buildGeneration;
    private float _lastAppliedOvercast = -1.0f;
    private float _lastAppliedGlorp = -1.0f;
    private float[] _weatherBuffer = Array.Empty<float>();
    private Precip _lastPrecip = Precip.None;

    /* True while rain particles are active (read by FruitBushManager to regrow fruit after rain ends). */
    public bool IsRaining => _lastPrecip == Precip.Rain;

    /*
     * Increments _buildGeneration (invalidating in-flight worker jobs) and clears all
     * streaming maps, queues, and cached grass buffers.
     */
    private void ResetStreamingState()
    {
        _buildGeneration++;
        _activeChunks.Clear();
        _chunkData.Clear();
        _depositsById.Clear();
        _pendingJobs.Clear();
        _readyChunks.Clear();
        _stepQueue.Clear();
        _freeQueue.Clear();
        _rising.Clear();
        _nearRequested.Clear();
        _nearReady.Clear();
        _grassBuffers.Clear();
        while (_completedChunks.TryDequeue(out _)) { }
    }

    /*
     * Disables chunk rise animation and raises CommitBudgetMs for fast initial/teleport loading.
     */
    public void BeginBurstLoad()
    {
        ChunkRiseEnabled = false;
        CommitBudgetMs = BurstCommitBudgetMs;
    }

    /*
     * Restores normal chunk rise animation and frame commit budget after a burst load.
     */
    public void EndBurstLoad()
    {
        ChunkRiseEnabled = true;
        CommitBudgetMs = DefaultCommitBudgetMs;
    }

    /*
     * Toggles visibility of the StreamedChunks container (e.g., behind loading screens).
     */
    public void SetChunksVisible(bool visible)
    {
        if (_chunksRoot != null && _chunksRoot.Visible != visible) _chunksRoot.Visible = visible;
    }

    /*
     * Formats a one-line diagnostic summary of active/pending/queued streaming counts.
     */
    public string GetStreamingStats() =>
        $"active={_activeChunks.Count} nearReady={_nearReady.Count} jobs={_pendingJobs.Count} ready={_readyChunks.Count} " +
        $"steps={_stepQueue.Count} free={_freeQueue.Count} rising={_rising.Count} sim={SimRadiusChunks} render={RenderRadiusChunks} " +
        $"budget={CommitBudgetMs:F1}ms rise={(ChunkRiseEnabled ? "on" : "off")}";

    /*
     * Updates the distance fog start/end shader parameters on both terrain and grass materials.
     */
    public void SetFogRange(float start, float end)
    {
        _worldMaterial?.SetShaderParameter("fog_start", start);
        _worldMaterial?.SetShaderParameter("fog_end", end);
        _grassMaterial?.SetShaderParameter("fog_start", start);
        _grassMaterial?.SetShaderParameter("fog_end", end);
    }

    /*
     * Returns true once every near-tier chunk within radiusChunks of (wx, wz) has finished
     * committing colliders/props and completed any rise animation.
     */
    public bool AreChunksReadyAround(float wx, float wz, int radiusChunks = 2)
    {
        GetChunkLoadProgressAround(wx, wz, radiusChunks, out int loaded, out int total);
        return total > 0 && loaded >= total;
    }

    /*
     * Counts how many chunks in the square [-radiusChunks..radiusChunks] around (wx, wz)
     * are near-ready and settled, outputting (loaded, total).
     */
    public void GetChunkLoadProgressAround(float wx, float wz, int radiusChunks, out int loaded, out int total)
    {
        loaded = 0;
        total = 0;
        if (Generator == null) return;
        radiusChunks = Math.Min(radiusChunks, SimRadiusChunks);
        float chunkSpan = _chunkSize * _tileSize;
        int pcx = Mathf.FloorToInt(wx / chunkSpan);
        int pcz = Mathf.FloorToInt(wz / chunkSpan);
        for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
        {
            for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
            {
                total++;
                var key = (pcx + dx, pcz + dz);
                if (_nearReady.Contains(key) && !IsRising(key)) loaded++;
            }
        }
    }

    /*
     * Immediately centers chunk streaming around world position (wx, wz) (e.g., on teleport).
     */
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

    /*
     * Returns true if chunk key is currently animating its rise from below terrain.
     */
    private bool IsRising((int cx, int cz) key)
    {
        for (int i = 0; i < _rising.Count; i++)
        {
            if (_rising[i].Key == key) return true;
        }
        return false;
    }

    /*
     * Computes the Chebyshev (L-infinity) chunk distance from the player's last chunk.
     */
    private int ChebFromPlayer((int cx, int cz) key) =>
        (int)Math.Min(int.MaxValue, Math.Max(Math.Abs((long)key.cx - _lastPlayerCx), Math.Abs((long)key.cz - _lastPlayerCz)));

    /*
     * Guards deferred commit steps by verifying node is still the live active chunk for key.
     */
    private bool IsCurrentChunk((int cx, int cz) key, Node3D node) =>
        _activeChunks.TryGetValue(key, out Node3D? n) && ReferenceEquals(n, node) && IsInstanceValid(node);

    /*
     * Main-thread per-frame loop: triggers streaming on chunk crossings, pumps the
     * time-sliced commit pipeline, advances rising chunks, clouds, and weather particles.
     */
    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint() || Generator == null || _chunksRoot == null) return;
        long t0 = FrameProfiler.Begin();
        float dt = (float)delta;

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

        PumpChunkPipeline();
        UpdateRisingChunks(dt);
        UpdateCloudDrift(dt, focusPos);
        UpdateWeatherParticles(dt, focusPos);
        FrameProfiler.EndTerrain(t0);
    }

    /*
     * Reconciles active chunks around (centerCx, centerCz): unloads beyond RenderRadius,
     * downgrades beyond SimRadius, and enqueues missing/upgrade jobs nearest-first.
     */
    private void StreamChunksAround(int centerCx, int centerCz)
    {
        if (Generator == null) return;

        int farR = Math.Max(1, RenderRadiusChunks);
        int nearR = Math.Min(Math.Max(0, SimRadiusChunks), farR);

        List<(int cx, int cz)>? toUnload = null;
        foreach (var key in _activeChunks.Keys)
        {
            int dist = Math.Max(Math.Abs(key.cx - centerCx), Math.Abs(key.cz - centerCz));
            if (dist > farR + UnloadMargin) (toUnload ??= new List<(int, int)>()).Add(key);
        }
        if (toUnload != null)
        {
            for (int i = 0; i < toUnload.Count; i++) UnloadChunk(toUnload[i]);
        }

        List<(int cx, int cz)>? toDowngrade = null;
        foreach (var key in _nearRequested)
        {
            int dist = Math.Max(Math.Abs(key.cx - centerCx), Math.Abs(key.cz - centerCz));
            if (dist > nearR + UnloadMargin && _activeChunks.ContainsKey(key)) (toDowngrade ??= new List<(int, int)>()).Add(key);
        }
        if (toDowngrade != null)
        {
            for (int i = 0; i < toDowngrade.Count; i++) DowngradeChunk(toDowngrade[i]);
        }

        var wanted = new List<(int cx, int cz, int dist, int d2)>((2 * farR + 1) * (2 * farR + 1));
        for (int dz = -farR; dz <= farR; dz++)
        {
            for (int dx = -farR; dx <= farR; dx++)
            {
                wanted.Add((centerCx + dx, centerCz + dz, Math.Max(Math.Abs(dx), Math.Abs(dz)), dx * dx + dz * dz));
            }
        }
        wanted.Sort((a, b) => a.dist != b.dist ? a.dist.CompareTo(b.dist) : a.d2.CompareTo(b.d2));

        for (int i = 0; i < wanted.Count; i++)
        {
            var w = wanted[i];
            var key = (w.cx, w.cz);
            if (_pendingJobs.Contains(key)) continue;

            bool wantNear = w.dist <= nearR;
            if (!_activeChunks.ContainsKey(key))
            {
                StartChunkJob(key, wantNear, null);
            }
            else if (wantNear && !_nearRequested.Contains(key) && _chunkData.TryGetValue(key, out WorldChunkData? existing))
            {
                StartChunkJob(key, true, existing);
            }
        }
    }

    /*
     * Dispatches a background Task to generate chunk data, terrain mesh arrays, and
     * (if near) grass/tree/boulder transforms, enqueuing the result onto _completedChunks.
     */
    private void StartChunkJob((int cx, int cz) key, bool near, WorldChunkData? existing)
    {
        if (Generator == null) return;

        _pendingJobs.Add(key);
        if (near) _nearRequested.Add(key);

        InfiniteWorldGenerator gen = Generator;
        int size = _chunkSize;
        int seed = _seed;
        float tile = _tileSize;
        int generation = _buildGeneration;
        (float x, float z, float half)[] masks = near && _grassMasks.Count > 0
            ? _grassMasks.ToArray()
            : Array.Empty<(float, float, float)>();

        Task.Run(() =>
        {
            var prep = new PreparedChunk
            {
                Key = key,
                Near = near,
                Upgrade = existing != null,
                MasksApplied = masks.Length,
                Generation = generation
            };
            try
            {
                prep.Data = existing ?? gen.GenerateChunk(key.cx, key.cz, size);
                if (existing == null) prep.TerrainMeshData = TerrainMeshBuilder.BuildChunkMeshData(prep.Data);
                if (near) PrepareNearExtras(prep, gen, seed, size, tile, masks);
            }
            catch (Exception ex)
            {
                prep.Failed = true;
                GD.PushError($"Chunk job {key} failed: {ex.Message}");
            }
            _completedChunks.Enqueue(prep);
        });
    }

    /*
     * Worker-thread-safe preparation of near-tier chunk extras: packs the Plains grass
     * MultiMesh buffer and deterministically scatters tree and boulder Transform3Ds.
     */
    private static void PrepareNearExtras(
        PreparedChunk p,
        InfiniteWorldGenerator gen,
        int seed,
        int chunkSize,
        float tileSize,
        (float x, float z, float half)[] masks)
    {
        p.GrassBuffer = PlainsGrassRenderer.PrepareChunkGrassBuffer(p.Data, gen, seed, masks, out int count);
        p.GrassCount = count;

        var trees = new List<Transform3D>();
        var boulders = new List<Transform3D>();
        WorldChunkData data = p.Data;

        int hash = data.ChunkX * 73856093 ^ data.ChunkZ * 19349663 ^ seed;
        var rng = new Random(hash);
        float span = chunkSize * tileSize;
        float baseX = data.ChunkX * span;
        float baseZ = data.ChunkZ * span;

        for (int i = 0; i < 22; i++)
        {
            float wx = baseX + (float)rng.NextDouble() * span;
            float wz = baseZ + (float)rng.NextDouble() * span;
            if (wx * wx + wz * wz < 22.0f * 22.0f) continue;

            float h = gen.SampleHeight(wx, wz);
            if (h < gen.WaterLevel + 0.65f) continue;

            bool nearDeposit = false;
            foreach (MineralDeposit d in data.Deposits)
            {
                float dx = d.WorldX - wx;
                float dz = d.WorldZ - wz;
                if (dx * dx + dz * dz < 11.0f * 11.0f) { nearDeposit = true; break; }
            }
            if (nearDeposit) continue;

            bool masked = false;
            for (int m = 0; m < masks.Length; m++)
            {
                float mh = masks[m].half + 2.2f;
                if (Mathf.Abs(wx - masks[m].x) <= mh && Mathf.Abs(wz - masks[m].z) <= mh)
                {
                    masked = true;
                    break;
                }
            }
            if (masked) continue;

            TerrainBiome biome = gen.SampleBiome(wx, wz).Biome;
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

        p.Trees = trees;
        p.Boulders = boulders;
    }

    /*
     * Detaches a chunk outside RenderRadius from all tracking maps and queues its node
     * for throttled disposal on _freeQueue.
     */
    private void UnloadChunk((int cx, int cz) key)
    {
        if (_activeChunks.Remove(key, out Node3D? node)) _freeQueue.Enqueue(node);
        for (int i = _rising.Count - 1; i >= 0; i--)
        {
            if (_rising[i].Key == key) _rising.RemoveAt(i);
        }
        if (_chunkData.Remove(key, out WorldChunkData? old))
        {
            foreach (MineralDeposit d in old.Deposits) _depositsById.Remove(d.Id);
        }
        _nearRequested.Remove(key);
        _nearReady.Remove(key);
        _grassBuffers.Remove(key);
    }

    /*
     * Strips near-tier children (terrain collider, grass, deposits, trees, boulders) from
     * a chunk leaving SimRadius while keeping its visual Terrain and Water meshes intact.
     */
    private void DowngradeChunk((int cx, int cz) key)
    {
        _nearRequested.Remove(key);
        _nearReady.Remove(key);
        _grassBuffers.Remove(key);
        if (!_activeChunks.TryGetValue(key, out Node3D? node)) return;

        foreach (Node child in node.GetChildren())
        {
            if (child.Name == "Terrain")
            {
                if (child.GetNodeOrNull(ColliderBodyPath) is Node body)
                {
                    child.RemoveChild(body);
                    _freeQueue.Enqueue(body);
                }
                continue;
            }
            if (child.Name == "Water") continue;
            node.RemoveChild(child);
            _freeQueue.Enqueue(child);
        }
    }

    /*
     * Drains completed worker payloads, throttles queued node frees, and executes
     * main-thread chunk commit steps until CommitBudgetMs is exhausted (always >= 1 step).
     */
    private void PumpChunkPipeline()
    {
        while (_completedChunks.TryDequeue(out PreparedChunk? done)) _readyChunks.Add(done);

        int freeBudget = Math.Max(2, _freeQueue.Count / 8);
        while (freeBudget-- > 0 && _freeQueue.Count > 0)
        {
            Node n = _freeQueue.Dequeue();
            if (IsInstanceValid(n)) n.QueueFree();
        }

        long start = Stopwatch.GetTimestamp();
        long budgetTicks = (long)(Math.Max(0.5f, CommitBudgetMs) * 0.001 * Stopwatch.Frequency);
        bool ranOne = false;

        for (;;)
        {
            if (_stepQueue.Count == 0)
            {
                if (!BeginNextPrepared()) break;
                continue;
            }
            if (ranOne && Stopwatch.GetTimestamp() - start > budgetTicks) break;
            _stepQueue.Dequeue()();
            ranOne = true;
        }
    }

    /*
     * Pops the highest-priority ready chunk (near-tier first, then closest squared distance),
     * drops stale/out-of-range payloads, and enqueues its commit steps.
     */
    private bool BeginNextPrepared()
    {
        if (_readyChunks.Count == 0) return false;

        int best = 0;
        long bestScore = long.MaxValue;
        for (int i = 0; i < _readyChunks.Count; i++)
        {
            PreparedChunk c = _readyChunks[i];
            long dx = c.Key.cx - _lastPlayerCx;
            long dz = c.Key.cz - _lastPlayerCz;
            long score = (c.Near ? 0L : 1_000_000L) + dx * dx + dz * dz;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        PreparedChunk p = _readyChunks[best];
        _readyChunks.RemoveAt(best);

        if (p.Generation != _buildGeneration) return true;

        _pendingJobs.Remove(p.Key);
        if (p.Failed)
        {
            _nearRequested.Remove(p.Key);
            return true;
        }

        int cheb = ChebFromPlayer(p.Key);
        if (cheb > RenderRadiusChunks + UnloadMargin)
        {
            _nearRequested.Remove(p.Key);
            return true;
        }

        if (p.Near && cheb > Math.Min(SimRadiusChunks, RenderRadiusChunks) + UnloadMargin)
        {
            _nearRequested.Remove(p.Key);
            if (p.Upgrade) return true;
            p.Near = false;
        }

        bool animate = ChunkRiseEnabled && !p.Upgrade && cheb >= 2;
        BuildChunkSteps(p, animate, _stepQueue);
        return true;
    }

    /*
     * Synchronously builds and commits a chunk on the main thread (used for editor previews
     * and the initial 3x3 spawn ring before async streaming starts).
     */
    private void CommitChunkImmediate(WorldChunkData data, bool near)
    {
        if (Generator == null) return;

        var key = (data.ChunkX, data.ChunkZ);
        var p = new PreparedChunk
        {
            Key = key,
            Data = data,
            Near = near,
            MasksApplied = _grassMasks.Count,
            Generation = _buildGeneration
        };
        if (near)
        {
            _nearRequested.Add(key);
            PrepareNearExtras(p, Generator, _seed, _chunkSize, _tileSize, _grassMasks.ToArray());
        }

        var steps = new Queue<Action>();
        BuildChunkSteps(p, false, steps);
        while (steps.Count > 0) steps.Dequeue()();
    }

    /*
     * Breaks a PreparedChunk commit into small main-thread Actions (terrain mesh, water mesh,
     * and optional near-tier upgrade) so PumpChunkPipeline can time-slice across frames.
     */
    private void BuildChunkSteps(PreparedChunk p, bool animate, Queue<Action> steps)
    {
        var key = p.Key;
        WorldChunkData data = p.Data;

        if (p.Upgrade)
        {
            steps.Enqueue(() =>
            {
                if (!_activeChunks.TryGetValue(key, out Node3D? existing) || !IsInstanceValid(existing))
                {
                    _nearRequested.Remove(key);
                    return;
                }
                RisingChunk? r = _rising.Find(x => x.Key == key);
                if (r != null) r.PendingNear = p;
                else EnqueueNearStepsNow(p, existing);
            });
            return;
        }

        var node = new Node3D { Name = $"Chunk_{key.cx}_{key.cz}" };

        steps.Enqueue(() =>
        {
            if (_activeChunks.ContainsKey(key) || _chunksRoot == null)
            {
                node.QueueFree();
                return;
            }

            _chunkData[key] = data;
            foreach (MineralDeposit d in data.Deposits) _depositsById[d.Id] = d;

            ArrayMesh terrainMesh = p.TerrainMeshData.HasValue
                ? TerrainMeshBuilder.CreateArrayMesh(p.TerrainMeshData.Value)
                : TerrainMeshBuilder.BuildChunkMesh(data);
            node.AddChild(new MeshInstance3D
            {
                Name = "Terrain",
                Mesh = terrainMesh,
                MaterialOverride = _worldMaterial
            });

            if (animate) node.Position = new Vector3(0.0f, -ChunkRiseDepth, 0.0f);
            _chunksRoot.AddChild(node);
            _activeChunks[key] = node;
            if (animate) _rising.Add(new RisingChunk { Key = key, Node = node });
        });

        steps.Enqueue(() =>
        {
            if (!IsCurrentChunk(key, node)) return;
            ArrayMesh? waterMesh = WaterMeshBuilder.BuildChunkWaterMesh(data);
            if (waterMesh == null) return;
            node.AddChild(new MeshInstance3D
            {
                Name = "Water",
                Mesh = waterMesh,
                MaterialOverride = _waterMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        });

        if (!p.Near)
        {
            steps.Enqueue(() => TryUpgradeIfNearNow(key));
            return;
        }

        if (animate)
        {
            steps.Enqueue(() =>
            {
                if (!IsCurrentChunk(key, node)) return;
                RisingChunk? r = _rising.Find(x => x.Key == key && ReferenceEquals(x.Node, node));
                if (r != null) r.PendingNear = p;
                else EnqueueNearStepsNow(p, node);
            });
        }
        else
        {
            BuildNearSteps(p, node, steps);
        }
    }

    /*
     * Immediately requests a near-tier upgrade if a visual-only chunk finished committing
     * while the player moved within SimRadiusChunks of it.
     */
    private void TryUpgradeIfNearNow((int cx, int cz) key)
    {
        if (!_activeChunks.ContainsKey(key)) return;
        if (ChebFromPlayer(key) > Math.Min(SimRadiusChunks, RenderRadiusChunks)) return;
        if (_nearRequested.Contains(key) || _pendingJobs.Contains(key)) return;
        if (_chunkData.TryGetValue(key, out WorldChunkData? d)) StartChunkJob(key, true, d);
    }

    /*
     * Appends all near-tier commit steps for p onto the live _stepQueue.
     */
    private void EnqueueNearStepsNow(PreparedChunk p, Node3D node)
    {
        var tmp = new Queue<Action>();
        BuildNearSteps(p, node, tmp);
        while (tmp.Count > 0) _stepQueue.Enqueue(tmp.Dequeue());
    }

    /*
     * Enqueues granular main-thread steps for near-tier chunk features: trimesh collider,
     * grass MultiMesh (re-applying any late masks), mineral deposits, trees, and boulders.
     */
    private void BuildNearSteps(PreparedChunk p, Node3D node, Queue<Action> steps)
    {
        var key = p.Key;
        WorldChunkData data = p.Data;

        steps.Enqueue(() =>
        {
            if (!IsCurrentChunk(key, node)) return;
            AddTerrainCollider(node);
        });

        if (p.GrassBuffer != null)
        {
            steps.Enqueue(() =>
            {
                if (!IsCurrentChunk(key, node)) return;
                float[] buf = p.GrassBuffer!;
                for (int i = p.MasksApplied; i < _grassMasks.Count; i++)
                {
                    PlainsGrassRenderer.MaskGrassBuffer(buf, _grassMasks[i].x, _grassMasks[i].z, _grassMasks[i].half);
                }

                var mm = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = true,
                    Mesh = _sharedGrassTuft,
                    InstanceCount = p.GrassCount
                };
                mm.Buffer = buf;
                mm.CustomAabb = ChunkAabb(data);

                node.AddChild(new MultiMeshInstance3D
                {
                    Name = "Grass",
                    Multimesh = mm,
                    MaterialOverride = _grassMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    VisibilityRangeEnd = 100.0f,
                    VisibilityRangeEndMargin = 8.0f,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self
                });
                _grassBuffers[key] = buf;
            });
        }

        foreach (MineralDeposit d in data.Deposits)
        {
            MineralDeposit dep = d;
            steps.Enqueue(() =>
            {
                if (!IsCurrentChunk(key, node) || Generator == null) return;
                Material depMat = Craftory.Rendering.Structures.OutlineUtil.WithOutline(_worldMaterial!, 0.028f, 75.0f);
                node.AddChild(MineralDepositView.CreateDepositNode(dep, Generator, depMat, true));
            });
        }

        steps.Enqueue(() =>
        {
            if (!IsCurrentChunk(key, node) || p.Trees == null) return;
            AddPropInstances(node, data, p.Trees, p.MasksApplied, _sharedTreeMesh, "PlainsTrees", 145.0f, 0.42f, 3.2f, 1.6f, true);
        });

        steps.Enqueue(() =>
        {
            if (!IsCurrentChunk(key, node) || p.Boulders == null) return;
            AddPropInstances(node, data, p.Boulders, p.MasksApplied, _sharedBoulderMesh, "Boulders", 135.0f, 0.85f, 0.0f, 0.45f, false);
        });

        steps.Enqueue(() =>
        {
            if (IsCurrentChunk(key, node)) _nearReady.Add(key);
        });
    }

    /*
     * Generates and attaches a trimesh StaticBody3D ("ColliderBody") under the chunk's Terrain mesh.
     */
    private void AddTerrainCollider(Node3D node)
    {
        if (node.GetNodeOrNull<MeshInstance3D>(TerrainPath) is not MeshInstance3D terrainInst) return;
        if (terrainInst.Mesh is not ArrayMesh mesh) return;
        if (terrainInst.GetNodeOrNull(ColliderBodyPath) != null) return;

        var body = new StaticBody3D { Name = "ColliderBody" };
        body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
        terrainInst.AddChild(body);
    }

    /*
     * Returns a generous world-space Aabb covering the chunk footprint for MultiMesh culling.
     */
    private Aabb ChunkAabb(WorldChunkData data)
    {
        float span = _chunkSize * _tileSize;
        return new Aabb(new Vector3(data.ChunkX * span, -12.0f, data.ChunkZ * span), new Vector3(span, 140.0f, span));
    }

    /*
     * Packs prop transforms into a 12-float/instance MultiMesh buffer (filtering out any
     * masks added since worker prep) and attaches per-prop StaticBody3D colliders.
     */
    private void AddPropInstances(
        Node3D node,
        WorldChunkData data,
        List<Transform3D> source,
        int masksApplied,
        ArrayMesh mesh,
        string name,
        float visibilityEnd,
        float colliderRadius,
        float colliderHeight,
        float colliderLift,
        bool cylinder)
    {
        List<Transform3D> list = source;
        if (masksApplied < _grassMasks.Count)
        {
            list = new List<Transform3D>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                Vector3 o = source[i].Origin;
                bool masked = false;
                for (int m = masksApplied; m < _grassMasks.Count; m++)
                {
                    float mh = _grassMasks[m].half + 2.2f;
                    if (Mathf.Abs(o.X - _grassMasks[m].x) <= mh && Mathf.Abs(o.Z - _grassMasks[m].z) <= mh)
                    {
                        masked = true;
                        break;
                    }
                }
                if (!masked) list.Add(source[i]);
            }
        }
        if (list.Count == 0) return;

        var buf = new float[list.Count * 12];
        for (int i = 0; i < list.Count; i++)
        {
            Transform3D t = list[i];
            int o = i * 12;
            buf[o + 0] = t.Basis.Row0.X;
            buf[o + 1] = t.Basis.Row0.Y;
            buf[o + 2] = t.Basis.Row0.Z;
            buf[o + 3] = t.Origin.X;
            buf[o + 4] = t.Basis.Row1.X;
            buf[o + 5] = t.Basis.Row1.Y;
            buf[o + 6] = t.Basis.Row1.Z;
            buf[o + 7] = t.Origin.Y;
            buf[o + 8] = t.Basis.Row2.X;
            buf[o + 9] = t.Basis.Row2.Y;
            buf[o + 10] = t.Basis.Row2.Z;
            buf[o + 11] = t.Origin.Z;
        }

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = list.Count
        };
        mm.Buffer = buf;
        mm.CustomAabb = ChunkAabb(data);

        Node3D propCols = node.GetNodeOrNull<Node3D>(NaturePropCollidersPath) ?? new Node3D { Name = "NaturePropColliders" };
        if (propCols.GetParent() == null) node.AddChild(propCols);

        for (int i = 0; i < list.Count; i++)
        {
            var body = new StaticBody3D { Position = list[i].Origin + Vector3.Up * colliderLift };
            body.SetMeta(PropXMeta, list[i].Origin.X);
            body.SetMeta(PropZMeta, list[i].Origin.Z);
            Shape3D shape = cylinder
                ? new CylinderShape3D { Radius = colliderRadius, Height = colliderHeight }
                : new SphereShape3D { Radius = colliderRadius };
            body.AddChild(new CollisionShape3D { Shape = shape });
            propCols.AddChild(body);
        }

        node.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = Craftory.Rendering.Structures.OutlineUtil.WithOutline(_worldMaterial!, 0.032f, 80.0f),
            VisibilityRangeEnd = visibilityEnd
        });
    }

    /*
     * Eases rising chunks from -ChunkRiseDepth to Y=0 with cubic ease-out, then triggers
     * any deferred PendingNear upgrade once the chunk settles.
     */
    private void UpdateRisingChunks(float dt)
    {
        if (_rising.Count == 0) return;
        float dur = Math.Max(0.1f, ChunkRiseSeconds);

        for (int i = _rising.Count - 1; i >= 0; i--)
        {
            RisingChunk r = _rising[i];
            if (!IsInstanceValid(r.Node))
            {
                _rising.RemoveAt(i);
                continue;
            }

            r.T += dt / dur;
            float t = Math.Min(1.0f, r.T);
            float inv = 1.0f - t;
            r.Node.Position = new Vector3(0.0f, -ChunkRiseDepth * inv * inv * inv, 0.0f);

            if (t >= 1.0f)
            {
                r.Node.Position = Vector3.Zero;
                _rising.RemoveAt(i);
                if (r.PendingNear != null && IsCurrentChunk(r.Key, r.Node))
                {
                    EnqueueNearStepsNow(r.PendingNear, r.Node);
                }
            }
        }
    }

    /*
     * Records a structure footprint exclusion box and immediately hides overlapping grass,
     * trees, boulders, and prop colliders across all affected active chunks.
     */
    public void CullGrassUnderBox(Vector3 worldCenter, float halfExtent)
    {
        _grassMasks.Add((worldCenter.X, worldCenter.Z, halfExtent));
        FootprintMasked?.Invoke(worldCenter, halfExtent);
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
                var key = (cx, cz);
                if (!_activeChunks.TryGetValue(key, out Node3D? chunkNode)) continue;

                if (_grassBuffers.TryGetValue(key, out float[]? buf) &&
                    PlainsGrassRenderer.MaskGrassBuffer(buf, worldCenter.X, worldCenter.Z, halfExtent) &&
                    chunkNode.GetNodeOrNull<MultiMeshInstance3D>("Grass") is MultiMeshInstance3D grassInst &&
                    grassInst.Multimesh != null)
                {
                    grassInst.Multimesh.Buffer = buf;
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
                if (chunkNode.GetNodeOrNull<Node3D>(NaturePropCollidersPath) is Node3D propCols)
                {
                    foreach (Node c in propCols.GetChildren())
                    {
                        if (c is Node3D n && n.HasMeta(PropXMeta) && n.HasMeta(PropZMeta))
                        {
                            float px = n.GetMeta(PropXMeta).AsSingle();
                            float pz = n.GetMeta(PropZMeta).AsSingle();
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

    /*
     * Builds the hidden OvercastCloudCanopy dome under _cloudsRoot and caches environment/sun refs.
     */
    private void BuildOvercastCanopy()
    {
        if (_cloudsRoot == null) return;

        _overcastCanopyMat = CloudLayerFactory.CreateMaterial(
            new Color(0.60f, 0.64f, 0.68f),
            new Color(0.36f, 0.40f, 0.46f),
            0.62f,
            160.0f,
            310.0f,
            0.0085f);

        _overcastCanopy = new MeshInstance3D
        {
            Name = "OvercastCloudCanopy",
            Mesh = CloudLayerFactory.BuildDomeMesh(320.0f, 96.0f, 18.0f, 10, 28, _seed ^ 0x9C11, 0.0f),
            MaterialOverride = _overcastCanopyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _cloudsRoot.AddChild(_overcastCanopy);

        _worldEnv ??= GetNodeOrNull<WorldEnvironment>("../WorldEnvironment");
        _sunLight ??= GetNodeOrNull<DirectionalLight3D>("../Sun");
    }

    /*
     * Smoothly blends overcast cloud coverage, procedural sky colors, and sun energy
     * toward overcastActive without redundant shader/sky updates when settled.
     */
    private void UpdateOvercastSky(float dt, bool overcastActive)
    {
        float target = overcastActive ? 1.0f : 0.0f;
        _overcastFactor = Mathf.Lerp(_overcastFactor, target, Mathf.Clamp(dt * 0.65f, 0.0f, 1.0f));
        if (Mathf.Abs(_overcastFactor - target) < 0.003f) _overcastFactor = target;

        if (_overcastCanopy != null && _overcastCanopyMat != null)
        {
            bool vis = _overcastFactor > 0.02f;
            if (_overcastCanopy.Visible != vis) _overcastCanopy.Visible = vis;
            if (vis) _overcastCanopyMat.SetShaderParameter("coverage", _overcastFactor);
        }

        if (Mathf.Abs(_overcastFactor - _lastAppliedOvercast) < 0.002f &&
            Mathf.Abs(_glorpFactor - _lastAppliedGlorp) < 0.002f) return;
        _lastAppliedOvercast = _overcastFactor;
        _lastAppliedGlorp = _glorpFactor;

        if (_worldEnv?.Environment?.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
        {
            Color top = new Color(0.30f, 0.44f, 0.56f).Lerp(new Color(0.32f, 0.36f, 0.40f), _overcastFactor);
            Color hor = new Color(0.56f, 0.62f, 0.58f).Lerp(new Color(0.45f, 0.48f, 0.50f), _overcastFactor);
            Color gnd = new Color(0.50f, 0.55f, 0.51f).Lerp(new Color(0.38f, 0.41f, 0.43f), _overcastFactor);
            if (_glorpFactor > 0.01f)
            {
                top = top.Lerp(new Color(0.10f, 0.42f, 0.14f), _glorpFactor);
                hor = hor.Lerp(new Color(0.24f, 0.68f, 0.28f), _glorpFactor);
                gnd = gnd.Lerp(new Color(0.14f, 0.38f, 0.16f), _glorpFactor);
            }
            sky.SkyTopColor = top;
            sky.SkyHorizonColor = hor;
            sky.GroundHorizonColor = gnd;
        }

        if (_sunLight != null)
        {
            _sunLight.LightEnergy = Mathf.Lerp(1.45f, 0.88f, _overcastFactor);
            _sunLight.LightColor = new Color(1.0f, 0.94f, 0.82f).Lerp(new Color(0.48f, 1.0f, 0.52f), _glorpFactor);
        }
    }

    private void EnsureGlorpOverlay()
    {
        if (_glorpOverlayLayer != null && IsInstanceValid(_glorpOverlayLayer)) return;
        const string shaderPath = "res://shaders/glorp_overlay.gdshader";
        if (!ResourceLoader.Exists(shaderPath)) return;

        _glorpOverlayLayer = new CanvasLayer { Name = "GlorpOverlayLayer", Layer = 2 };
        _glorpOverlayMat = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath) };
        _glorpOverlayMat.SetShaderParameter("intensity", 0.0f);
        var rect = new ColorRect
        {
            Name = "GlorpScreenTint",
            Material = _glorpOverlayMat,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _glorpOverlayLayer.AddChild(rect);
        AddChild(_glorpOverlayLayer);

        _glorpRainMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.32f, 1.0f, 0.36f, 0.82f),
            EmissionEnabled = true,
            Emission = new Color(0.28f, 1.0f, 0.34f),
            EmissionEnergyMultiplier = 1.6f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
    }

    /*
     * Selects active precipitation from WeatherOverride or current biome, drives overcast sky,
     * and packs 220 falling/rising particle transforms into _weatherMm.Buffer each frame.
     */
    private void UpdateWeatherParticles(float dt, Vector3 focusPos)
    {
        if (_weatherInst == null || _weatherMm == null || Generator == null) return;

        if (_glorpTimer > 0.0f)
        {
            _glorpTimer = Math.Max(0.0f, _glorpTimer - dt);
            if (_glorpTimer <= 0.0f && WeatherOverride == WeatherMode.Auto)
            {
                WeatherToast?.Invoke("GLORP STORM CLEARED");
            }
        }

        _weatherCycleTimer += dt;
        if (_weatherCycleTimer >= 75.0f)
        {
            _weatherCycleTimer = 0.0f;
            _plainsRaining = !_plainsRaining;
            // 1-in-50 chance when rain rolls in to trigger a 2-minute Glorp storm.
            if (WeatherOverride == WeatherMode.Auto && _plainsRaining && _glorpTimer <= 0.0f && Random.Shared.Next(50) == 0)
            {
                _glorpTimer = 120.0f;
                WeatherToast?.Invoke("GLORP STORM DETECTED (2:00)");
            }
        }

        Precip precip;
        if (WeatherOverride != WeatherMode.Auto)
        {
            precip = WeatherOverride switch
            {
                WeatherMode.Rain => Precip.Rain,
                WeatherMode.Snow => Precip.Snow,
                WeatherMode.Ash => Precip.Ash,
                WeatherMode.Glorp => Precip.Glorp,
                _ => Precip.None
            };
        }
        else if (_glorpTimer > 0.0f)
        {
            precip = Precip.Glorp;
        }
        else
        {
            TerrainBiome b = Generator.SampleBiome(focusPos.X, focusPos.Z).Biome;
            precip = b == TerrainBiome.Mountains ? Precip.Snow
                : b == TerrainBiome.Volcanic ? Precip.Ash
                : (b == TerrainBiome.Plains && _plainsRaining) ? Precip.Rain
                : Precip.None;
        }

        float glorpTarget = precip == Precip.Glorp ? 1.0f : 0.0f;
        _glorpFactor = Mathf.Lerp(_glorpFactor, glorpTarget, Mathf.Clamp(dt * 0.9f, 0.0f, 1.0f));
        if (Mathf.Abs(_glorpFactor - glorpTarget) < 0.004f) _glorpFactor = glorpTarget;
        if (_glorpFactor > 0.005f || _glorpOverlayMat != null)
        {
            EnsureGlorpOverlay();
            _glorpOverlayMat?.SetShaderParameter("intensity", _glorpFactor);
            if (_glorpOverlayLayer != null) _glorpOverlayLayer.Visible = _glorpFactor > 0.005f;
        }

        UpdateOvercastSky(dt, precip is Precip.Rain or Precip.Snow or Precip.Glorp);

        bool active = precip != Precip.None;
        if (_weatherInst.Visible != active) _weatherInst.Visible = active;
        if (!active)
        {
            _lastPrecip = Precip.None;
            return;
        }

        float fallSpeed;
        Vector3 scale;
        float sway;
        if (precip != _lastPrecip)
        {
            _lastPrecip = precip;
            if (precip == Precip.Glorp) EnsureGlorpOverlay();
            _weatherInst.MaterialOverride = precip == Precip.Snow ? _snowMat
                : precip == Precip.Ash ? _ashMat
                : precip == Precip.Glorp ? _glorpRainMat
                : _rainMat;
        }

        if (precip == Precip.Snow)
        {
            fallSpeed = 2.6f;
            scale = new Vector3(1.8f, 0.42f, 1.8f);
            sway = 1.1f;
        }
        else if (precip == Precip.Ash)
        {
            fallSpeed = -1.4f;
            scale = new Vector3(1.5f, 0.38f, 1.5f);
            sway = 0.9f;
        }
        else
        {
            fallSpeed = 16.5f;
            scale = new Vector3(0.55f, 1.45f, 0.55f);
            sway = 0.15f;
        }

        int n = _weatherOffsets.Length;
        if (_weatherBuffer.Length != n * 12) _weatherBuffer = new float[n * 12];

        for (int i = 0; i < n; i++)
        {
            Vector3 o = _weatherOffsets[i];
            o.Y -= fallSpeed * dt;
            o.X += Mathf.Sin(_cloudDriftTime * 1.6f + i) * sway * dt;
            if (o.Y < -1.0f) o.Y += 18.0f;
            else if (o.Y > 17.5f) o.Y -= 18.0f;
            _weatherOffsets[i] = o;

            int w = i * 12;
            _weatherBuffer[w + 0] = scale.X;
            _weatherBuffer[w + 1] = 0.0f;
            _weatherBuffer[w + 2] = 0.0f;
            _weatherBuffer[w + 3] = focusPos.X + o.X;
            _weatherBuffer[w + 4] = 0.0f;
            _weatherBuffer[w + 5] = scale.Y;
            _weatherBuffer[w + 6] = 0.0f;
            _weatherBuffer[w + 7] = focusPos.Y + o.Y;
            _weatherBuffer[w + 8] = 0.0f;
            _weatherBuffer[w + 9] = 0.0f;
            _weatherBuffer[w + 10] = scale.Z;
            _weatherBuffer[w + 11] = focusPos.Z + o.Z;
        }
        _weatherMm.Buffer = _weatherBuffer;
    }
}
