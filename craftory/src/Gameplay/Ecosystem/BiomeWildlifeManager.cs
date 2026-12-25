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

    private const int MaxWildlife = 15;
        private readonly record struct AnimalAudioProfile(float BasePitch, float VolumeDb, float Jitter);

    public event Action<string>? WildlifeToast;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private CompanionDog? _dog;
    private FruitBushManager? _bushes;
    private readonly List<WildlifeAgent> _agents = new();
    private readonly List<(Node3D Body, float Life)> _ragdolls = new();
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
            AnimalAudioProfile audio = GetAnimalAudioProfile(a);
            IndustrialAudioManager.PlayAnimalHit(audio.BasePitch, audio.VolumeDb, audio.Jitter);
            a.FleeTimer = 3.5f;
            if (a.Health <= 0.0f)
            {
                int meatCount = a.Hostile ? 2 : 1;
                if (_player != null)
                {
                    _player.AddItem(ItemId.RawMeat, meatCount);
                    WildlifeToast?.Invoke($"+{meatCount} RAW MEAT (+35 HP EACH)");
                }
                _agents.RemoveAt(i);
                if (IsInstanceValid(a.Node))
                {
                    PlayDeathThenRagdoll(a);
                }
                return true;
            }
            PlayHitReact(a);
            return true;
        }
        return false;
    }



    /*
     * Maps a wildlife species key to its base pitch multiplier, dB level, and per-call jitter.
     * Replace the placeholder switch arms with your exact species enum or string keys.
     */
    private static AnimalAudioProfile GetAnimalAudioProfile(WildlifeAgent a)
    {
        // TODO: replace with your actual species/kind field on WildlifeAgent (e.g., a.Kind or a.Species)
        string speciesKey = a.Node.Name.ToString().ToLowerInvariant();

        if (speciesKey.Contains("bull") || speciesKey.Contains("cow"))
            return new AnimalAudioProfile(BasePitch: 0.72f, VolumeDb: -12.5f, Jitter: 0.07f);
        if (speciesKey.Contains("deer") || speciesKey.Contains("stag"))
            return new AnimalAudioProfile(BasePitch: 0.96f, VolumeDb: -14.5f, Jitter: 0.08f);
        if (speciesKey.Contains("wolf") || speciesKey.Contains("dog") || speciesKey.Contains("fox"))
            return new AnimalAudioProfile(BasePitch: 1.18f, VolumeDb: -15.0f, Jitter: 0.10f);

        return new AnimalAudioProfile(BasePitch: 1.0f, VolumeDb: -14.5f, Jitter: 0.08f);
    }

    /*
     * Plays a random hit-reaction animation on the animal if supported by its AnimationPlayer.
     */
    private static void PlayHitReact(WildlifeAgent a)
    {
        if (a.Anim == null) return;

        // Assert hurt animations from external glTF animals are exist and named "Idle_HitReact1" and "Idle_HitReact2".
        bool has1 = a.Anim.HasAnimation("Idle_HitReact1");
        bool has2 = a.Anim.HasAnimation("Idle_HitReact2");
        if (!has1 && !has2) return;

        // If both exist, randomly pick one; otherwise pick whichever exists.
        string clip = (has1 && has2)
            ? (Random.Shared.Next(2) == 0 ? "Idle_HitReact1" : "Idle_HitReact2")
            : (has1 ? "Idle_HitReact1" : "Idle_HitReact2");

        AnimationPlayer anim = a.Anim;
        Animation? res = anim.GetAnimation(clip);
        if (res != null) res.LoopMode = Animation.LoopModeEnum.None;

        anim.Play(clip, customBlend: 0.1f);

        AnimationPlayer.AnimationFinishedEventHandler? onFinished = null;
        onFinished = (StringName finishedName) =>
        {
            if (finishedName != clip) return;
            anim.AnimationFinished -= onFinished;
            if (!IsInstanceValid(a.Node) || a.Health <= 0.0f) return;

            string resume = anim.HasAnimation("Gallop") ? "Gallop"
                : anim.HasAnimation("Walk") ? "Walk"
                : string.Empty;
            if (resume.Length > 0)
            {
                anim.Play(resume, customBlend: 0.15f);
            }
        };
        anim.AnimationFinished += onFinished;
    }

    /*
     * Strips hit colliders immediately, plays the Death clip if available,
     * and hands the animal off to SpawnAnimalRagdoll once the clip finishes.
     */
    private void PlayDeathThenRagdoll(WildlifeAgent a)
    {
        foreach (Node child in a.Node.GetChildren())
        {
            if (child is StaticBody3D sb) sb.QueueFree();
        }

        if (a.Anim != null && a.Anim.HasAnimation("Death"))
        {
            AnimationPlayer anim = a.Anim;
            Animation? res = anim.GetAnimation("Death");
            if (res != null) res.LoopMode = Animation.LoopModeEnum.None;
            anim.Play("Death", customBlend: 0.1f);

            AnimationPlayer.AnimationFinishedEventHandler? onFinished = null;
            onFinished = (StringName finishedName) =>
            {
                if (finishedName != "Death") return;
                anim.AnimationFinished -= onFinished;
                if (IsInstanceValid(a.Node))
                {
                    SpawnAnimalRagdoll(a);
                }
            };
            anim.AnimationFinished += onFinished;
            return;
        }

        SpawnAnimalRagdoll(a);
    }

    /*
     * Recursively searches root and its descendants for the first node matching type T.
     */
    private static T? FindNodeOfType<T>(Node root) where T : Node
    {
        if (root is T match) return match;
        foreach (Node child in root.GetChildren())
        {
            T? found = FindNodeOfType<T>(child);
            if (found != null) return found;
        }
        return null;
    }

    /*
     * Converts a killed wildlife node into a temporary RigidBody3D ragdoll whose box collider
     * is centered on the visual model's real merged AABB so it never floats or drifts off-center.
     */
private void SpawnAnimalRagdoll(WildlifeAgent a)
    {
        a.Anim?.Stop(keepState: true);
        Vector3 worldPos = a.Node.GlobalPosition;
        Basis worldBasis = a.Node.GlobalBasis;

        // Strip static hit colliders so they do not conflict with the dynamic ragdoll body.
        foreach (Node child in a.Node.GetChildren())
        {
            if (child is StaticBody3D sb) sb.QueueFree();
        }

        Vector3 pushDir = _player != null
            ? (worldPos - _player.GlobalPosition).Normalized()
            : Vector3.Forward;
        pushDir.Y = 0.0f;
        if (pushDir.LengthSquared() < 0.01f) pushDir = Vector3.Forward;
        pushDir = pushDir.Normalized();

        if (TryStartProceduralBoneRagdoll(a, pushDir))
        {
            // Requires _ragdolls to hold (Node3D, float) instead of (RigidBody3D, float).
            _ragdolls.Add((a.Node, 10.0f));
            return;
        }

        // Compute the true visual bounding box in the animal's local space to center the collider.
        Aabb localBounds = ComputeMergedLocalAabb(a.Node);
        Vector3 boundsCenter = localBounds.Position + localBounds.Size * 0.5f;
        Vector3 boxSize = new(
            Mathf.Max(0.35f, localBounds.Size.X * 0.78f),
            Mathf.Max(0.35f, localBounds.Size.Y * 0.85f),
            Mathf.Max(0.45f, localBounds.Size.Z * 0.82f));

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
            Shape = new BoxShape3D { Size = boxSize }
        });

        // AddChild must precede GlobalPosition/GlobalBasis and Reparent so the body is in-tree.
        AddChild(rb);
        rb.GlobalPosition = worldPos + worldBasis * boundsCenter;
        rb.GlobalBasis = worldBasis;
        a.Node.Reparent(rb, keepGlobalTransform: false);
        a.Node.Position = -boundsCenter;
        a.Node.Rotation = Vector3.Zero;

        rb.LinearVelocity = pushDir * 4.2f + Vector3.Up * 3.0f;
        rb.AngularVelocity = new Vector3(
            ((float)Random.Shared.NextDouble() - 0.5f) * 8.0f,
            ((float)Random.Shared.NextDouble() - 0.5f) * 5.0f,
            ((float)Random.Shared.NextDouble() < 0.5f ? -1.0f : 1.0f) * 5.8f);

        _ragdolls.Add((rb, 10.0f));
    }

/*
     * Procedurally attaches a PhysicalBoneSimulator3D and Pin-jointed PhysicalBone3D
     * capsules to the animal's Skeleton3D and starts physics simulation immediately.
     * Returns false if no Skeleton3D or usable bones are found.
     */
    private bool TryStartProceduralBoneRagdoll(WildlifeAgent a, Vector3 pushDir)
    {
        Skeleton3D? skel = FindNodeOfType<Skeleton3D>(a.Node);
        if (skel == null || skel.GetBoneCount() == 0) return false;

        var sim = new PhysicalBoneSimulator3D { Name = "ProceduralRagdollSim" };
        skel.AddChild(sim);

        int boneCount = skel.GetBoneCount();
        PhysicalBone3D? impulseTarget = null;

        for (int i = 0; i < boneCount; i++)
        {
            string boneName = skel.GetBoneName(i);
            string lower = boneName.ToLowerInvariant();

            // Skip root/IK/control bones commonly exported by Blender rigs.
            if (skel.GetBoneParent(i) == -1 ||
                lower.Contains("root") ||
                lower.Contains("ik") ||
                lower.Contains("pole") ||
                lower.Contains("target") ||
                lower.Contains("ctrl"))
            {
                continue;
            }

            // Estimate capsule length from the distance to the bone's first child (if any).
            int[] children = skel.GetBoneChildren(i);
            float length = 0.28f;
            if (children.Length > 0)
            {
                Transform3D boneRest = skel.GetBoneGlobalRest(i);
                Transform3D childRest = skel.GetBoneGlobalRest(children[0]);
                length = Mathf.Clamp(boneRest.Origin.DistanceTo(childRest.Origin), 0.14f, 1.1f);
            }
            float radius = Mathf.Clamp(length * 0.22f, 0.06f, 0.18f);

            var pb = new PhysicalBone3D
            {
                Name = $"PB_{boneName}",
                Mass = 2.0f,
                LinearDamp = 0.4f,
                AngularDamp = 0.8f,
                CollisionLayer = 0,
                CollisionMask = 1,
                JointType = PhysicalBone3D.JointTypeEnum.Pin
            };
            pb.Set("bone_name", boneName);

            pb.AddChild(new CollisionShape3D
            {
                Shape = new CapsuleShape3D { Radius = radius, Height = Mathf.Max(radius * 2.1f, length) }
            });

            sim.AddChild(pb);

            if (pb.GetBoneId() < 0)
            {
                GD.PushWarning($"Ragdoll bone '{boneName}' failed to bind on {a.Node.Name}.");
            }

            impulseTarget ??= pb;
        }

        if (impulseTarget == null)
        {
            sim.QueueFree();
            return false;
        }

        sim.Active = true;
        sim.PhysicalBonesStartSimulation();
        impulseTarget.ApplyCentralImpulse(pushDir * 10.0f + Vector3.Up * 4.0f);
        return true;
    }

    /*
     * Merges the local AABBs of all MeshInstance3Ds beneath root so ragdoll colliders
     * hug the actual rendered animal silhouette regardless of glTF pivot origin.
     */
    private static Aabb ComputeMergedLocalAabb(Node3D root)
    {
        bool hasAny = false;
        Aabb merged = new(Vector3.Zero, Vector3.One * 0.8f);
        Transform3D invRoot = root.GlobalTransform.AffineInverse();
        AccumulateMeshAabbs(root, invRoot, ref merged, ref hasAny);
        return hasAny ? merged : new Aabb(new Vector3(-0.35f, 0.0f, -0.55f), new Vector3(0.70f, 0.90f, 1.10f));
    }

    private static void AccumulateMeshAabbs(Node node, Transform3D invRoot, ref Aabb merged, ref bool hasAny)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            Aabb local = (invRoot * mi.GlobalTransform) * mi.Mesh.GetAabb();
            if (!hasAny) { merged = local; hasAny = true; }
            else merged = merged.Merge(local);
        }
        foreach (Node c in node.GetChildren())
        {
            AccumulateMeshAabbs(c, invRoot, ref merged, ref hasAny);
        }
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
            OutlineUtil.ApplyOutlineRecursive(model, 0.022f, 60.0f);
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
