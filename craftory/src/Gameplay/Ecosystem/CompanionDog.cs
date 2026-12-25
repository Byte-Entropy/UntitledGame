using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Companion dog entity (default name "BOLT", renamable in InventoryMenu and saved in SaveData).
 * Follows the player, sits/stays on [F], barks toward nearby unhighlighted mineral deposits,
 * occasionally discovers biome ores, and displays a nearby 3D name tag.
 */
public partial class CompanionDog : CharacterBody3D
{
    public const float MaxHealth = 60.0f;

    public string PetName { get; set; } = "BOLT";
    public float Health { get; private set; } = MaxHealth;
    public bool IsSitting { get; private set; }
    public bool IsSleeping { get; private set; }
    public ItemId CarriedItem { get; private set; } = ItemId.None;

    public event Action<string>? DogToast;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private Node3D _visualRoot = null!;
    private AnimationPlayer? _animPlayer;
    private MeshInstance3D? _carriedItemVisual;
    private Label3D? _nameTag;
    private float _discoverTimer = 24.0f;
    private float _pointBarkTimer = 11.0f;
    private float _bobTime;
    private float _runHoldTimer;
    private float _curHorizSpeed;

    /*
     * Stores references to the player and terrain view needed for following,
     * water buoyancy, ore pointing, and biome-based item discovery.
     */
    public void Initialize(PlayerController? player, WorldTerrainView? terrain)
    {
        _player = player;
        _terrain = terrain;
    }

    /*
     * Sanitizes, uppercases, and truncates (max 18 chars) the companion's display name,
     * falling back to "BOLT", and refreshes the 3D name tag if present.
     */
    public void SetPetName(string rawName)
    {
        var clean = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(rawName))
        {
            foreach (char ch in rawName.Trim())
            {
                if (!char.IsControl(ch)) clean.Append(ch);
                if (clean.Length >= 18) break;
            }
        }
        string finalName = clean.Length > 0 ? clean.ToString().Trim().ToUpperInvariant() : "BOLT";
        PetName = finalName;
        if (_nameTag != null) _nameTag.Text = finalName;
    }

    /*
     * Configures CharacterBody3D slope limits, builds visual and collider nodes,
     * and places the dog beside the player's starting position.
     */
    public override void _Ready()
    {
        SetMeta("companion_dog", true);
        FloorMaxAngle = Mathf.DegToRad(56.0f);
        FloorSnapLength = 0.35f;

        BuildVisual();
        BuildPhysicsCollider();

        if (_player != null)
        {
            Vector3 p = _player.GlobalPosition + new Vector3(2.4f, 0.0f, 2.0f);
            float gy = _terrain != null ? _terrain.SampleHeightAtWorld(p.X, p.Z) : p.Y;
            GlobalPosition = new Vector3(p.X, gy + 0.5f, p.Z);
        }
    }

    /*
     * Returns the contextual interaction prompt shown when the player aims at the dog.
     */
    public string GetInteractHint()
    {
        if (IsSleeping) return $"{PetName} IS RESTING ({Mathf.RoundToInt(Health)}/{MaxHealth:F0} HP)";
        if (CarriedItem != ItemId.None) return $"TAKE {ItemCatalog.GetDisplayName(CarriedItem).ToUpperInvariant()} FROM {PetName}";
        return IsSitting ? $"CALL {PetName} (FOLLOW)" : $"TELL {PetName} TO SIT / STAY";
    }

    /*
     * Handles player [F] interaction: transfers any carried ore to the player's inventory
     * or toggles sit/follow state (no-op while resting).
     */
    public void Interact(PlayerController player)
    {
        if (IsSleeping)
        {
            DogToast?.Invoke($"{PetName} IS RESTING â€” RECOVERING HEALTH");
            return;
        }

        if (CarriedItem != ItemId.None)
        {
            ItemId item = CarriedItem;
            CarriedItem = ItemId.None;
            if (_carriedItemVisual != null) _carriedItemVisual.Visible = false;
            player.AddItem(item, 1);
            IndustrialAudioManager.PlayDogBark();
            DogToast?.Invoke($"UNLOADED 1x {ItemCatalog.GetDisplayName(item).ToUpperInvariant()} FROM {PetName}");
            return;
        }

        IsSitting = !IsSitting;
        IndustrialAudioManager.PlayDogBark();
        DogToast?.Invoke(IsSitting ? $"{PetName} IS SITTING (STAY)" : $"{PetName} IS FOLLOWING");
    }

    /*
     * Reduces the companion's health and puts it into a non-interactive resting state
     * once health drops to or below 5 HP.
     */
    public void TakeDamage(float amount)
    {
        if (IsSleeping || amount <= 0.0f) return;
        Health = Mathf.Max(0.0f, Health - amount);
        if (Health <= 5.0f)
        {
            IsSleeping = true;
            IsSitting = false;
            DogToast?.Invoke($"{PetName} TOOK TOO MUCH DAMAGE â€” LAYING DOWN TO REST");
        }
    }

    /*
     * Drives physics movement (gravity, water buoyancy, wall-hop, catch-up teleport),
     * health regen, sit/sleep postures, animations, and idle ore discovery/pointing.
     */
    public override void _PhysicsProcess(double delta)
    {
        if (_player == null || _terrain == null) return;
        float dt = (float)delta;
        _bobTime += dt;

        Vector3 vel = Velocity;
        float wl = _terrain.Generator?.WaterLevel ?? InfiniteWorldGenerator.DefaultWaterLevel;
        bool inWater = GlobalPosition.Y < wl - 0.15f;

        if (inWater)
        {
            vel.Y = Mathf.Lerp(vel.Y, Mathf.Clamp((wl - 0.25f - GlobalPosition.Y) * 6.0f, -3.0f, 4.5f), Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
        }
        else if (!IsOnFloor())
        {
            vel.Y -= 22.0f * dt;
        }
        else if (vel.Y < 0.0f)
        {
            vel.Y = 0.0f;
        }

        if (IsSleeping)
        {
            Health = Mathf.Min(MaxHealth, Health + 5.0f * dt);
            vel.X = 0.0f;
            vel.Z = 0.0f;
            Velocity = vel;
            MoveAndSlide();
            _visualRoot.Scale = _visualRoot.Scale.Lerp(new Vector3(1.05f, 0.55f, 1.10f), Mathf.Clamp(dt * 6.0f, 0.0f, 1.0f));
            TryPlayAnim("death", "sleep", "idle");
            if (Health >= MaxHealth - 0.1f)
            {
                Health = MaxHealth;
                IsSleeping = false;
                IndustrialAudioManager.PlayDogBark();
                DogToast?.Invoke($"{PetName} IS RESTED AND READY");
            }
            return;
        }

        Health = Mathf.Min(MaxHealth, Health + 1.2f * dt);

        Vector3 targetPos = _player.GlobalPosition;
        Vector3 toPlayer = targetPos - GlobalPosition;
        toPlayer.Y = 0.0f;
        float dist = toPlayer.Length();
        if (_nameTag != null) _nameTag.Visible = dist < 14.0f;

        if (!IsSitting && dist > 48.0f)
        {
            Vector3 snap = targetPos - _player.GlobalTransform.Basis.Z * -2.6f;
            float gy = _terrain.SampleHeightAtWorld(snap.X, snap.Z);
            GlobalPosition = new Vector3(snap.X, Mathf.Max(gy, targetPos.Y) + 0.5f, snap.Z);
            Velocity = Vector3.Zero;
            return;
        }

        if (IsSitting)
        {
            vel.X = 0.0f;
            vel.Z = 0.0f;
            Velocity = vel;
            MoveAndSlide();
            _visualRoot.Scale = _visualRoot.Scale.Lerp(new Vector3(1.0f, 0.82f, 1.0f), Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            _visualRoot.Position = _visualRoot.Position.Lerp(Vector3.Zero, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            TryPlayAnim("idle", "sit", "eat");
            return;
        }

        _visualRoot.Scale = _visualRoot.Scale.Lerp(Vector3.One, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));

        if (dist > 3.2f)
        {
            float targetSpeed = dist > 8.5f ? 9.2f : 4.6f;
            if (dist > 8.5f) _runHoldTimer = 0.75f;
            else if (_runHoldTimer > 0.0f) { _runHoldTimer -= dt; targetSpeed = 7.6f; }

            _curHorizSpeed = Mathf.Lerp(_curHorizSpeed, targetSpeed, Mathf.Clamp(dt * 6.5f, 0.0f, 1.0f));
            Vector3 dir = toPlayer / dist;
            vel.X = dir.X * _curHorizSpeed;
            vel.Z = dir.Z * _curHorizSpeed;

            if (IsOnFloor() && IsOnWall())
            {
                vel.Y = 7.2f;
            }

            Velocity = vel;
            MoveAndSlide();

            float targetYaw = Mathf.Atan2(dir.X, dir.Z);
            Rotation = new Vector3(0.0f, Mathf.LerpAngle(Rotation.Y, targetYaw, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f)), 0.0f);
            bool gallop = _curHorizSpeed > 5.8f;
            float animSpeed = Mathf.Clamp(_curHorizSpeed / (gallop ? 4.2f : 2.1f), 0.9f, 2.35f);
            TryPlayAnim(gallop ? "gallop" : "walk", "run", "walk", animSpeed);
        }
        else
        {
            _runHoldTimer = 0.0f;
            _curHorizSpeed = Mathf.Lerp(_curHorizSpeed, 0.0f, Mathf.Clamp(dt * 7.0f, 0.0f, 1.0f));
            vel.X = Mathf.Lerp(vel.X, 0.0f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            vel.Z = Mathf.Lerp(vel.Z, 0.0f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            Velocity = vel;
            MoveAndSlide();

            _visualRoot.Position = _visualRoot.Position.Lerp(Vector3.Zero, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
            if (_curHorizSpeed > 0.9f) TryPlayAnim("walk", "idle", "idle", Mathf.Clamp(_curHorizSpeed / 2.2f, 0.7f, 1.4f));
            else TryPlayAnim("idle", "idle_2", "idle", 1.0f);
            UpdateOrePointing(dt);
        }

        UpdateRandomDiscovery(dt);
    }

    /*
     * Periodically turns the dog toward the nearest loaded mineral deposit that is not
     * already scanner-highlighted and plays a bark cue.
     */
    private void UpdateOrePointing(float dt)
    {
        if (_terrain == null) return;
        _pointBarkTimer -= dt;
        if (_pointBarkTimer > 0.0f) return;

        MineralDeposit? best = null;
        float bestSq = 24.0f * 24.0f;
        foreach (MineralDeposit d in _terrain.GetLoadedDeposits())
        {
            if (d.Ore == _terrain.ActiveHighlightedOre) continue;
            float dx = d.WorldX - GlobalPosition.X;
            float dz = d.WorldZ - GlobalPosition.Z;
            float dSq = dx * dx + dz * dz;
            if (dSq < bestSq && dSq > 4.0f * 4.0f)
            {
                bestSq = dSq;
                best = d;
            }
        }

        if (best != null)
        {
            Vector3 dir = new Vector3(best.WorldX - GlobalPosition.X, 0.0f, best.WorldZ - GlobalPosition.Z).Normalized();
            Rotation = new Vector3(0.0f, Mathf.Atan2(dir.X, dir.Z), 0.0f);
            IndustrialAudioManager.PlayDogBark();
            _pointBarkTimer = 18.0f;
        }
        else
        {
            _pointBarkTimer = 6.0f;
        }
    }

    /*
     * Periodically discovers a biome-appropriate ore when outside the spawn clearing,
     * tinting and showing the carried-item visual in the dog's mouth.
     */
    private void UpdateRandomDiscovery(float dt)
    {
        if (CarriedItem != ItemId.None || _terrain?.Generator == null) return;
        if (GlobalPosition.X * GlobalPosition.X + GlobalPosition.Z * GlobalPosition.Z < 20.0f * 20.0f) return;

        _discoverTimer -= dt;
        if (_discoverTimer > 0.0f) return;
        _discoverTimer = 38.0f + (float)Random.Shared.NextDouble() * 34.0f;

        TerrainBiome b = _terrain.SampleBiomeAtWorld(GlobalPosition.X, GlobalPosition.Z);
        ItemId[] pool = b switch
        {
            TerrainBiome.Mountains => new[] { ItemId.Copper, ItemId.Sphalerite, ItemId.Galena, ItemId.Molybdenite },
            TerrainBiome.SaltFlats => new[] { ItemId.Halite, ItemId.Lithium, ItemId.Trona },
            TerrainBiome.Volcanic => new[] { ItemId.Cobalt, ItemId.Cassiterite, ItemId.Tantalite },
            _ => new[] { ItemId.Ilmenite, ItemId.Coal, ItemId.Silicon }
        };

        CarriedItem = pool[Random.Shared.Next(pool.Length)];
        if (_carriedItemVisual != null)
        {
            var (r, g, bl) = ItemCatalog.GetColorRgb(CarriedItem);
            _carriedItemVisual.MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(new Color(r, g, bl), 0.9f);
            _carriedItemVisual.Visible = true;
        }

        IndustrialAudioManager.PlayDogBark();
        DogToast?.Invoke($"{PetName} HAS DISCOVERED {ItemCatalog.GetDisplayName(CarriedItem).ToUpperInvariant()}!");
    }

    /*
     * Constructs the dog's visual hierarchy from an external glTF model (or procedural
     * fallback mesh), plus the carried-item indicator and billboarded 3D name tag.
     */
    private void BuildVisual()
    {
        _visualRoot = new Node3D { Name = "DogVisual" };
        AddChild(_visualRoot);

        string[] extPaths =
        {
            "res://assets/external/Animals/glTF/Husky.gltf",
            "res://assets/external/Animals/glTF/ShibaInu.gltf",
            "res://assets/external/animals/dog.glb"
        };
        PackedScene? glb = null;
        for (int i = 0; i < extPaths.Length; i++)
        {
            if (ResourceLoader.Exists(extPaths[i]) && GD.Load<PackedScene>(extPaths[i]) is PackedScene loaded)
            {
                glb = loaded;
                break;
            }
        }
        if (glb != null)
        {
            Node3D model = glb.Instantiate<Node3D>();
            model.Scale = new Vector3(0.42f, 0.42f, 0.42f);
            _visualRoot.AddChild(model);
            OutlineUtil.ApplyOutlineRecursive(model, 0.020f, 55.0f);
            _animPlayer = FindAnimationPlayer(model);
            ConfigureLoopingAnimations(_animPlayer);
        }
        else
        {
            var st = MeshBuilderUtil.BeginFlatMesh();
            Color coat = new(0.62f, 0.44f, 0.26f);
            Color dark = new(0.28f, 0.22f, 0.16f);
            Color collar = new(0.76f, 0.56f, 0.22f);

            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.52f, 0.0f), new Vector3(0.42f, 0.36f, 0.86f), coat);
            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.72f, 0.44f), new Vector3(0.32f, 0.28f, 0.34f), coat);
            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.68f, 0.64f), new Vector3(0.18f, 0.14f, 0.18f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(-0.12f, 0.88f, 0.38f), new Vector3(0.09f, 0.16f, 0.09f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.12f, 0.88f, 0.38f), new Vector3(0.09f, 0.16f, 0.09f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.62f, 0.32f), new Vector3(0.38f, 0.10f, 0.10f), collar);
            MeshBuilderUtil.AddStrut(st, new Vector3(0.0f, 0.62f, -0.42f), new Vector3(0.0f, 0.86f, -0.68f), 0.10f, coat);

            MeshBuilderUtil.AddBox(st, new Vector3(-0.15f, 0.20f, 0.28f), new Vector3(0.12f, 0.40f, 0.12f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.15f, 0.20f, 0.28f), new Vector3(0.12f, 0.40f, 0.12f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(-0.15f, 0.20f, -0.28f), new Vector3(0.12f, 0.40f, 0.12f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(0.15f, 0.20f, -0.28f), new Vector3(0.12f, 0.40f, 0.12f), dark);

            _visualRoot.AddChild(new MeshInstance3D
            {
                Name = "DogProceduralMesh",
                Mesh = st.Commit(),
                MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
            });
        }

        var carrySt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFacetedCloud(carrySt, Vector3.Zero, 0.16f, 55, Colors.White);
        _carriedItemVisual = new MeshInstance3D
        {
            Name = "CarriedItem",
            Position = new Vector3(0.0f, 0.66f, 0.78f),
            Mesh = carrySt.Commit(),
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _visualRoot.AddChild(_carriedItemVisual);

        _nameTag = new Label3D
        {
            Name = "CompanionNameTag",
            Text = PetName,
            Position = new Vector3(0.0f, 1.35f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.0055f,
            FontSize = 26,
            OutlineSize = 6,
            Modulate = new Color(0.84f, 0.72f, 0.36f),
            OutlineModulate = new Color(0.08f, 0.10f, 0.12f),
            NoDepthTest = false
        };
        AddChild(_nameTag);
    }

    /*
     * Attaches the capsule CollisionShape3D used for CharacterBody3D ground and wall checks.
     */
    private void BuildPhysicsCollider()
    {
        AddChild(new CollisionShape3D
        {
            Name = "DogCollider",
            Position = new Vector3(0.0f, 0.46f, 0.0f),
            Shape = new CapsuleShape3D { Radius = 0.36f, Height = 0.92f }
        });
    }

    /*
     * Plays the first animation matching key1, key2, or key3 on the dog's AnimationPlayer.
     */
    private void TryPlayAnim(string key1, string key2, string key3, float speedScale = 1.0f)
    {
        PlayFuzzyAnimation(_animPlayer, key1, key2, key3, speedScale);
    }

    /*
     * Per-AnimationPlayer lookup cache that pre-interns StringNames and memoizes
     * fuzzy keyword matches to avoid per-frame allocations.
     */
    private sealed class AnimLookupCache
    {
        public readonly string[] Names;
        public readonly StringName[] StringNames;
        public readonly Dictionary<(string, string, string), StringName?> PickCache = new();
        public StringName? LastPlayed;

        /*
         * Pre-converts raw animation name strings into Godot StringName instances.
         */
        public AnimLookupCache(string[] names)
        {
            Names = names;
            StringNames = new StringName[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                StringNames[i] = new StringName(names[i]);
            }
        }
    }

    private static readonly ConditionalWeakTable<AnimationPlayer, AnimLookupCache> AnimCache = new();

    /*
     * Sets all non-death animations on an AnimationPlayer to linear looping so
     * imported glTF walk/run/idle clips repeat seamlessly.
     */
    public static void ConfigureLoopingAnimations(AnimationPlayer? ap)
    {
        if (ap == null) return;
        AnimLookupCache cache = AnimCache.GetValue(ap, static player => new AnimLookupCache(player.GetAnimationList()));
        for (int i = 0; i < cache.Names.Length; i++)
        {
            Animation? anim = ap.GetAnimation(cache.StringNames[i]);
            if (anim == null) continue;
            bool oneShot = cache.Names[i].Contains("death", StringComparison.OrdinalIgnoreCase);
            anim.LoopMode = oneShot ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
        }
    }

    /*
     * Crossfades to the first animation whose name contains key1, key2, or key3,
     * updating SpeedScale and avoiding redundant Play calls when already active.
     */
    public static void PlayFuzzyAnimation(AnimationPlayer? ap, string key1, string key2, string key3, float speedScale = 1.0f)
    {
        if (ap == null) return;
        if (Mathf.Abs(ap.SpeedScale - speedScale) > 0.001f)
        {
            ap.SpeedScale = speedScale;
        }

        AnimLookupCache cache = AnimCache.GetValue(ap, static player => new AnimLookupCache(player.GetAnimationList()));
        var key = (key1, key2, key3);
        if (!cache.PickCache.TryGetValue(key, out StringName? pick))
        {
            pick = FindMatchingAnim(cache, key1) ?? FindMatchingAnim(cache, key2) ?? FindMatchingAnim(cache, key3);
            cache.PickCache[key] = pick;
        }

        if (pick != null && (!ReferenceEquals(cache.LastPlayed, pick) || !ap.IsPlaying()))
        {
            ap.Play(pick, customBlend: 0.38);
            cache.LastPlayed = pick;
        }
    }

    /*
     * Performs a case-insensitive substring search across cached animation names.
     */
    private static StringName? FindMatchingAnim(AnimLookupCache cache, string keyword)
    {
        for (int i = 0; i < cache.Names.Length; i++)
        {
            if (cache.Names[i].Contains(keyword, StringComparison.OrdinalIgnoreCase)) return cache.StringNames[i];
        }
        return null;
    }

    /*
     * Recursively searches a node subtree and returns the first AnimationPlayer found.
     */
    public static AnimationPlayer? FindAnimationPlayer(Node root)
    {
        if (root is AnimationPlayer ap) return ap;
        foreach (Node c in root.GetChildren())
        {
            AnimationPlayer? found = FindAnimationPlayer(c);
            if (found != null) return found;
        }
        return null;
    }
}
