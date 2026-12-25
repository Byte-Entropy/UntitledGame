using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * PlayerController.cs (Core)
 * Player character controller split across four focused partial files:
 *   - PlayerController.cs                 : Exports, state, events, _Ready, spawn, cloud-drop, deathcam/ragdoll
 *   - PlayerController.Movement.cs        : Input, 60 Hz movement, slide/crouch/roll, belt carry, stamina, hazards
 *   - PlayerController.SuitAbilities.cs   : Era 0-4 suit traversal (steam boost, wall-run, grapple, laser-surf, portals)
 *   - PlayerController.CombatInventory.cs : Telemetry, inventory/hotbar, food healing, mining/combat, camera/posture
 */
public partial class PlayerController : CharacterBody3D
{
    [Export] public float WalkSpeed { get; set; } = 7.0f;
    [Export] public float SprintSpeed { get; set; } = 12.5f;
    [Export] public float CrouchSpeed { get; set; } = 3.5f;
    [Export] public float Acceleration { get; set; } = 12.0f;
    [Export] public float AirControl { get; set; } = 4.0f;
    [Export] public float JumpVelocity { get; set; } = 6.2f;
    [Export] public float DoubleJumpVelocity { get; set; } = 6.5f;
    [Export] public int MaxJumps { get; set; } = 2;
    [Export] public float Gravity { get; set; } = 16.0f;
    [Export] public float MouseSensitivity { get; set; } = 0.0026f;
    [Export] public float FallRespawnY { get; set; } = -20.0f;
    [Export] public float WalkStepDistance { get; set; } = 2.1f;
    [Export] public float SprintStepDistance { get; set; } = 2.75f;
    [Export] public float MaxStepHeight { get; set; } = 0.85f;
    [Export] public float BeltCarrySpeed { get; set; } = 2.25f;

    [Export] public float SlideMinSpeed { get; set; } = 6.8f;
    [Export] public float SlideStopSpeed { get; set; } = 4.8f;
    [Export] public float SlideInitialBoost { get; set; } = 1.22f;
    [Export] public float SlideFriction { get; set; } = 10.5f;
    [Export] public float SlideDownslopeAccel { get; set; } = 22.0f;
    [Export] public float SlideSteerStrength { get; set; } = 2.4f;
    [Export] public float SlideJumpBoost { get; set; } = 1.28f;
    [Export] public float MaxSlideSpeed { get; set; } = 21.0f;
    [Export] public float RunDownslopeBoost { get; set; } = 4.0f;

    [Export] public float RollSpeed { get; set; } = 14.5f;
    [Export] public float RollDuration { get; set; } = 0.36f;
    [Export] public float RollStaminaCost { get; set; } = 28.0f;
    [Export] public float RollDoubleTapWindow { get; set; } = 0.28f;

    [Export] public float StandEyeHeight { get; set; } = 1.55f;
    [Export] public float CrouchEyeHeight { get; set; } = 0.92f;
    [Export] public float NoclipSpeed { get; set; } = 18.0f;
    [Export] public float NoclipSprintSpeed { get; set; } = 42.0f;
    [Export] public float MaxHealth { get; set; } = 100.0f;
    [Export] public float MaxStamina { get; set; } = 100.0f;
    [Export] public float StaminaRegenRate { get; set; } = 26.0f;
    [Export] public float StaminaRegenDelay { get; set; } = 0.65f;
    [Export] public float MineReach { get; set; } = 7.0f;

    [Export] public bool StartInThirdPerson { get; set; } = false;
    [Export] public float ThirdPersonDistance { get; set; } = 5.0f;
    [Export] public float MinThirdPersonDistance { get; set; } = 2.5f;
    [Export] public float MaxThirdPersonDistance { get; set; } = 10.0f;

    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public ShaderMaterial? CharacterMaterial { get; set; }

    private Node3D _headPivot = null!;
    private SpringArm3D _springArm = null!;
    private Camera3D _camera = null!;
    private Node3D _visualBody = null!;
    private CollisionShape3D _collider = null!;
    private FootstepPlayer _footsteps = null!;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;

    private bool _isThirdPerson;
    private float _pitch;
    private float _currentArmLength;
    private Vector3 _spawnPosition;
    private float _stepDistanceAccum;
    private bool _wasOnFloor;

    private int _jumpsRemaining;
    private bool _jumpQueued;
    private bool _isCrouching;
    private bool _isSliding;
    private bool _isNoclip;
    private Vector3 _prevVelocity;
    private float _staminaRegenTimer;

    private float _lastShiftTapTime = -10.0f;
    private float _elapsedTime;
    private Vector3 _rollDir;
    private Vector3 _lastBeltPush;
    private PlayerFsm _fsm = null!;
    private int _oceanDamageTickCounter;
    private float _biomeHazardExposure;
    private float _biomeHazardDamageTimer;
    private bool _hasInitialSpawned;
    private float _shakeTimer;
    private float _steamBoostCooldown;
    private bool _isWallRunning;
    private Vector3 _wallRunNormal;
    private int _wallRunSide;
    private float _wallRunTilt;
    private bool _isGrappling;
    private Vector3 _grappleAnchor;
    private MeshInstance3D? _grappleCableMesh;
    private bool _isLaserSurfing;
    private Vector3 _laserSurfDir;
    private Vector3 _laserSurfTarget;
    private float _portalCooldown;
    private float _mineAttackCooldown;
    private float _swingAnimTimer;
    private const float SwingAnimDuration = 0.32f;
    private float _shakeDuration = 0.24f;
    private float _shakeMagnitude = 0.14f;

    private bool _isDying;
    private float _deathCamTimer;
    private Camera3D? _deathCamera;
    private RigidBody3D? _playerRagdoll;
    private bool _heldByLoadingScreen;
    private Vector3? _pendingSavedPosition;
    private bool _isCloudDropping;
    private bool _cloudDropWaitingChunks;
    private float _cloudDropMinWait;
    private float _cloudDropTime;
    private MeshInstance3D? _cloudDropVeil;
    private ShaderMaterial? _cloudDropVeilMat;
    private PhysicsRayQueryParameters3D? _selfRayQuery;
    private Godot.Collections.Array<Rid>? _selfExclude;
    private HazardNodeSpawner? _hazardSpawner;
    private FactoryVisualManager? _factoryVisuals;

    private static readonly StringName KeyCollider = new("collider");
    private static readonly StringName KeyPosition = new("position");
    private static readonly StringName KeyNormal = new("normal");
    private static readonly StringName MetaBeltSplineId = new("belt_spline_id");
    private static readonly StringName MetaBeltDir = new("belt_dir");
    private static readonly StringName MetaBeltLeverId = new("belt_lever_id");
    private static readonly StringName MetaDepositId = new("deposit_id");
    private static readonly StringName MetaStructureId = new("structure_id");
    private static readonly StringName MetaHazardId = new("hazard_id");
    private static readonly StringName MetaWildlifeId = new("wildlife_id");

    public bool IsDying => _isDying;
    public bool IsCloudDropping => _isCloudDropping;
    public bool IsGodMode => _fsm.GodMode;

    /*
     * Enables or disables debug noclip flight if the requested state differs from current.
     * Called by debug console/overlay commands.
     */
    public void SetNoclip(bool enabled)
    {
        if (_isNoclip == enabled) return;
        ToggleNoclip();
    }

    /*
     * Toggles invincibility in PlayerFsm; called by debug commands.
     */
    public void SetGodMode(bool enabled) => _fsm.GodMode = enabled;

    /*
     * Immediately kills the player through PlayerFsm to trigger the ragdoll/respawn flow.
     */
    public void KillPlayer() => _fsm.ForceKill();

    /*
     * Restores full health, stamina, and clears any active biome temperature exposure.
     */
    public void HealFull()
    {
        _fsm.Reset();
        Stamina = MaxStamina;
        _biomeHazardExposure = 0.0f;
        _biomeHazardDamageTimer = 0.0f;
        ActiveBiomeHazard = TerrainBiome.Plains;
    }

    /*
     * Teleports the player 2m above terrain height at (x, z), zeroes velocity,
     * and nudges WorldTerrainView to stream chunks around the destination.
     */
    public void TeleportTo(float x, float z)
    {
        float gy = _terrain != null ? _terrain.SampleHeightAtWorld(x, z) : 4.0f;
        GlobalPosition = new Vector3(x, gy + 2.0f, z);
        Velocity = Vector3.Zero;
        _terrain?.EnsureStreamingAround(x, z);
    }

    private readonly Dictionary<OreType, int> _inventory = new();
    private readonly Dictionary<ItemId, int> _itemInventory = new();
    private readonly ToolType[] _hotbar = new ToolType[6];
    private int _selectedSlot;

    public event Action<OreType, int, int>? DepositMined;
    public event Action? InventoryChanged;
    public event Action<int, ToolType>? EquipmentChanged;
    public event Action<int>? BeltLeverPulled;
    public event Action<float>? PlayerDamaged;
    public event Action? AttackDodged;
    public event Action? PlayerRespawned;
    public event Action? AppearanceChanged;
    public event Action<string>? StatusToast;

    public PlayerAppearance Appearance { get; } = new();

    /*
     * Rebuilds the 3D Cat Engineer body mesh with current PlayerAppearance settings
     * and notifies listeners (e.g. InventoryMenu 3D preview) to refresh.
     */
    public void ApplyAppearance()
    {
        RebuildVisualBody();
        AppearanceChanged?.Invoke();
    }

    /*
     * Restores the player's saved world position & yaw from SaveManager.
     * If the loading screen is still active, holds the player high above the saved (X, Z)
     * so WorldTerrainView streams chunks around the destination before releasing them.
     */
    public void RestoreSavedPosition(Vector3 pos, float yaw)
    {
        Rotation = new Vector3(0.0f, yaw, 0.0f);
        if (_heldByLoadingScreen)
        {
            _pendingSavedPosition = pos;
            GlobalPosition = new Vector3(pos.X, 112.0f, pos.Z);
            Velocity = Vector3.Zero;
            _terrain?.EnsureStreamingAround(pos.X, pos.Z);
            // The player will be released from the loading screen once chunks are ready.
        }
        else
        {
            _pendingSavedPosition = null;
            GlobalPosition = pos;
            Velocity = Vector3.Zero;
        }
    }

    public float Health => _fsm.Health;
    public float Stamina { get; private set; } = 100.0f;
    public float CurrentSpeed { get; private set; }
    public float HorizontalSpeed { get; private set; }
    public float CurrentAccel { get; private set; }
    public TerrainBiome CurrentBiome { get; private set; } = TerrainBiome.Plains;
    public Vector3? LookHitPosition { get; private set; }
    public MineralDeposit? HoveredDeposit { get; private set; }
    public int HoveredBeltLeverId { get; private set; } = -1;
    public IReadOnlyDictionary<OreType, int> Inventory => _inventory;
    public IReadOnlyDictionary<ItemId, int> ItemInventory => _itemInventory;
    public IReadOnlyList<ToolType> Hotbar => _hotbar;
    public int SelectedSlot => _selectedSlot;
    public ToolType EquippedTool => _hotbar[_selectedSlot];
    public bool IsNoclip => _isNoclip;
    public bool IsSliding => _isSliding;
    public bool IsCrouching => _isCrouching;
    public bool IsRolling => _fsm.IsRolling;
    public bool IsInvulnerable => _fsm.IsInvulnerable;
    public bool IsInWater { get; private set; }
    public float OceanFogIntensity { get; private set; }
    public float BiomeHazardExposure => Mathf.Abs(_biomeHazardExposure);
    public TerrainBiome ActiveBiomeHazard { get; private set; } = TerrainBiome.Plains;
    public PlayerState FsmState => _fsm.State;
    public Camera3D ActiveCamera => _camera;

    /*
     * Initializes PlayerFsm, starting hotbar (Chisel in slot 0), slope physics,
     * collider, camera rig, cat body mesh, and footstep audio, then defers initial spawn.
     */
    public override void _Ready()
    {
        _isThirdPerson = StartInThirdPerson;
        _currentArmLength = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _spawnPosition = GlobalPosition;
        _jumpsRemaining = MaxJumps;
        _fsm = new PlayerFsm(MaxHealth);
        _fsm.Died += StartDeathSequence;
        Stamina = MaxStamina;
        _hotbar[0] = ToolType.Chisel;
        _hotbar[1] = ToolType.None;
        _selectedSlot = 0;

        FloorMaxAngle = Mathf.DegToRad(58.0f);
        FloorStopOnSlope = true;
        FloorSnapLength = 0.35f;

        EnsureCollider();
        BuildCameraRig();
        BuildLowPolyPillBody();
        BuildFootstepPlayer();
        UpdateBodyVisibility();

        Input.MouseMode = Input.MouseModeEnum.Captured;

        CallDeferred(MethodName.PlaceAtMapCenter);
    }

    /*
     * Deferred startup step that resolves terrain/simulation nodes, samples terrain height at (0, 0),
     * and either holds the player above the clouds for the loading screen or begins the opening drop.
     */
    private void PlaceAtMapCenter()
    {
        if (TerrainPath == null || TerrainPath.IsEmpty) return;

        _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
        {
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        }
        if (_terrain?.Generator == null) return;

        float cy = _terrain.SampleHeightAtWorld(0.0f, 0.0f);
        _spawnPosition = new Vector3(0.0f, cy + 1.8f, 0.0f);
        if (_heldByLoadingScreen)
        {
            Vector3 holdPos = _pendingSavedPosition ?? _spawnPosition;
            GlobalPosition = new Vector3(holdPos.X, 112.0f, holdPos.Z);
            Velocity = Vector3.Zero;
            EnsureCloudDropVeil();
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = true;
        }
        else if (!_pendingSavedPosition.HasValue)
        {
            BeginCloudDrop(waitForChunks: false);
        }
        _hasInitialSpawned = true;
    }

    /*
     * Holds or releases the player during the initial loading screen.
     * When held, parks the player above the clouds (y=112), zeroes velocity, and shows the cloud veil.
     * Called by LoadingOverlay / MainBootstrap during world chunk preloading.
     */
    public void SetHeldByLoadingScreen(bool held)
    {
        _heldByLoadingScreen = held;
        if (held)
        {
            // Park above the cloud deck (y=112), zero velocity, and enable the cloud veil dome.
            EnsureCloudDropVeil();
            GlobalPosition = new Vector3(_spawnPosition.X, 112.0f, _spawnPosition.Z);
            Velocity = Vector3.Zero;
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = true;
        }
    }

    /*
     * Releases the player once initial chunks finish loading: snaps directly to a pending saved
     * coordinate if loading a save, or initiates the atmospheric cloud-drop intro for a new game.
     */
    public void ReleaseFromLoadingIntoCloudDrop()
    {
        _heldByLoadingScreen = false;
        if (_pendingSavedPosition.HasValue)
        {
            Vector3 saved = _pendingSavedPosition.Value;
            _pendingSavedPosition = null;
            _isCloudDropping = false;
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = false;
            GlobalPosition = saved;
            Velocity = Vector3.Zero;
            return;
        }
        if (_terrain?.Generator != null)
        {
            float cy = _terrain.SampleHeightAtWorld(_spawnPosition.X, _spawnPosition.Z);
            _spawnPosition = new Vector3(_spawnPosition.X, cy + 1.8f, _spawnPosition.Z);
        }
        BeginCloudDrop(waitForChunks: false);
    }

    /*
     * Triggered by PlayerFsm.Died: closes open UI menus, cancels active traversal states,
     * hides the live body, and spawns the physics ragdoll and top-down death camera.
     */
    private void StartDeathSequence()
    {
        if (_isDying) return;
        Craftory.UI.UiMenuStack.CloseAll();
        _isDying = true;
        _deathCamTimer = 2.8f;
        _isSliding = false;
        _isCrouching = false;
        _isWallRunning = false;
        _isGrappling = false;
        _isLaserSurfing = false;
        if (_grappleCableMesh != null) _grappleCableMesh.Visible = false;
        Velocity = Vector3.Zero;
        _visualBody.Visible = false;

        SpawnPlayerRagdoll();
        SpawnDeathCamera();
    }

    /*
     * Spawns a centered multi-body articulated ragdoll (torso + head + arms + legs joined
     * with PinJoint3Ds) carrying the player's Cat Engineer visual appearance and flings it
     * backward/upward with spin for the 2.8s death sequence.
     */
    private void SpawnPlayerRagdoll()
    {
        if (_playerRagdoll != null && IsInstanceValid(_playerRagdoll)) _playerRagdoll.QueueFree();
        Node? parent = GetParent();
        if (parent == null) return;

        Vector3 torsoWorldPos = GlobalPosition + Vector3.Up * 0.85f;
        Basis basis = GlobalBasis;

        _playerRagdoll = new RigidBody3D
        {
            Name = "PlayerRagdoll",
            Mass = 36.0f,
            LinearDamp = 0.25f,
            AngularDamp = 0.45f,
            CollisionLayer = 0,
            CollisionMask = 1
        };
        _playerRagdoll.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.46f, 0.62f, 0.34f) }
        });

        Node3D fullModel = PlayerModelFactory.BuildPlayerModel(EquippedTool, CharacterMaterial, Appearance);
        fullModel.Position = new Vector3(0.0f, -0.82f, 0.0f);
        _playerRagdoll.AddChild(fullModel);

        parent.AddChild(_playerRagdoll);
        _playerRagdoll.GlobalPosition = torsoWorldPos;
        _playerRagdoll.GlobalBasis = basis;

        // Add articulated head and limb physics bodies joined by PinJoint3Ds so the ragdoll bends cleanly.
        Node3D? modelRoot = fullModel.GetNodeOrNull<Node3D>("PlayerModelRoot");
        Node3D? torsoPivot = modelRoot?.GetNodeOrNull<Node3D>("TorsoPivot");
        if (modelRoot != null && torsoPivot != null)
        {
            AttachRagdollLimb(parent, _playerRagdoll, torsoPivot.GetNodeOrNull<Node3D>("HeadPivot"),
                new Vector3(0.0f, 0.26f, 0.0f), new SphereShape3D { Radius = 0.26f }, 8.0f,
                torsoWorldPos + basis * new Vector3(0.0f, 0.52f, 0.0f), basis);
            AttachRagdollLimb(parent, _playerRagdoll, torsoPivot.GetNodeOrNull<Node3D>("LeftArmPivot"),
                new Vector3(0.0f, -0.20f, 0.0f), new CapsuleShape3D { Radius = 0.08f, Height = 0.38f }, 4.0f,
                torsoWorldPos + basis * new Vector3(-0.30f, 0.14f, 0.0f), basis);
            AttachRagdollLimb(parent, _playerRagdoll, torsoPivot.GetNodeOrNull<Node3D>("RightArmPivot"),
                new Vector3(0.0f, -0.20f, 0.0f), new CapsuleShape3D { Radius = 0.08f, Height = 0.38f }, 4.0f,
                torsoWorldPos + basis * new Vector3(0.30f, 0.14f, 0.0f), basis);
            AttachRagdollLimb(parent, _playerRagdoll, modelRoot.GetNodeOrNull<Node3D>("LeftLegPivot"),
                new Vector3(0.0f, -0.25f, 0.0f), new CapsuleShape3D { Radius = 0.09f, Height = 0.46f }, 6.0f,
                torsoWorldPos + basis * new Vector3(-0.12f, -0.50f, 0.0f), basis);
            AttachRagdollLimb(parent, _playerRagdoll, modelRoot.GetNodeOrNull<Node3D>("RightLegPivot"),
                new Vector3(0.0f, -0.25f, 0.0f), new CapsuleShape3D { Radius = 0.09f, Height = 0.46f }, 6.0f,
                torsoWorldPos + basis * new Vector3(0.12f, -0.50f, 0.0f), basis);
        }

        // Fling the ragdoll slightly backward (-Z) and upward with tumble torque.
        Vector3 fling = -Transform.Basis.Z * 3.5f + Vector3.Up * 3.2f;
        _playerRagdoll.LinearVelocity = fling;
        _playerRagdoll.AngularVelocity = new Vector3(4.5f, 2.8f, -5.2f);
    }

    /*
     * Detaches a visual limb pivot onto its own RigidBody3D and links it to the torso with a PinJoint3D.
     * The limb automatically cleans itself up when the parent torso ragdoll exits the tree.
     */
    private static void AttachRagdollLimb(
        Node parent,
        RigidBody3D torso,
        Node3D? pivot,
        Vector3 shapeOffset,
        Shape3D shape,
        float mass,
        Vector3 worldPos,
        Basis worldBasis)
    {
        if (pivot == null) return;
        Vector3 jointWorldPos = pivot.GlobalPosition;
        var limb = new RigidBody3D
        {
            Mass = mass,
            LinearDamp = 0.30f,
            AngularDamp = 0.65f,
            CollisionLayer = 0,
            CollisionMask = 1
        };
        limb.AddChild(new CollisionShape3D { Position = shapeOffset, Shape = shape });
        parent.AddChild(limb);
        limb.GlobalPosition = jointWorldPos;
        limb.GlobalBasis = worldBasis;
        pivot.Reparent(limb, keepGlobalTransform: false);
        pivot.Position = Vector3.Zero;
        pivot.Rotation = Vector3.Zero;

        var joint = new PinJoint3D
        {
            NodeA = torso.GetPath(),
            NodeB = limb.GetPath()
        };
        parent.AddChild(joint);
        joint.GlobalPosition = jointWorldPos;

        torso.TreeExiting += () =>
        {
            if (IsInstanceValid(joint)) joint.QueueFree();
            if (IsInstanceValid(limb)) limb.QueueFree();
        };
    }

    /*
     * Creates and activates an elevated top-down Camera3D looking down at the player ragdoll.
     */
    private void SpawnDeathCamera()
    {
        if (_deathCamera != null && IsInstanceValid(_deathCamera)) _deathCamera.QueueFree();
        _deathCamera = new Camera3D
        {
            Name = "DeathTopDownCamera",
            Fov = 62.0f,
            Near = 0.1f,
            Far = 450.0f
        };
        GetParent()?.AddChild(_deathCamera);
        Vector3 focus = _playerRagdoll != null ? _playerRagdoll.GlobalPosition : GlobalPosition;
        _deathCamera.GlobalPosition = focus + new Vector3(0.0f, 13.5f, 2.2f);
        _deathCamera.LookAt(focus, Vector3.Up);
        _deathCamera.Current = true;
    }

    /*
     * Advances the 2.8s death camera pan/zoom; once expired, frees ragdoll and death camera,
     * restores the main camera, and triggers a chunk-synchronized cloud-drop respawn.
     */
    private void ProcessDeathCam(float dt)
    {
        _deathCamTimer -= dt;
        if (_deathCamera != null && IsInstanceValid(_deathCamera))
        {
            Vector3 focus = _playerRagdoll != null && IsInstanceValid(_playerRagdoll)
                ? _playerRagdoll.GlobalPosition
                : GlobalPosition;
            Vector3 targetCam = focus + new Vector3(0.0f, 13.5f + (2.8f - _deathCamTimer) * 1.4f, 2.2f);
            _deathCamera.GlobalPosition = _deathCamera.GlobalPosition.Lerp(targetCam, Mathf.Clamp(dt * 5.0f, 0.0f, 1.0f));
            _deathCamera.LookAt(focus, Vector3.Up);
        }

        if (_deathCamTimer <= 0.0f)
        {
            _isDying = false;
            if (_playerRagdoll != null && IsInstanceValid(_playerRagdoll)) _playerRagdoll.QueueFree();
            _playerRagdoll = null;
            if (_deathCamera != null && IsInstanceValid(_deathCamera)) _deathCamera.QueueFree();
            _deathCamera = null;
            _camera.Current = true;
            UpdateBodyVisibility();
            BeginCloudDrop(waitForChunks: true);
        }
    }

    /*
     * Lazily constructs the procedural cloud dome mesh and shader material used to mask
     * chunk streaming while holding or dropping the player from altitude.
     */
    private void EnsureCloudDropVeil()
    {
        if (_cloudDropVeil != null && IsInstanceValid(_cloudDropVeil)) return;

        _cloudDropVeilMat = CloudLayerFactory.CreateMaterial(
            new Color(0.88f, 0.91f, 0.90f),
            new Color(0.68f, 0.73f, 0.75f),
            0.96f,
            155.0f,
            240.0f,
            0.012f);

        _cloudDropVeil = new MeshInstance3D
        {
            Name = "CloudDropVeil",
            Mesh = CloudLayerFactory.BuildDomeMesh(240.0f, 0.0f, 8.0f, 8, 24, 7331, 0.0f),
            MaterialOverride = _cloudDropVeilMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        GetParent()?.CallDeferred(Node.MethodName.AddChild, _cloudDropVeil);
    }

    /*
     * Safely positions _cloudDropVeil using GlobalPosition once in-tree, or local Position beforehand.
     */
    private void SetCloudDropVeilPosition(Vector3 pos)
    {
        if (_cloudDropVeil == null) return;
        if (_cloudDropVeil.IsInsideTree())
            _cloudDropVeil.GlobalPosition = pos;
        else
            _cloudDropVeil.Position = pos;
    }

    /*
     * Reuses a cached PhysicsRayQueryParameters3D excluding the player's own RID to avoid per-frame allocations.
     */
    private PhysicsRayQueryParameters3D PrepareSelfRay(Vector3 from, Vector3 to)
    {
        _selfExclude ??= new Godot.Collections.Array<Rid> { GetRid() };
        _selfRayQuery ??= new PhysicsRayQueryParameters3D { Exclude = _selfExclude };
        _selfRayQuery.From = from;
        _selfRayQuery.To = to;
        return _selfRayQuery;
    }

    /*
     * Lazily resolves and caches the sibling HazardNodeSpawner for combat hit routing.
     */
    private HazardNodeSpawner? GetHazardSpawner()
    {
        if (_hazardSpawner == null || !IsInstanceValid(_hazardSpawner))
            _hazardSpawner = GetNodeOrNull<HazardNodeSpawner>("../HazardNodeSpawner");
        return _hazardSpawner;
    }

    /*
     * Lazily resolves and caches the sibling FactoryVisualManager for wildlife and laser-beam queries.
     */
    private FactoryVisualManager? GetFactoryVisuals()
    {
        if (_factoryVisuals == null || !IsInstanceValid(_factoryVisuals))
            _factoryVisuals = GetNodeOrNull<FactoryVisualManager>("../FactoryVisualManager");
        return _factoryVisuals;
    }

    /*
     * Starts a high-altitude respawn drop (y=108) above _spawnPosition, resets FSM/stamina/hazards,
     * optionally hides chunks during burst-load, and emits PlayerRespawned after initial spawn.
     */
    private void BeginCloudDrop(bool waitForChunks)
    {
        if (_hasInitialSpawned)
        {
            Craftory.UI.UiMenuStack.CloseAll();
        }
        if (waitForChunks)
        {
            _terrain?.BeginBurstLoad();
            _terrain?.SetChunksVisible(false);
        }
        _terrain?.EnsureStreamingAround(_spawnPosition.X, _spawnPosition.Z);
        EnsureCloudDropVeil();

        _isCloudDropping = true;
        _cloudDropWaitingChunks = waitForChunks;
        _cloudDropMinWait = waitForChunks ? 0.55f : 0.08f;
        _cloudDropTime = 0.0f;

        GlobalPosition = new Vector3(_spawnPosition.X, 108.0f, _spawnPosition.Z);
        Velocity = new Vector3(0.0f, -22.0f, 0.0f);
        Stamina = MaxStamina;
        _biomeHazardExposure = 0.0f;
        _biomeHazardDamageTimer = 0.0f;
        ActiveBiomeHazard = TerrainBiome.Plains;
        _isSliding = false;
        _isCrouching = false;
        _isWallRunning = false;
        _isGrappling = false;
        _isLaserSurfing = false;
        if (_grappleCableMesh != null) _grappleCableMesh.Visible = false;
        _fsm.Reset();
        _jumpsRemaining = MaxJumps;

        if (_cloudDropVeil != null && _cloudDropVeilMat != null)
        {
            _cloudDropVeil.Visible = true;
            SetCloudDropVeilPosition(new Vector3(_spawnPosition.X, 66.0f, _spawnPosition.Z));
            _cloudDropVeilMat.SetShaderParameter("coverage", 1.0f);
        }

        if (_hasInitialSpawned)
        {
            PlayerRespawned?.Invoke();
        }
    }

    /*
     * Updates the atmospheric cloud-drop descent: hovers above the cloud veil until spawn chunks
     * are ready, then decelerates smoothly toward ground height and fades the veil shader coverage.
     */
    private void ProcessCloudDrop(float dt)
    {
        _cloudDropTime += dt;
        if (_cloudDropMinWait > 0.0f) _cloudDropMinWait -= dt;

        bool chunksReady = _terrain == null || _terrain.AreChunksReadyAround(_spawnPosition.X, _spawnPosition.Z, 1);
        if (_cloudDropWaitingChunks && (!chunksReady || _cloudDropMinWait > 0.0f))
        {
            float hoverY = 104.0f + Mathf.Sin(_cloudDropTime * 2.4f) * 3.5f;
            GlobalPosition = new Vector3(_spawnPosition.X, hoverY, _spawnPosition.Z);
            Velocity = new Vector3(0.0f, -18.0f, 0.0f);
            if (_cloudDropVeil != null && _cloudDropVeilMat != null)
            {
                _cloudDropVeil.Visible = true;
                SetCloudDropVeilPosition(new Vector3(_spawnPosition.X, hoverY - 14.0f, _spawnPosition.Z));
                _cloudDropVeilMat.SetShaderParameter("coverage", 1.0f);
            }
            return;
        }

        if (_cloudDropWaitingChunks)
        {
            _cloudDropWaitingChunks = false;
            _terrain?.SetChunksVisible(true);
            _terrain?.EndBurstLoad();
        }

        // Decelerate from terminal fall (-44 m/s) down to a gentle landing speed below 22m altitude.
        float groundY = _terrain != null ? _terrain.SampleHeightAtWorld(_spawnPosition.X, _spawnPosition.Z) : _spawnPosition.Y - 1.8f;
        float heightAbove = GlobalPosition.Y - (groundY + 0.1f);
        float targetFallSpeed = heightAbove > 22.0f
            ? -44.0f
            : -Mathf.Lerp(6.0f, 38.0f, Mathf.Clamp(heightAbove / 22.0f, 0.0f, 1.0f));

        Vector3 vel = Velocity;
        vel.X = Mathf.Lerp(vel.X, 0.0f, Mathf.Clamp(dt * 4.0f, 0.0f, 1.0f));
        vel.Z = Mathf.Lerp(vel.Z, 0.0f, Mathf.Clamp(dt * 4.0f, 0.0f, 1.0f));
        vel.Y = Mathf.Lerp(vel.Y, targetFallSpeed, Mathf.Clamp(dt * 5.0f, 0.0f, 1.0f));
        Velocity = vel;
        MoveAndSlide();

        if (_cloudDropVeil != null && _cloudDropVeilMat != null)
        {
            float veilY = 66.0f;
            SetCloudDropVeilPosition(new Vector3(_spawnPosition.X, veilY, _spawnPosition.Z));
            float cov = Mathf.Clamp((GlobalPosition.Y - 46.0f) / 26.0f, 0.0f, 1.0f);
            _cloudDropVeilMat.SetShaderParameter("coverage", cov);
            _cloudDropVeil.Visible = cov > 0.02f;
        }

        if (IsOnFloor() || GlobalPosition.Y <= groundY + 0.65f)
        {
            _isCloudDropping = false;
            GlobalPosition = new Vector3(GlobalPosition.X, Mathf.Max(GlobalPosition.Y, groundY + 0.25f), GlobalPosition.Z);
            Velocity = Vector3.Zero;
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = false;
            _footsteps.PlayStep(SampleCurrentBiome(), isLanding: true);
        }
    }

    /*
     * Triggers a full respawn drop with chunk burst-loading (e.g. after falling below FallRespawnY).
     */
    private void Respawn()
    {
        BeginCloudDrop(waitForChunks: true);
    }

    /*
     * Applies damage through PlayerFsm; triggers camera shake, hit SFX, and PlayerDamaged on hit,
     * or emits AttackDodged when avoided by roll i-frames. Called by hazards, wildlife, and biomes.
     */
    public bool TakeDamage(float amount)
    {
        bool applied = _fsm.TryApplyDamage(amount);
        if (applied)
        {
            _shakeTimer = _shakeDuration;
            _footsteps.PlayDamageHit();
            PlayerDamaged?.Invoke(amount);
        }
        else if (_fsm.IsInvulnerable && _fsm.IsRolling)
        {
            AttackDodged?.Invoke();
        }
        return applied;
    }

}
