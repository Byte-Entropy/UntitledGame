using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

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
    private float _shakeDuration = 0.24f;
    private float _shakeMagnitude = 0.14f;

    private bool _isDying;
    private float _deathCamTimer;
    private Camera3D? _deathCamera;
    private RigidBody3D? _playerRagdoll;
    private bool _heldByLoadingScreen;
    private bool _isCloudDropping;
    private bool _cloudDropWaitingChunks;
    private float _cloudDropMinWait;
    private float _cloudDropTime;
    private MeshInstance3D? _cloudDropVeil;
    private StandardMaterial3D? _cloudDropVeilMat;

    public bool IsDying => _isDying;
    public bool IsCloudDropping => _isCloudDropping;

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
            GlobalPosition = new Vector3(_spawnPosition.X, 112.0f, _spawnPosition.Z);
            Velocity = Vector3.Zero;
            EnsureCloudDropVeil();
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = true;
        }
        else
        {
            BeginCloudDrop(waitForChunks: false);
        }
        _hasInitialSpawned = true;
    }

    public void SetHeldByLoadingScreen(bool held)
    {
        _heldByLoadingScreen = held;
        if (held)
        {
            EnsureCloudDropVeil();
            GlobalPosition = new Vector3(_spawnPosition.X, 112.0f, _spawnPosition.Z);
            Velocity = Vector3.Zero;
            if (_cloudDropVeil != null) _cloudDropVeil.Visible = true;
        }
    }

    public void ReleaseFromLoadingIntoCloudDrop()
    {
        _heldByLoadingScreen = false;
        if (_terrain?.Generator != null)
        {
            float cy = _terrain.SampleHeightAtWorld(_spawnPosition.X, _spawnPosition.Z);
            _spawnPosition = new Vector3(_spawnPosition.X, cy + 1.8f, _spawnPosition.Z);
        }
        BeginCloudDrop(waitForChunks: false);
    }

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

    private void SpawnPlayerRagdoll()
    {
        if (_playerRagdoll != null && IsInstanceValid(_playerRagdoll)) _playerRagdoll.QueueFree();

        _playerRagdoll = new RigidBody3D
        {
            Name = "PlayerRagdoll",
            Mass = 65.0f,
            LinearDamp = 0.22f,
            AngularDamp = 0.45f,
            CollisionLayer = 0,
            CollisionMask = 1,
            GlobalPosition = GlobalPosition + Vector3.Up * 0.9f,
            GlobalBasis = GlobalBasis
        };

        _playerRagdoll.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.36f, Height = 1.6f }
        });

        Node3D model = PlayerModelFactory.BuildPlayerModel(EquippedTool, CharacterMaterial);
        model.Position = new Vector3(0.0f, -0.85f, 0.0f);
        _playerRagdoll.AddChild(model);

        GetParent()?.AddChild(_playerRagdoll);

        Vector3 fling = -Transform.Basis.Z * 3.5f + Vector3.Up * 3.2f;
        _playerRagdoll.LinearVelocity = fling;
        _playerRagdoll.AngularVelocity = new Vector3(5.5f, 3.2f, -6.4f);
    }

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

    private void EnsureCloudDropVeil()
    {
        if (_cloudDropVeil != null && IsInstanceValid(_cloudDropVeil)) return;

        var st = Craftory.Rendering.Structures.MeshBuilderUtil.BeginFlatMesh();
        const int rings = 5;
        const int segs = 16;
        const float maxR = 240.0f;
        var rng = new Random(7331);
        var pts = new Vector3[rings + 1, segs];
        for (int r = 0; r <= rings; r++)
        {
            float frac = r / (float)rings;
            float rad = frac * maxR;
            for (int s = 0; s < segs; s++)
            {
                float a = (s / (float)segs) * Mathf.Tau;
                float bump = (float)(rng.NextDouble() * 5.5 - 2.75) * (0.35f + frac);
                pts[r, s] = new Vector3(Mathf.Cos(a) * rad, bump, Mathf.Sin(a) * rad);
            }
        }

        Color cA = new(0.84f, 0.87f, 0.86f);
        Color cB = new(0.75f, 0.79f, 0.79f);
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int sn = (s + 1) % segs;
                Color col = (r + s) % 2 == 0 ? cA : cB;
                st.SetColor(col);
                st.AddVertex(pts[r, s]);
                st.AddVertex(pts[r + 1, s]);
                st.AddVertex(pts[r + 1, sn]);
                st.AddVertex(pts[r, s]);
                st.AddVertex(pts[r + 1, sn]);
                st.AddVertex(pts[r, sn]);
            }
        }
        st.GenerateNormals();

        _cloudDropVeilMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.88f, 0.87f, 0.98f),
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        _cloudDropVeil = new MeshInstance3D
        {
            Name = "CloudDropVeil",
            Mesh = st.Commit(),
            MaterialOverride = _cloudDropVeilMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        GetParent()?.AddChild(_cloudDropVeil);
    }

    private void BeginCloudDrop(bool waitForChunks)
    {
        if (_hasInitialSpawned)
        {
            Craftory.UI.UiMenuStack.CloseAll();
        }
        _terrain?.EnsureStreamingAround(_spawnPosition.X, _spawnPosition.Z);
        EnsureCloudDropVeil();

        _isCloudDropping = true;
        _cloudDropWaitingChunks = waitForChunks;
        _cloudDropMinWait = waitForChunks ? 0.65f : 0.10f;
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
            _cloudDropVeil.GlobalPosition = new Vector3(_spawnPosition.X, 66.0f, _spawnPosition.Z);
            _cloudDropVeilMat.AlbedoColor = new Color(0.85f, 0.88f, 0.87f, 0.98f);
        }

        if (_hasInitialSpawned)
        {
            PlayerRespawned?.Invoke();
        }
    }

    private void ProcessCloudDrop(float dt)
    {
        _cloudDropTime += dt;
        if (_cloudDropMinWait > 0.0f) _cloudDropMinWait -= dt;

        bool chunksReady = _terrain == null || _terrain.AreChunksReadyAround(_spawnPosition.X, _spawnPosition.Z, 2);
        if (_cloudDropWaitingChunks && (!chunksReady || _cloudDropMinWait > 0.0f))
        {
            float hoverY = 104.0f + Mathf.Sin(_cloudDropTime * 2.4f) * 3.5f;
            GlobalPosition = new Vector3(_spawnPosition.X, hoverY, _spawnPosition.Z);
            Velocity = new Vector3(0.0f, -18.0f, 0.0f);
            if (_cloudDropVeil != null && _cloudDropVeilMat != null)
            {
                _cloudDropVeil.Visible = true;
                _cloudDropVeil.GlobalPosition = new Vector3(_spawnPosition.X, hoverY - 14.0f, _spawnPosition.Z);
                _cloudDropVeil.RotateY(dt * 0.25f);
                _cloudDropVeilMat.AlbedoColor = new Color(0.86f, 0.89f, 0.88f, 0.98f);
            }
            return;
        }

        _cloudDropWaitingChunks = false;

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
            _cloudDropVeil.GlobalPosition = new Vector3(_spawnPosition.X, veilY, _spawnPosition.Z);
            float alpha = Mathf.Clamp((GlobalPosition.Y - 46.0f) / 26.0f, 0.0f, 0.96f);
            _cloudDropVeilMat.AlbedoColor = new Color(0.86f, 0.89f, 0.88f, alpha);
            _cloudDropVeil.Visible = alpha > 0.02f;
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

    private void Respawn()
    {
        BeginCloudDrop(waitForChunks: true);
    }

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

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (KeybindConfig.Matches(key, GameAction.TogglePov))
            {
                _isThirdPerson = !_isThirdPerson;
                UpdateBodyVisibility();
            }
            else if (KeybindConfig.Matches(key, GameAction.Noclip))
            {
                ToggleNoclip();
            }
            else if (KeybindConfig.Matches(key, GameAction.Jump))
            {
                _jumpQueued = true;
            }
            else if (KeybindConfig.Matches(key, GameAction.SprintRoll))
            {
                if (_elapsedTime - _lastShiftTapTime <= RollDoubleTapWindow)
                {
                    TryStartRoll();
                    _lastShiftTapTime = -10.0f;
                }
                else
                {
                    _lastShiftTapTime = _elapsedTime;
                }
            }
            else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key6)
            {
                SelectHotbarSlot((int)(key.Keycode - Key.Key1));
            }
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                bool building = bc != null && (bc.IsBuildModeActive || bc.IsDismantleMode);
                if (mb.Pressed && !building && !Craftory.UI.UiMenuStack.IsAnyMenuOpen && Input.MouseMode == Input.MouseModeEnum.Captured)
                {
                    TryStartGrappleOrLaserSurf();
                }
                else if (!mb.Pressed && _isGrappling)
                {
                    StopGrapple(launch: false);
                }
            }
            if (!mb.Pressed) return;
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (!Craftory.UI.UiMenuStack.IsAnyMenuOpen && Input.MouseMode != Input.MouseModeEnum.Captured)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
                else if (HoveredBeltLeverId > 0)
                {
                    BeltLeverPulled?.Invoke(HoveredBeltLeverId);
                }
                else
                {
                    TryMineHoveredDeposit();
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                if (bc != null && bc.IsBuildModeActive) return;

                if (_isThirdPerson)
                {
                    if (ThirdPersonDistance <= MinThirdPersonDistance + 0.05f)
                    {
                        _isThirdPerson = false;
                        UpdateBodyVisibility();
                    }
                    else
                    {
                        ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance - 0.65f, MinThirdPersonDistance, MaxThirdPersonDistance);
                    }
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                if (bc != null && bc.IsBuildModeActive) return;
                if (!_isThirdPerson)
                {
                    _isThirdPerson = true;
                    ThirdPersonDistance = MinThirdPersonDistance;
                    UpdateBodyVisibility();
                }
                else
                {
                    ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance + 0.65f, MinThirdPersonDistance, MaxThirdPersonDistance);
                }
            }
        }
        else if (@event is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-mm.Relative.X * MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, Mathf.DegToRad(-82.0f), Mathf.DegToRad(82.0f));
            _headPivot.Rotation = new Vector3(_pitch, 0.0f, 0.0f);
        }
    }

    private void TryStartRoll()
    {
        if (_isNoclip || !IsOnFloor() || Stamina < RollStaminaCost) return;
        if (!_fsm.TryStartRoll()) return;

        Vector3 wishDir = GetWishDirection();
        _rollDir = wishDir.LengthSquared() > 0.001f ? wishDir : -Transform.Basis.Z;
        _rollDir.Y = 0.0f;
        _rollDir = _rollDir.Normalized();

        _isSliding = false;
        _isCrouching = false;
        ConsumeStamina(RollStaminaCost);
        _footsteps.PlayDoubleJump();

        if (HasSuitUpgrade("RefractionBlink"))
        {
            PerformRefractionBlink(_rollDir);
        }
    }

    private void ToggleNoclip()
    {
        _isNoclip = !_isNoclip;
        _collider.Disabled = _isNoclip;
        _isSliding = false;
        _isCrouching = false;
        Velocity = Vector3.Zero;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _elapsedTime += dt;

        if (_heldByLoadingScreen)
        {
            Velocity = Vector3.Zero;
            return;
        }

        if (_isDying)
        {
            ProcessDeathCam(dt);
            return;
        }

        if (_isCloudDropping)
        {
            ProcessCloudDrop(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_isNoclip)
        {
            ProcessNoclip(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_steamBoostCooldown > 0.0f) _steamBoostCooldown -= dt;
        if (_portalCooldown > 0.0f) _portalCooldown -= dt;
        if (_mineAttackCooldown > 0.0f) _mineAttackCooldown -= dt;

        if (_isLaserSurfing)
        {
            ProcessLaserSurf(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_isGrappling)
        {
            ProcessGrapple(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        Vector3 vel = Velocity;
        bool onFloor = IsOnFloor();
        float waterLevel = _terrain?.Generator?.WaterLevel ?? InfiniteWorldGenerator.DefaultWaterLevel;
        IsInWater = GlobalPosition.Y < waterLevel - 0.15f;

        if (IsInWater)
        {
            float targetFloatY = waterLevel - 0.55f;
            float depthError = targetFloatY - GlobalPosition.Y;
            vel.Y = Mathf.Lerp(vel.Y, Mathf.Clamp(depthError * 6.0f, -4.0f, 5.5f), Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            _jumpsRemaining = MaxJumps;
            _isSliding = false;
        }
        else if (onFloor)
        {
            _jumpsRemaining = MaxJumps;
        }
        else
        {
            vel.Y -= Gravity * dt;
        }

        Vector3 wishDir = GetWishDirection();
        bool crouchHeld = KeybindConfig.IsActionPressed(GameAction.CrouchSlide);
        bool sprinting = KeybindConfig.IsActionPressed(GameAction.SprintRoll) && !crouchHeld && wishDir.LengthSquared() > 0.001f;

        Vector3 horizVel = new(vel.X - _lastBeltPush.X, 0.0f, vel.Z - _lastBeltPush.Z);
        float horizSpeed = horizVel.Length();

        if (_fsm.IsRolling)
        {
            float rollRemaining = 1.0f - _fsm.RollProgress;
            float speed = Mathf.Lerp(WalkSpeed, RollSpeed, rollRemaining);
            horizVel = _rollDir * speed;
            _jumpQueued = false;
        }
        else
        {
            if (crouchHeld && onFloor)
            {
                if (!_isSliding && !_isCrouching)
                {
                    if (horizSpeed >= SlideMinSpeed)
                    {
                        _isSliding = true;
                        Vector3 boostDir = horizSpeed > 0.1f ? horizVel.Normalized() : -Transform.Basis.Z;
                        horizVel = boostDir * Mathf.Min(horizSpeed * SlideInitialBoost, MaxSlideSpeed);
                    }
                    else
                    {
                        _isCrouching = true;
                    }
                }
            }
            else
            {
                _isSliding = false;
                _isCrouching = false;
            }

            if (_isSliding && onFloor)
            {
                Vector3 floorNormal = GetFloorNormal();
                Vector3 slopeHoriz = new(floorNormal.X, 0.0f, floorNormal.Z);
                float slopeMag = slopeHoriz.Length();

                if (slopeMag > 0.14f)
                {
                    horizVel += slopeHoriz * SlideDownslopeAccel * dt;
                }

                if (wishDir.LengthSquared() > 0.001f)
                {
                    horizVel += wishDir * SlideSteerStrength * dt;
                }

                bool magBeltSurf = HasSuitUpgrade("MagBoots") && _lastBeltPush.LengthSquared() > 0.01f;
                float currentSpeed = horizVel.Length();
                if (currentSpeed > 0.01f && !magBeltSurf)
                {
                    float drop = SlideFriction * dt;
                    float newSpeed = Mathf.Max(0.0f, currentSpeed - drop);
                    horizVel = horizVel.Normalized() * Mathf.Min(newSpeed, MaxSlideSpeed);
                }
                else if (magBeltSurf)
                {
                    horizVel += _lastBeltPush.Normalized() * 14.0f * dt;
                    if (horizVel.Length() > MaxSlideSpeed * 1.25f) horizVel = horizVel.Normalized() * (MaxSlideSpeed * 1.25f);
                }

                float downhillDot = horizVel.LengthSquared() > 0.01f && slopeMag > 0.01f
                    ? horizVel.Normalized().Dot(slopeHoriz)
                    : 0.0f;

                if (horizVel.Length() <= SlideStopSpeed && downhillDot < 0.16f)
                {
                    _isSliding = false;
                    _isCrouching = true;
                }
            }
            else if (IsInWater)
            {
                Vector3 targetHoriz = wishDir * (WalkSpeed * 0.65f);
                horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(5.0f * dt, 0.0f, 1.0f));
            }
            else if (onFloor)
            {
                float targetSpeed = _isCrouching ? CrouchSpeed : (sprinting ? SprintSpeed : WalkSpeed);

                Vector3 floorNormal = GetFloorNormal();
                Vector3 slopeHoriz = new(floorNormal.X, 0.0f, floorNormal.Z);
                float downslopeAlign = wishDir.LengthSquared() > 0.001f ? Mathf.Max(0.0f, wishDir.Dot(slopeHoriz)) : 0.0f;
                targetSpeed += downslopeAlign * RunDownslopeBoost;

                Vector3 targetHoriz = wishDir * targetSpeed;
                horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(Acceleration * dt, 0.0f, 1.0f));
            }
            else
            {
                if (wishDir.LengthSquared() > 0.001f)
                {
                    float airTargetSpeed = Mathf.Max(horizSpeed, sprinting ? SprintSpeed : WalkSpeed);
                    Vector3 targetHoriz = wishDir * airTargetSpeed;
                    horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(AirControl * dt, 0.0f, 1.0f));
                }
            }

            UpdateWallRun(dt, onFloor, wishDir, ref vel, ref horizVel);

            if (_jumpQueued)
            {
                _jumpQueued = false;
                if (_isWallRunning)
                {
                    horizVel += _wallRunNormal * 8.5f;
                    vel.Y = JumpVelocity * 1.08f;
                    _isWallRunning = false;
                    _jumpsRemaining = Mathf.Max(1, MaxJumps - 1);
                    _footsteps.PlayDoubleJump();
                }
                else if (IsInWater)
                {
                    vel.Y = JumpVelocity * 0.85f;
                }
                else if (onFloor)
                {
                    if (_isSliding)
                    {
                        float boosted = Mathf.Min(Mathf.Max(horizVel.Length(), WalkSpeed) * SlideJumpBoost, MaxSlideSpeed);
                        Vector3 jumpDir = horizVel.LengthSquared() > 0.01f ? horizVel.Normalized() : -Transform.Basis.Z;
                        horizVel = jumpDir * boosted;
                        _isSliding = false;
                        _isCrouching = false;
                    }
                    vel.Y = JumpVelocity;
                    _jumpsRemaining = Mathf.Max(0, MaxJumps - 1);
                }
                else if (_jumpsRemaining > 0)
                {
                    vel.Y = DoubleJumpVelocity;
                    _jumpsRemaining--;
                    _footsteps.PlayDoubleJump();
                }
            }
        }

        Vector3 beltPush = GetFloorBeltPush();
        _lastBeltPush = beltPush;
        vel.X = horizVel.X + beltPush.X;
        vel.Z = horizVel.Z + beltPush.Z;

        UpdateStaminaRegen(dt, _fsm.IsRolling);

        Velocity = vel;
        MoveWithStepUp(dt, onFloor);

        CheckSteamVentBoost();
        CheckPortalGateTransfer();

        _fsm.StepTick(IsOnFloor(), horizVel.LengthSquared() > 0.15f, _isSliding);

        UpdateFootsteps(dt, sprinting);
        UpdateOceanFogHazard();
        UpdateBiomeHazard(dt);
        UpdateTelemetry(dt);

        if (GlobalPosition.Y < FallRespawnY)
        {
            Respawn();
        }

        UpdateCameraAndPosture(dt);
    }

    private void MoveWithStepUp(float dt, bool wasOnFloor)
    {
        Vector3 horizMotion = new(Velocity.X * dt, 0.0f, Velocity.Z * dt);
        bool onBelt = _lastBeltPush.LengthSquared() > 0.01f;
        bool tryStep = !onBelt && !_isSliding && wasOnFloor && Velocity.Y <= 0.1f && horizMotion.LengthSquared() > 0.00001f;

        if (!tryStep)
        {
            MoveAndSlide();
            EnforceSlideAntiClip();
            return;
        }

        var collision = new KinematicCollision3D();
        bool hitHoriz = TestMove(GlobalTransform, horizMotion, collision);

        if (hitHoriz && Mathf.Abs(collision.GetNormal().Y) < 0.5f)
        {
            Transform3D upXform = GlobalTransform;
            upXform.Origin.Y += MaxStepHeight;

            if (!TestMove(GlobalTransform, Vector3.Up * MaxStepHeight) && !TestMove(upXform, horizMotion))
            {
                GlobalPosition = upXform.Origin + horizMotion;
                var downCol = new KinematicCollision3D();
                if (TestMove(GlobalTransform, Vector3.Down * (MaxStepHeight + 0.15f), downCol))
                {
                    GlobalPosition += downCol.GetTravel();
                }
                return;
            }
        }

        MoveAndSlide();
        EnforceSlideAntiClip();
    }

    private void EnforceSlideAntiClip()
    {
        if (_isSliding)
        {
            int count = GetSlideCollisionCount();
            for (int i = 0; i < count; i++)
            {
                KinematicCollision3D col = GetSlideCollision(i);
                Vector3 n = col.GetNormal();
                bool wedged = n.Y < -0.25f || (Mathf.Abs(n.Y) < 0.45f && col.GetCollider() is Node cn && cn.HasMeta("structure_id"));
                if (wedged)
                {
                    _isSliding = false;
                    _isCrouching = true;
                    Velocity = new Vector3(Velocity.X * 0.15f, Mathf.Max(0.0f, Velocity.Y), Velocity.Z * 0.15f);
                    break;
                }
            }
        }

        if (!_isNoclip && _terrain != null)
        {
            float groundY = _terrain.SampleHeightAtWorld(GlobalPosition.X, GlobalPosition.Z);
            if (GlobalPosition.Y < groundY - 0.12f)
            {
                GlobalPosition = new Vector3(GlobalPosition.X, groundY + 0.05f, GlobalPosition.Z);
                if (Velocity.Y < 0.0f) Velocity = new Vector3(Velocity.X, 0.0f, Velocity.Z);
            }
        }
    }

    private Vector3 GetFloorBeltPush()
    {
        Vector3 origin = GlobalPosition + Vector3.Up * 0.25f;
        Vector3 end = GlobalPosition + Vector3.Down * 0.55f;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node node)
        {
            if (node.HasMeta("belt_spline_id") && _simRunner != null)
            {
                int beltId = node.GetMeta("belt_spline_id").AsInt32();
                if (_simRunner.World.SplineBelts.TryGetValue(beltId, out SplineBelt? belt))
                {
                    Vector3 tan = SampleNearestSplineTangent(belt.Spline, GlobalPosition);
                    return tan * BeltCarrySpeed;
                }
            }
            if (node.HasMeta("belt_dir"))
            {
                return node.GetMeta("belt_dir").AsVector3() * BeltCarrySpeed;
            }
        }

        return Vector3.Zero;
    }

    private static Vector3 SampleNearestSplineTangent(CubicHermiteSpline spline, Vector3 worldPos)
    {
        const int checks = 20;
        float bestDistSq = float.MaxValue;
        SplineSample best = spline.EvaluateAtT(0.5f);

        for (int i = 0; i <= checks; i++)
        {
            SplineSample s = spline.EvaluateAtT(i / (float)checks);
            float dx = s.X - worldPos.X;
            float dz = s.Z - worldPos.Z;
            float dSq = dx * dx + dz * dz;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = s;
            }
        }

        Vector3 dir = new(best.Tx, 0.0f, best.Tz);
        return dir.LengthSquared() > 0.001f ? dir.Normalized() : Vector3.Forward;
    }

    private Vector3 GetWishDirection()
    {
        Vector2 inputDir = Vector2.Zero;
        if (KeybindConfig.IsActionPressed(GameAction.MoveForward)) inputDir.Y -= 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveBack)) inputDir.Y += 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveLeft)) inputDir.X -= 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveRight)) inputDir.X += 1.0f;

        if (inputDir.LengthSquared() > 0.001f)
        {
            inputDir = inputDir.Normalized();
        }

        return (Transform.Basis * new Vector3(inputDir.X, 0.0f, inputDir.Y)).Normalized();
    }

    private void ConsumeStamina(float amount)
    {
        Stamina = Mathf.Max(0.0f, Stamina - amount);
        _staminaRegenTimer = StaminaRegenDelay;
    }

    private void UpdateStaminaRegen(float dt, bool draining)
    {
        if (draining) return;

        if (_staminaRegenTimer > 0.0f)
        {
            _staminaRegenTimer -= dt;
            return;
        }

        Stamina = Mathf.Min(MaxStamina, Stamina + StaminaRegenRate * dt);
    }

    private void UpdateOceanFogHazard()
    {
        OceanFogIntensity = 0.0f;
    }

    private void UpdateBiomeHazard(float dt)
    {
        if (_terrain?.Generator == null) return;

        BiomeSample sample = _terrain.Generator.SampleBiome(GlobalPosition.X, GlobalPosition.Z);
        int era = _simRunner?.World.Progression.CurrentEra ?? 0;
        float mitigation = era switch
        {
            0 => 1.0f,
            1 => 0.78f,
            2 => 0.56f,
            3 => 0.34f,
            _ => 0.18f
        };

        bool isHot = (sample.Biome == TerrainBiome.Volcanic || sample.Biome == TerrainBiome.SaltFlats) && sample.Harshness > 0.15f;
        bool isCold = sample.Biome == TerrainBiome.Mountains && sample.Harshness > 0.15f;

        if (isHot)
        {
            if (IsInWater && _biomeHazardExposure > 0.25f)
            {
                _biomeHazardExposure = Mathf.Max(0.25f, _biomeHazardExposure - 0.35f * dt);
            }
            else if (!IsInWater || _biomeHazardExposure < 0.25f)
            {
                float rate = (0.045f + sample.Harshness * 0.075f) * mitigation;
                float cap = IsInWater ? 0.25f : 1.0f;
                _biomeHazardExposure = Mathf.Min(cap, _biomeHazardExposure + rate * dt);
            }
        }
        else if (isCold)
        {
            float rate = (0.045f + sample.Harshness * 0.075f) * mitigation;
            if (IsInWater) rate *= 2.4f;
            if (_biomeHazardExposure > 0.0f) rate *= 1.35f;
            _biomeHazardExposure = Mathf.Max(-1.0f, _biomeHazardExposure - rate * dt);
        }
        else
        {
            float coolStep = (IsInWater ? 0.40f : 0.24f) * dt;
            if (_biomeHazardExposure > 0.0f) _biomeHazardExposure = Mathf.Max(0.0f, _biomeHazardExposure - coolStep);
            else if (_biomeHazardExposure < 0.0f) _biomeHazardExposure = Mathf.Min(0.0f, _biomeHazardExposure + coolStep);
        }

        if (_biomeHazardExposure < -0.01f) ActiveBiomeHazard = TerrainBiome.Mountains;
        else if (_biomeHazardExposure > 0.01f) ActiveBiomeHazard = sample.Biome == TerrainBiome.SaltFlats ? TerrainBiome.SaltFlats : TerrainBiome.Volcanic;
        else ActiveBiomeHazard = TerrainBiome.Plains;

        if (Mathf.Abs(_biomeHazardExposure) >= 0.999f)
        {
            _biomeHazardDamageTimer += dt;
            if (_biomeHazardDamageTimer >= 1.5f)
            {
                _biomeHazardDamageTimer = 0.0f;
                TakeDamage(6.0f);
            }
        }
        else
        {
            _biomeHazardDamageTimer = 0.0f;
        }
    }

    private bool HasSuitUpgrade(string id) => _simRunner != null && _simRunner.World.Progression.HasSuitUpgrade(id);

    private void CheckSteamVentBoost()
    {
        if (_steamBoostCooldown > 0.0f || _simRunner == null || !HasSuitUpgrade("SteamVentBoost")) return;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.State != MachineState.Working) continue;
            float ventY = m.Kind switch
            {
                MachineKind.WaterBoiler => m.WorldY + 6.32f,
                MachineKind.ManualBloomery => m.WorldY + 4.95f,
                MachineKind.Smelter => m.WorldY + 8.20f,
                MachineKind.SteamTurbine => m.WorldY + 5.25f,
                _ => -9999.0f
            };
            if (ventY < -5000.0f) continue;

            float dx = GlobalPosition.X - m.WorldX;
            float dz = GlobalPosition.Z - m.WorldZ;
            float dy = GlobalPosition.Y - ventY;
            if (dx * dx + dz * dz <= 3.2f * 3.2f && dy >= -1.2f && dy <= 4.2f)
            {
                Velocity = new Vector3(Velocity.X, Mathf.Max(Velocity.Y, 16.5f), Velocity.Z);
                _jumpsRemaining = MaxJumps;
                _steamBoostCooldown = 0.45f;
                IndustrialAudioManager.PlaySteamBoost();
                return;
            }
        }
    }

    private void UpdateWallRun(float dt, bool onFloor, Vector3 wishDir, ref Vector3 vel, ref Vector3 horizVel)
    {
        if (onFloor || IsInWater || !HasSuitUpgrade("WallRun") || wishDir.LengthSquared() < 0.05f)
        {
            _isWallRunning = false;
            return;
        }

        Vector3 right = Transform.Basis.X;
        Vector3 origin = GlobalPosition + Vector3.Up * 0.95f;
        var space = GetWorld3D().DirectSpaceState;

        bool hitWall = false;
        Vector3 wallNormal = Vector3.Zero;
        int side = 0;
        bool isMetalStructure = false;

        for (int s = -1; s <= 1; s += 2)
        {
            var q = PhysicsRayQueryParameters3D.Create(origin, origin + right * (s * 0.98f));
            q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var hit = space.IntersectRay(q);
            if (hit.Count > 0)
            {
                Vector3 n = hit["normal"].AsVector3();
                if (Mathf.Abs(n.Y) < 0.35f)
                {
                    hitWall = true;
                    wallNormal = n.Normalized();
                    side = s;
                    if (hit["collider"].Obj is Node cn && cn.HasMeta("structure_id")) isMetalStructure = true;
                    break;
                }
            }
        }

        if (!hitWall)
        {
            _isWallRunning = false;
            return;
        }

        _isWallRunning = true;
        _wallRunNormal = wallNormal;
        _wallRunSide = side;
        _jumpsRemaining = MaxJumps;

        Vector3 tangent = wallNormal.Cross(Vector3.Up).Normalized();
        if (tangent.Dot(wishDir) < 0.0f) tangent = -tangent;
        float runSpeed = Mathf.Max(horizVel.Length(), SprintSpeed * 1.15f);
        horizVel = horizVel.Lerp(tangent * runSpeed, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

        if (isMetalStructure && HasSuitUpgrade("MagBoots"))
        {
            vel.Y = Mathf.Lerp(vel.Y, 4.6f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
        }
        else
        {
            vel.Y = Mathf.Max(vel.Y, 0.25f);
        }
    }

    private void TryStartGrappleOrLaserSurf()
    {
        if (HasSuitUpgrade("LaserSurf"))
        {
            FactoryVisualManager? visuals = GetNodeOrNull<FactoryVisualManager>("../FactoryVisualManager");
            if (visuals != null && visuals.TryFindNearestActiveLaserBeam(GlobalPosition + Vector3.Up, 5.5f, out Vector3 a, out Vector3 b))
            {
                Vector3 look = -_camera.GlobalTransform.Basis.Z;
                Vector3 ab = (b - a).Normalized();
                bool towardB = ab.Dot(look) >= 0.0f;
                _laserSurfDir = towardB ? ab : -ab;
                _laserSurfTarget = towardB ? b : a;
                _isLaserSurfing = true;
                _isWallRunning = false;
                _jumpsRemaining = MaxJumps;
                IndustrialAudioManager.PlaySteamBoost();
                return;
            }
        }

        if (!HasSuitUpgrade("GrappleHook")) return;

        Vector3 origin = _camera.GlobalPosition;
        Vector3 dir = -_camera.GlobalTransform.Basis.Z;
        Vector3 end = origin + dir * 38.0f;

        if (_simRunner != null)
        {
            float bestDist = 38.0f;
            Vector3? pylonSnap = null;
            foreach (FactoryMachine m in _simRunner.World.Machines.Values)
            {
                if (m.Kind != MachineKind.PowerPylon) continue;
                Vector3 anchor = new(m.WorldX, m.WorldY + 6.8f, m.WorldZ);
                Vector3 toP = anchor - origin;
                float proj = toP.Dot(dir);
                if (proj < 3.0f || proj > bestDist) continue;
                float perpSq = (toP - dir * proj).LengthSquared();
                if (perpSq <= 3.5f * 3.5f)
                {
                    bestDist = proj;
                    pylonSnap = anchor;
                }
            }
            if (pylonSnap.HasValue)
            {
                StartGrapple(pylonSnap.Value);
                return;
            }
        }

        var q = PhysicsRayQueryParameters3D.Create(origin, end);
        q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count > 0)
        {
            StartGrapple(hit["position"].AsVector3());
        }
    }

    private void StartGrapple(Vector3 anchor)
    {
        _isGrappling = true;
        _isWallRunning = false;
        _isSliding = false;
        _grappleAnchor = anchor;
        _jumpsRemaining = MaxJumps;
        IndustrialAudioManager.PlayPlaceClank();
        UpdateGrappleCableVisual();
    }

    private void StopGrapple(bool launch)
    {
        _isGrappling = false;
        if (_grappleCableMesh != null) _grappleCableMesh.Visible = false;
        if (launch)
        {
            Velocity = new Vector3(Velocity.X, Mathf.Max(Velocity.Y, JumpVelocity * 1.15f), Velocity.Z);
            _footsteps.PlayDoubleJump();
        }
    }

    private void ProcessGrapple(float dt)
    {
        if (_jumpQueued)
        {
            _jumpQueued = false;
            StopGrapple(launch: true);
            return;
        }

        Vector3 toAnchor = _grappleAnchor - (GlobalPosition + Vector3.Up * 1.0f);
        float dist = toAnchor.Length();
        if (dist <= 2.4f)
        {
            StopGrapple(launch: true);
            return;
        }

        Velocity = Velocity.Lerp((toAnchor / dist) * 24.0f, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
        MoveAndSlide();
        UpdateGrappleCableVisual();
    }

    private void UpdateGrappleCableVisual()
    {
        if (_grappleCableMesh == null)
        {
            _grappleCableMesh = new MeshInstance3D
            {
                Name = "GrappleCable",
                Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.045f, Height = 1.0f, RadialSegments = 6 },
                MaterialOverride = Craftory.Rendering.Structures.MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.84f, 0.56f, 0.24f), 1.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            GetParent().AddChild(_grappleCableMesh);
        }

        Vector3 from = GlobalPosition + Vector3.Up * 1.05f;
        Vector3 diff = _grappleAnchor - from;
        float len = diff.Length();
        if (len < 0.1f)
        {
            _grappleCableMesh.Visible = false;
            return;
        }
        Vector3 up = diff / len;
        Vector3 refAxis = Mathf.Abs(up.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 right = refAxis.Cross(up).Normalized();
        Vector3 fwd = up.Cross(right).Normalized();
        _grappleCableMesh.GlobalTransform = new Transform3D(new Basis(right, up * len, fwd), (from + _grappleAnchor) * 0.5f);
        _grappleCableMesh.Visible = true;
    }

    private void ProcessLaserSurf(float dt)
    {
        if (_jumpQueued)
        {
            _jumpQueued = false;
            _isLaserSurfing = false;
            Velocity = _laserSurfDir * 18.0f + Vector3.Up * JumpVelocity;
            _footsteps.PlayDoubleJump();
            return;
        }

        Vector3 toTarget = _laserSurfTarget - (GlobalPosition + Vector3.Up);
        if (toTarget.LengthSquared() <= 3.5f * 3.5f || toTarget.Dot(_laserSurfDir) <= 0.0f)
        {
            _isLaserSurfing = false;
            Velocity = _laserSurfDir * 14.0f + Vector3.Up * 6.0f;
            return;
        }

        Velocity = _laserSurfDir * 28.0f;
        MoveAndSlide();
    }

    private void PerformRefractionBlink(Vector3 dir)
    {
        Vector3 step = dir * 6.5f;
        var col = new KinematicCollision3D();
        if (TestMove(GlobalTransform, step, col))
        {
            Vector3 safe = col.GetTravel();
            if (safe.LengthSquared() > 0.5f) GlobalPosition += safe * 0.85f;
        }
        else
        {
            GlobalPosition += step;
        }

        if (_terrain != null)
        {
            float gy = _terrain.SampleHeightAtWorld(GlobalPosition.X, GlobalPosition.Z);
            if (GlobalPosition.Y < gy + 0.05f) GlobalPosition = new Vector3(GlobalPosition.X, gy + 0.15f, GlobalPosition.Z);
        }
        IndustrialAudioManager.PlaySteamBoost();
    }

    private void CheckPortalGateTransfer()
    {
        if (_portalCooldown > 0.0f || _simRunner == null || !HasSuitUpgrade("PortalGun")) return;

        FactoryMachine? entry = null;
        FactoryMachine? exit = null;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind != MachineKind.PortalGate || !m.IsPowered) continue;
            Vector3 gateCenter = new(m.WorldX, m.WorldY + 2.8f, m.WorldZ);
            if (entry == null && GlobalPosition.DistanceSquaredTo(gateCenter) <= 2.2f * 2.2f)
            {
                entry = m;
            }
        }

        if (entry == null) return;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind != MachineKind.PortalGate || !m.IsPowered || m.StructureId == entry.StructureId) continue;
            exit = m;
            break;
        }

        if (exit == null) return;

        float entryYaw = entry.YawSteps * Mathf.Pi * 0.5f;
        float exitYaw = exit.YawSteps * Mathf.Pi * 0.5f;
        Basis entryBasis = Basis.FromEuler(new Vector3(0.0f, entryYaw, 0.0f));
        Basis exitBasis = Basis.FromEuler(new Vector3(0.0f, exitYaw, 0.0f));

        Vector3 localVel = entryBasis.Inverse() * Velocity;
        Vector3 exitVel = exitBasis * localVel;
        Vector3 exitFwd = -exitBasis.Z;
        if (exitVel.Length() < 8.0f) exitVel = exitFwd * 10.0f;

        Vector3 exitPos = new Vector3(exit.WorldX, exit.WorldY + 0.6f, exit.WorldZ) + exitFwd * 2.6f;
        if (_terrain != null)
        {
            float gy = _terrain.SampleHeightAtWorld(exitPos.X, exitPos.Z);
            if (exitPos.Y < gy + 0.25f) exitPos.Y = gy + 0.35f;
        }

        GlobalPosition = exitPos;
        Velocity = exitVel;
        _portalCooldown = 0.40f;
        _jumpsRemaining = MaxJumps;
        IndustrialAudioManager.PlaySteamBoost();
    }

    private void ProcessNoclip(float dt)
    {
        Vector3 forward = -_camera.GlobalTransform.Basis.Z;
        Vector3 right = _camera.GlobalTransform.Basis.X;

        Vector3 move = Vector3.Zero;
        if (KeybindConfig.IsActionPressed(GameAction.MoveForward)) move += forward;
        if (KeybindConfig.IsActionPressed(GameAction.MoveBack)) move -= forward;
        if (KeybindConfig.IsActionPressed(GameAction.MoveRight)) move += right;
        if (KeybindConfig.IsActionPressed(GameAction.MoveLeft)) move -= right;
        if (KeybindConfig.IsActionPressed(GameAction.Jump)) move += Vector3.Up;
        if (KeybindConfig.IsActionPressed(GameAction.CrouchSlide)) move -= Vector3.Up;

        if (move.LengthSquared() > 0.001f)
        {
            move = move.Normalized();
        }

        float speed = KeybindConfig.IsActionPressed(GameAction.SprintRoll) ? NoclipSprintSpeed : NoclipSpeed;
        Velocity = move * speed;
        GlobalPosition += Velocity * dt;
        _jumpQueued = false;
    }

    private void UpdateTelemetry(float dt)
    {
        CurrentSpeed = Velocity.Length();
        HorizontalSpeed = new Vector2(Velocity.X, Velocity.Z).Length();

        if (dt > 0.0001f)
        {
            float instantAccel = (Velocity - _prevVelocity).Length() / dt;
            CurrentAccel = Mathf.Lerp(CurrentAccel, instantAccel, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
        }
        _prevVelocity = Velocity;
        CurrentBiome = SampleCurrentBiome();

        Vector3 rayOrigin = _camera.GlobalPosition;
        Vector3 rayEnd = rayOrigin - _camera.GlobalTransform.Basis.Z * 120.0f;
        var query = PhysicsRayQueryParameters3D.Create(rayOrigin, rayEnd);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        LookHitPosition = hit.Count > 0 ? hit["position"].AsVector3() : null;

        HoveredDeposit = null;
        HoveredBeltLeverId = -1;
        if (hit.Count > 0)
        {
            Vector3 hitPos = hit["position"].AsVector3();
            if (hitPos.DistanceTo(GlobalPosition + Vector3.Up * 1.0f) <= MineReach)
            {
                var colliderObj = hit["collider"].AsGodotObject();
                if (colliderObj is Node colNode)
                {
                    if (colNode.HasMeta("belt_lever_id"))
                    {
                        HoveredBeltLeverId = colNode.GetMeta("belt_lever_id").AsInt32();
                    }
                    else if (_terrain != null && colNode.HasMeta("deposit_id"))
                    {
                        int depositId = colNode.GetMeta("deposit_id").AsInt32();
                        HoveredDeposit = _terrain.GetDepositById(depositId);
                    }
                }
            }
        }
    }

    private void SelectHotbarSlot(int slot)
    {
        if (slot < 0 || slot >= _hotbar.Length || slot == _selectedSlot) return;
        _selectedSlot = slot;
        RebuildVisualBody();
        EquipmentChanged?.Invoke(_selectedSlot, EquippedTool);
    }

    public int GetItemCount(ItemId item) => _itemInventory.GetValueOrDefault(item);

    public void AddItem(ItemId item, int amount)
    {
        if (item == ItemId.None || amount <= 0) return;
        _itemInventory[item] = _itemInventory.GetValueOrDefault(item) + amount;
        OreType asOre = ItemCatalog.ToOre(item);
        if (asOre != OreType.None)
        {
            _inventory[asOre] = _itemInventory[item];
        }
        InventoryChanged?.Invoke();
    }

    public bool TryConsumeItem(ItemId item, int amount)
    {
        if (item == ItemId.None || amount <= 0) return false;
        int cur = _itemInventory.GetValueOrDefault(item);
        if (cur < amount) return false;
        int rem = cur - amount;
        if (rem == 0) _itemInventory.Remove(item);
        else _itemInventory[item] = rem;
        OreType asOre = ItemCatalog.ToOre(item);
        if (asOre != OreType.None)
        {
            if (rem == 0) _inventory.Remove(asOre);
            else _inventory[asOre] = rem;
        }
        InventoryChanged?.Invoke();
        return true;
    }

    public void RestoreInventory(Dictionary<ItemId, int> items)
    {
        _inventory.Clear();
        _itemInventory.Clear();
        foreach (var kvp in items)
        {
            if (kvp.Key == ItemId.None || kvp.Value <= 0) continue;
            _itemInventory[kvp.Key] = kvp.Value;
            OreType asOre = ItemCatalog.ToOre(kvp.Key);
            if (asOre != OreType.None) _inventory[asOre] = kvp.Value;
        }
        InventoryChanged?.Invoke();
    }

    public void AddOreToInventory(OreType ore, int amount)
    {
        if (ore == OreType.None || amount <= 0) return;
        ItemId item = ItemCatalog.FromOre(ore);
        AddItem(item, amount);
        DepositMined?.Invoke(ore, amount, _inventory.GetValueOrDefault(ore));
    }

    private void TryMineHoveredDeposit()
    {
        if (_mineAttackCooldown > 0.0f) return;
        BuildController? builder = GetNodeOrNull<BuildController>("../BuildController");
        if (builder != null && (builder.IsBuildModeActive || builder.IsDismantleMode)) return;

        if (HoveredDeposit != null)
        {
            int gained = HoveredDeposit.Mine(1);
            if (gained <= 0) return;

            _mineAttackCooldown = 0.34f;
            ItemId item = ItemCatalog.FromOre(HoveredDeposit.Ore);
            AddItem(item, gained);

            _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
            DepositMined?.Invoke(HoveredDeposit.Ore, gained, _inventory.GetValueOrDefault(HoveredDeposit.Ore));
            return;
        }

        Camera3D cam = ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 9.5f;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node col)
        {
            if (col.HasMeta("hazard_id"))
            {
                _mineAttackCooldown = 0.36f;
                int hid = col.GetMeta("hazard_id").AsInt32();
                HazardNodeSpawner? spawner = GetNodeOrNull<HazardNodeSpawner>("../HazardNodeSpawner");
                spawner?.HitHazard(hid);
                _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
            }
            else if (col.HasMeta("wildlife_id"))
            {
                _mineAttackCooldown = 0.38f;
                int wid = col.GetMeta("wildlife_id").AsInt32();
                FactoryVisualManager? visuals = GetNodeOrNull<FactoryVisualManager>("../FactoryVisualManager");
                visuals?.Wildlife?.HitWildlife(wid, 25.0f);
                IndustrialAudioManager.PlayAnimalHit();
            }
        }
    }

    private void UpdateCameraAndPosture(float dt)
    {
        float targetArm = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _currentArmLength = Mathf.Lerp(_currentArmLength, targetArm, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        _springArm.SpringLength = _currentArmLength;

        bool lowPosture = _isCrouching || _isSliding || _fsm.IsRolling;
        float targetEyeY = lowPosture ? CrouchEyeHeight : StandEyeHeight;
        float targetShoulderX = _isThirdPerson ? 0.45f : 0.0f;

        if (_collider?.Shape is CapsuleShape3D cap)
        {
            float targetH = lowPosture ? 0.84f : 1.80f;
            float targetCy = lowPosture ? 0.42f : 0.90f;
            cap.Height = Mathf.Lerp(cap.Height, targetH, Mathf.Clamp(dt * 18.0f, 0f, 1f));
            Vector3 cpos = _collider.Position;
            cpos.Y = Mathf.Lerp(cpos.Y, targetCy, Mathf.Clamp(dt * 18.0f, 0f, 1f));
            _collider.Position = cpos;
        }

        _footsteps.SetSliding(_isSliding && IsOnFloor(), HorizontalSpeed / 14.0f);

        Vector3 pivotPos = _headPivot.Position;
        pivotPos.X = Mathf.Lerp(pivotPos.X, targetShoulderX, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        pivotPos.Y = Mathf.Lerp(pivotPos.Y, targetEyeY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _headPivot.Position = pivotPos;

        float targetScaleY = _isSliding || _fsm.IsRolling ? 0.55f : (_isCrouching ? 0.68f : 1.0f);
        Vector3 bodyScale = _visualBody.Scale;
        bodyScale.Y = Mathf.Lerp(bodyScale.Y, targetScaleY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _visualBody.Scale = bodyScale;

        if (_fsm.IsRolling)
        {
            _visualBody.Rotation = new Vector3(-_fsm.RollProgress * Mathf.Tau, 0.0f, 0.0f);
        }
        else
        {
            _visualBody.Rotation = _visualBody.Rotation.Lerp(Vector3.Zero, Mathf.Clamp(dt * 16.0f, 0f, 1f));
        }

        float targetWallTilt = _isWallRunning ? (-_wallRunSide * Mathf.DegToRad(12.0f)) : 0.0f;
        _wallRunTilt = Mathf.Lerp(_wallRunTilt, targetWallTilt, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

        if (_shakeTimer > 0.0f)
        {
            _shakeTimer = Mathf.Max(0.0f, _shakeTimer - dt);
            float t = _shakeTimer / _shakeDuration;
            float amp = _shakeMagnitude * t;
            _camera.HOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.VOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.Rotation = new Vector3(0.0f, 0.0f, _wallRunTilt + (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp * 0.35f);
        }
        else
        {
            _camera.HOffset = 0.0f;
            _camera.VOffset = 0.0f;
            _camera.Rotation = new Vector3(0.0f, 0.0f, _wallRunTilt);
        }
    }

    private void BuildFootstepPlayer()
    {
        _footsteps = new FootstepPlayer { Name = "FootstepPlayer" };
        AddChild(_footsteps);
    }

    private void UpdateFootsteps(float dt, bool sprinting)
    {
        bool onFloor = IsOnFloor();

        if (onFloor && !_wasOnFloor)
        {
            _footsteps.PlayStep(SampleCurrentBiome(), isLanding: true);
            _stepDistanceAccum = 0.0f;
        }
        else if (onFloor && !_isSliding && !_fsm.IsRolling)
        {
            bool ridingPassive = _lastBeltPush.LengthSquared() > 0.01f && GetWishDirection().LengthSquared() < 0.01f;
            float horizSpeed = ridingPassive ? 0.0f : new Vector2(Velocity.X - _lastBeltPush.X, Velocity.Z - _lastBeltPush.Z).Length();
            if (horizSpeed > 0.4f)
            {
                _stepDistanceAccum += horizSpeed * dt;
                float stepDist = sprinting ? SprintStepDistance : WalkStepDistance;
                if (_stepDistanceAccum >= stepDist)
                {
                    _stepDistanceAccum -= stepDist;
                    _footsteps.PlayStep(SampleCurrentBiome());
                }
            }
            else
            {
                _stepDistanceAccum = 0.0f;
            }
        }

        _wasOnFloor = onFloor;
    }

    private TerrainBiome SampleCurrentBiome()
    {
        if (_terrain?.Generator == null) return TerrainBiome.Plains;
        return _terrain.SampleBiomeAtWorld(GlobalPosition.X, GlobalPosition.Z);
    }

    private void UpdateBodyVisibility()
    {
        if (_visualBody != null)
        {
            _visualBody.Visible = _isThirdPerson;
        }
    }

    private void EnsureCollider()
    {
        var existing = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (existing != null)
        {
            _collider = existing;
            return;
        }

        _collider = new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Position = new Vector3(0.0f, 0.9f, 0.0f),
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }
        };
        AddChild(_collider);
    }

    private void BuildCameraRig()
    {
        _headPivot = new Node3D
        {
            Name = "HeadPivot",
            Position = new Vector3(0.0f, StandEyeHeight, 0.0f)
        };
        AddChild(_headPivot);

        _springArm = new SpringArm3D
        {
            Name = "SpringArm3D",
            SpringLength = _currentArmLength,
            Margin = 0.25f
        };
        _springArm.AddExcludedObject(GetRid());
        _headPivot.AddChild(_springArm);

        _camera = new Camera3D
        {
            Name = "Camera3D",
            Fov = 75.0f,
            Current = true
        };
        _springArm.AddChild(_camera);
    }

    private void BuildLowPolyPillBody()
    {
        _visualBody = new Node3D { Name = "VisualBody" };
        AddChild(_visualBody);
        RebuildVisualBody();
    }

    private void RebuildVisualBody()
    {
        if (_visualBody == null) return;

        foreach (Node child in _visualBody.GetChildren())
        {
            child.QueueFree();
        }

        Node3D model = PlayerModelFactory.BuildPlayerModel(EquippedTool, CharacterMaterial);
        _visualBody.AddChild(model);
    }
}
