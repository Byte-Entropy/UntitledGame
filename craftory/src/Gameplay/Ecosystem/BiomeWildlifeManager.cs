using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Spawns and steers biome wildlife (Plains deer/fox/stag, hostile wolves in harsher biomes).
 * Passive animals gravitate toward ripe berry bushes from FruitBushManager;
 * killed animals spawn a physics ragdoll and award ItemId.RawMeat to the player.
 */
public partial class BiomeWildlifeManager : Node3D
{
    /*
     * Runtime state for a single spawned wildlife entity, tracking AI timers,
     * steering bias, health, and references to its scene root and animation player.
     */
    private sealed class WildlifeAgent
    {
        public int Id;
        public Node3D Node = null!;
        public AnimationPlayer? Anim;
        public TerrainBiome HomeBiome;
        public bool Hostile;
        public float Health;
        public Vector3 HomePos;
        public Vector3 WanderDir;
        public float WanderTimer;
        public float AttackCooldown;
        public float FleeTimer;
        public float CurrentSpeed;
        public int TurnBias = 1;
    }

    private const int MaxWildlife = 12;

    public event Action<string>? WildlifeToast;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private CompanionDog? _dog;
    private FruitBushManager? _bushes;
    private readonly List<WildlifeAgent> _agents = new();
    private readonly List<(RigidBody3D Body, float Life)> _ragdolls = new();
    private PhysicsRayQueryParameters3D? _steerQuery;
    private static readonly StringName KeyCollider = "collider";
    private static readonly StringName MetaStructureId = "structure_id";
    private int _nextId = 1;
    private float _spawnTimer = 2.0f;

    /*
     * Binds runtime references to the player, terrain, companion dog, and optional
     * berry bush manager used for passive wildlife grazing.
     */
    public void Initialize(PlayerController? player, WorldTerrainView? terrain, CompanionDog? dog, FruitBushManager? bushes = null)
    {
        _player = player;
        _terrain = terrain;
        _dog = dog;
        _bushes = bushes;
    }

    /*
     * Applies damage to the wildlife agent matching id, triggering flee behavior or
     * spawning a ragdoll and awarding raw meat on death. Returns true if the id matched.
     */
    public bool HitWildlife(int id, float dmg = 25.0f)
    {
        for (int i = _agents.Count - 1; i >= 0; i--)
        {
            WildlifeAgent a = _agents[i];
            if (a.Id != id) continue;
            a.Health -= dmg;
            a.FleeTimer = 3.5f;
            if (a.Health <= 0.0f)
            {
                int meatCount = a.Hostile ? 2 : 1;
                if (_player != null)
                {
                    _player.AddItem(ItemId.RawMeat, meatCount);
                    WildlifeToast?.Invoke($"+{meatCount} RAW MEAT (+35 HP EACH)");
                }
                if (IsInstanceValid(a.Node))
                {
                    SpawnAnimalRagdoll(a);
                }
                _agents.RemoveAt(i);
                return true;
            }
            return true;
        }
        return false;
    }

    /*
     * Converts a killed wildlife node into a temporary RigidBody3D ragdoll that
     * tumbles away from the player and despawns after 10 seconds.
     */
    private void SpawnAnimalRagdoll(WildlifeAgent a)
    {
        a.Anim?.Stop();
        Vector3 worldPos = a.Node.GlobalPosition;
        Basis worldBasis = a.Node.GlobalBasis;

        // Strip static hit colliders so they do not conflict with the dynamic ragdoll body.
        foreach (Node child in a.Node.GetChildren())
        {
            if (child is StaticBody3D sb) sb.QueueFree();
        }

        var rb = new RigidBody3D
        {
            Name = $"WildlifeRagdoll_{a.Id}",
            Mass = 18.0f,
            LinearDamp = 0.25f,
            AngularDamp = 0.55f,
            CollisionLayer = 0,
            CollisionMask = 1
        };

        rb.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.36f, Height = 1.05f },
            Rotation = new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f)
        });

        // AddChild must precede GlobalPosition/GlobalBasis and Reparent so the body is in-tree.
        AddChild(rb);
        rb.GlobalPosition = worldPos + Vector3.Up * 0.55f;
        rb.GlobalBasis = worldBasis;
        a.Node.Reparent(rb, keepGlobalTransform: false);
        a.Node.Position = new Vector3(0.0f, -0.35f, 0.0f);
        a.Node.Rotation = Vector3.Zero;

        Vector3 pushDir = _player != null
            ? (worldPos - _player.GlobalPosition).Normalized()
            : Vector3.Forward;
        pushDir.Y = 0.0f;
        if (pushDir.LengthSquared() < 0.01f) pushDir = Vector3.Forward;
        pushDir = pushDir.Normalized();

        rb.LinearVelocity = pushDir * 4.8f + Vector3.Up * 3.4f;
        rb.AngularVelocity = new Vector3(
            ((float)Random.Shared.NextDouble() - 0.5f) * 10.0f,
            ((float)Random.Shared.NextDouble() - 0.5f) * 7.0f,
            ((float)Random.Shared.NextDouble() < 0.5f ? -1.0f : 1.0f) * 6.5f);

        _ragdolls.Add((rb, 10.0f));
    }

    /*
     * Main-thread per-frame update: ages ragdolls, maintains population cap,
     * despawns distant wildlife, and drives chase/flee/graze/wander AI and animations.
     */
    public override void _Process(double delta)
    {
        if (_player == null || _terrain?.Generator == null) return;
        long t0 = FrameProfiler.Begin();
        float dt = (float)delta;

        for (int i = _ragdolls.Count - 1; i >= 0; i--)
        {
            var (body, life) = _ragdolls[i];
            life -= dt;
            if (life <= 0.0f || !IsInstanceValid(body))
            {
                if (IsInstanceValid(body)) body.QueueFree();
                _ragdolls.RemoveAt(i);
            }
            else
            {
                _ragdolls[i] = (body, life);
            }
        }

        _spawnTimer -= dt;
        if (_spawnTimer <= 0.0f)
        {
            _spawnTimer = 4.0f;
            MaintainWildlifePopulation();
        }

        Vector3 playerPos = _player.GlobalPosition;
        for (int i = _agents.Count - 1; i >= 0; i--)
        {
            WildlifeAgent a = _agents[i];
            if (!IsInstanceValid(a.Node))
            {
                _agents.RemoveAt(i);
                continue;
            }

            Vector3 pos = a.Node.GlobalPosition;
            float distSq = pos.DistanceSquaredTo(playerPos);
            if (distSq > 95.0f * 95.0f)
            {
                a.Node.QueueFree();
                _agents.RemoveAt(i);
                continue;
            }

            if (a.AttackCooldown > 0.0f) a.AttackCooldown -= dt;
            if (a.FleeTimer > 0.0f) a.FleeTimer -= dt;

            Vector3 moveDir = Vector3.Zero;
            float targetSpeed = 2.4f;

            if (a.Hostile && distSq <= 20.0f * 20.0f)
            {
                Vector3 toP = playerPos - pos;
                toP.Y = 0.0f;
                float d = toP.Length();
                if (d > 1.85f)
                {
                    moveDir = toP / d;
                    targetSpeed = a.HomeBiome == TerrainBiome.Volcanic ? 6.6f : 5.6f;
                }
                else if (a.AttackCooldown <= 0.0f)
                {
                    a.AttackCooldown = 1.6f;
                    targetSpeed = 0.0f;
                    _player.TakeDamage(a.HomeBiome == TerrainBiome.Volcanic ? 15.0f : 11.0f);
                    if (_dog != null && _dog.GlobalPosition.DistanceSquaredTo(pos) < 4.5f * 4.5f)
                    {
                        _dog.TakeDamage(10.0f);
                    }
                }
            }
            else if (!a.Hostile && (distSq <= 11.5f * 11.5f || a.FleeTimer > 0.0f))
            {
                if (distSq <= 11.5f * 11.5f) a.FleeTimer = 2.8f;
                Vector3 away = pos - playerPos;
                away.Y = 0.0f;
                if (away.LengthSquared() > 0.01f)
                {
                    moveDir = away.Normalized();
                    targetSpeed = a.FleeTimer > 1.1f ? 6.2f : 3.2f;
                }
            }
            else if (!a.Hostile && _bushes != null && _bushes.TryFindNearestRipeBush(pos, 26.0f, out Vector3 bushPos))
            {
                Vector3 toBush = bushPos - pos;
                toBush.Y = 0.0f;
                float dBush = toBush.Length();
                if (dBush > 2.6f)
                {
                    moveDir = toBush / dBush;
                    targetSpeed = 2.0f;
                }
                else
                {
                    moveDir = Vector3.Zero;
                    targetSpeed = 0.0f;
                }
            }
            else
            {
                a.WanderTimer -= dt;
                if (a.WanderTimer <= 0.0f)
                {
                    a.WanderTimer = 3.5f + (float)Random.Shared.NextDouble() * 4.5f;
                    if (Random.Shared.NextDouble() < 0.28)
                    {
                        a.WanderDir = Vector3.Zero;
                    }
                    else
                    {
                        float ang = (float)Random.Shared.NextDouble() * Mathf.Tau;
                        a.WanderDir = new Vector3(Mathf.Cos(ang), 0.0f, Mathf.Sin(ang));
                    }
                }
                moveDir = a.WanderDir;
                targetSpeed = moveDir.LengthSquared() > 0.01f ? 2.2f : 0.0f;
            }

            if (moveDir.LengthSquared() > 0.001f)
            {
                moveDir = SteerAroundWaterAndStructures(pos, moveDir, a.TurnBias);
                if (moveDir.LengthSquared() < 0.001f)
                {
                    a.TurnBias = -a.TurnBias;
                    a.WanderDir = -a.WanderDir;
                    targetSpeed = 0.0f;
                }
            }

            a.CurrentSpeed = Mathf.Lerp(a.CurrentSpeed, targetSpeed, Mathf.Clamp(dt * 4.5f, 0.0f, 1.0f));

            if (moveDir.LengthSquared() > 0.001f && a.CurrentSpeed > 0.25f)
            {
                Vector3 next = pos + moveDir * (a.CurrentSpeed * dt);
                float gy = _terrain.SampleHeightAtWorld(next.X, next.Z);
                if (gy >= _terrain.WaterLevel + 0.15f)
                {
                    a.Node.GlobalPosition = new Vector3(next.X, gy, next.Z);
                    float yaw = Mathf.Atan2(moveDir.X, moveDir.Z);
                    a.Node.Rotation = new Vector3(0.0f, Mathf.LerpAngle(a.Node.Rotation.Y, yaw, Mathf.Clamp(dt * 6.5f, 0.0f, 1.0f)), 0.0f);
                }
                bool gallop = a.CurrentSpeed > 4.2f;
                float animSpd = Mathf.Clamp(a.CurrentSpeed / (gallop ? 4.8f : 2.2f), 0.75f, 2.0f);
                CompanionDog.PlayFuzzyAnimation(a.Anim, gallop ? "gallop" : "walk", "run", "walk", animSpd);
            }
            else
            {
                CompanionDog.PlayFuzzyAnimation(a.Anim, "idle", "eat", "idle", 1.0f);
            }
        }
        FrameProfiler.EndWildlife(t0);
    }

    /*
     * Probes fan-shaped candidate directions to avoid deep water and player-built
     * structures (identified by the "structure_id" collider metadata).
     */
    private Vector3 SteerAroundWaterAndStructures(Vector3 pos, Vector3 desiredDir, int bias)
    {
        if (_terrain == null) return desiredDir;
        var space = GetWorld3D().DirectSpaceState;
        // Test forward first, then progressively wider angles favoring the agent's turn bias.
        ReadOnlySpan<float> angles = stackalloc float[] { 0.0f, bias * 0.85f, -bias * 0.85f, bias * 1.55f, -bias * 1.55f, Mathf.Pi };
        _steerQuery ??= new PhysicsRayQueryParameters3D();

        for (int i = 0; i < angles.Length; i++)
        {
            Vector3 cand = desiredDir.Rotated(Vector3.Up, angles[i]);
            Vector3 probe = pos + cand * 2.8f;
            float gy = _terrain.SampleHeightAtWorld(probe.X, probe.Z);
            if (gy < _terrain.WaterLevel + 0.18f) continue;

            Vector3 from = pos + Vector3.Up * 0.65f;
            Vector3 to = from + cand * 2.4f;
            _steerQuery.From = from;
            _steerQuery.To = to;
            var hit = space.IntersectRay(_steerQuery);
            if (hit.Count > 0 && hit[KeyCollider].Obj is Node col && col.HasMeta(MetaStructureId))
            {
                continue;
            }
            return cand;
        }
        return Vector3.Zero;
    }

    /*
     * Attempts to spawn one biome-appropriate wildlife agent in an annulus around the
     * player (excluding the central spawn clearing and water) up to MaxWildlife.
     */
    private void MaintainWildlifePopulation()
    {
        if (_agents.Count >= MaxWildlife || _player == null || _terrain?.Generator == null) return;

        Vector3 p = _player.GlobalPosition;
        float ang = (float)Random.Shared.NextDouble() * Mathf.Tau;
        float r = 28.0f + (float)Random.Shared.NextDouble() * 34.0f;
        float wx = p.X + Mathf.Cos(ang) * r;
        float wz = p.Z + Mathf.Sin(ang) * r;
        if (wx * wx + wz * wz < 24.0f * 24.0f) return;

        float gy = _terrain.SampleHeightAtWorld(wx, wz);
        if (gy < _terrain.WaterLevel + 0.4f) return;

        TerrainBiome b = _terrain.SampleBiomeAtWorld(wx, wz);
        bool hostile = b != TerrainBiome.Plains;
        int id = _nextId++;
        Node3D node = BuildWildlifeNode(id, b, hostile);
        node.Position = new Vector3(wx, gy, wz);
        AddChild(node);

        AnimationPlayer? anim = CompanionDog.FindAnimationPlayer(node);
        CompanionDog.ConfigureLoopingAnimations(anim);

        _agents.Add(new WildlifeAgent
        {
            Id = id,
            Node = node,
            Anim = anim,
            HomeBiome = b,
            Hostile = hostile,
            Health = hostile ? 50.0f : 30.0f,
            HomePos = node.Position,
            WanderDir = Vector3.Forward,
            WanderTimer = 1.0f
        });
    }

    /*
     * Builds a wildlife Node3D from an external glTF animal asset when available,
     * falling back to a flat-shaded procedural box mesh, plus a StaticBody3D hit collider.
     */
    private static Node3D BuildWildlifeNode(int id, TerrainBiome biome, bool hostile)
    {
        var root = new Node3D { Name = $"Wildlife_{id}_{biome}" };
        string extPath = biome switch
        {
            TerrainBiome.Plains => (id % 3) switch
            {
                0 => "res://assets/external/Animals/glTF/Deer.gltf",
                1 => "res://assets/external/Animals/glTF/Fox.gltf",
                _ => "res://assets/external/Animals/glTF/Stag.gltf"
            },
            _ => "res://assets/external/Animals/glTF/Wolf.gltf"
        };

        if (ResourceLoader.Exists(extPath) && GD.Load<PackedScene>(extPath) is PackedScene glb)
        {
            Node3D model = glb.Instantiate<Node3D>();
            float sc = biome == TerrainBiome.Plains ? 0.50f : 0.56f;
            model.Scale = new Vector3(sc, sc, sc);
            root.AddChild(model);
        }
        else
        {
            var st = MeshBuilderUtil.BeginFlatMesh();
            Color bodyCol = biome switch
            {
                TerrainBiome.Plains => (id % 2 == 0) ? new Color(0.56f, 0.42f, 0.28f) : new Color(0.76f, 0.40f, 0.18f),
                TerrainBiome.Mountains => new Color(0.54f, 0.58f, 0.62f),
                TerrainBiome.SaltFlats => new Color(0.68f, 0.62f, 0.46f),
                _ => new Color(0.32f, 0.18f, 0.16f)
            };
            Color dark = bodyCol * 0.68f;
            float sz = hostile ? 1.18f : 0.92f;

            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.68f * sz, 0.0f), new Vector3(0.52f * sz, 0.48f * sz, 1.15f * sz), bodyCol);
            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.96f * sz, 0.58f * sz), new Vector3(0.36f * sz, 0.34f * sz, 0.42f * sz), bodyCol);
            MeshBuilderUtil.AddBox(st, new Vector3(-0.18f * sz, 0.26f * sz, 0.38f * sz), new Vector3(0.14f * sz, 0.52f * sz, 0.14f * sz), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.18f * sz, 0.26f * sz, 0.38f * sz), new Vector3(0.14f * sz, 0.52f * sz, 0.14f * sz), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(-0.18f * sz, 0.26f * sz, -0.38f * sz), new Vector3(0.14f * sz, 0.52f * sz, 0.14f * sz), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.18f * sz, 0.26f * sz, -0.38f * sz), new Vector3(0.14f * sz, 0.52f * sz, 0.14f * sz), dark);

            if (hostile)
            {
                MeshBuilderUtil.AddBox(st, new Vector3(-0.10f * sz, 1.02f * sz, 0.78f * sz), new Vector3(0.08f, 0.08f, 0.08f), new Color(0.95f, 0.28f, 0.18f));
                MeshBuilderUtil.AddBox(st, new Vector3(0.10f * sz, 1.02f * sz, 0.78f * sz), new Vector3(0.08f, 0.08f, 0.08f), new Color(0.95f, 0.28f, 0.18f));
            }

            root.AddChild(new MeshInstance3D
            {
                Name = "WildlifeMesh",
                Mesh = st.Commit(),
                MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
            });
        }

        var colBody = new StaticBody3D { Name = "WildlifeCollider" };
        colBody.SetMeta("wildlife_id", id);
        colBody.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 0.65f, 0.0f),
            Shape = new BoxShape3D { Size = new Vector3(0.95f, 1.15f, 1.45f) }
        });
        root.AddChild(colBody);

        return root;
    }
}
