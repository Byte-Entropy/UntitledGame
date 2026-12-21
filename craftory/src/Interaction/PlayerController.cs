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
    private float _shakeDuration = 0.24f;
    private float _shakeMagnitude = 0.14f;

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
    public float BiomeHazardExposure => _biomeHazardExposure;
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
        _fsm.Died += Respawn;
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
        Respawn();
        _hasInitialSpawned = true;
    }

    private void Respawn()
    {
        if (_hasInitialSpawned)
        {
            Craftory.UI.UiMenuStack.CloseAll();
        }
        GlobalPosition = _spawnPosition;
        Velocity = Vector3.Zero;
        Stamina = MaxStamina;
        _biomeHazardExposure = 0.0f;
        _biomeHazardDamageTimer = 0.0f;
        ActiveBiomeHazard = TerrainBiome.Plains;
        _isSliding = false;
        _isCrouching = false;
        _fsm.Reset();
        _jumpsRemaining = MaxJumps;
        if (_hasInitialSpawned)
        {
            PlayerRespawned?.Invoke();
        }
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
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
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

        if (_isNoclip)
        {
            ProcessNoclip(dt);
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

                float currentSpeed = horizVel.Length();
                if (currentSpeed > 0.01f)
                {
                    float drop = SlideFriction * dt;
                    float newSpeed = Mathf.Max(0.0f, currentSpeed - drop);
                    horizVel = horizVel.Normalized() * Mathf.Min(newSpeed, MaxSlideSpeed);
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

            if (_jumpQueued)
            {
                _jumpQueued = false;
                if (IsInWater)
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
        bool harsh = sample.Biome != TerrainBiome.Plains && sample.Harshness > 0.15f;

        if (harsh)
        {
            ActiveBiomeHazard = sample.Biome;
            int era = _simRunner?.World.Progression.CurrentEra ?? 0;
            float mitigation = era switch
            {
                0 => 1.0f,
                1 => 0.78f,
                2 => 0.56f,
                3 => 0.34f,
                _ => 0.18f
            };
            float rate = (0.045f + sample.Harshness * 0.075f) * mitigation;
            _biomeHazardExposure = Mathf.Min(1.0f, _biomeHazardExposure + rate * dt);

            if (_biomeHazardExposure >= 0.999f)
            {
                _biomeHazardDamageTimer += dt;
                if (_biomeHazardDamageTimer >= 1.5f)
                {
                    _biomeHazardDamageTimer = 0.0f;
                    TakeDamage(6.0f);
                }
            }
        }
        else
        {
            _biomeHazardExposure = Mathf.Max(0.0f, _biomeHazardExposure - 0.24f * dt);
            _biomeHazardDamageTimer = 0.0f;
            if (_biomeHazardExposure <= 0.001f) ActiveBiomeHazard = TerrainBiome.Plains;
        }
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
        BuildController? builder = GetNodeOrNull<BuildController>("../BuildController");
        if (builder != null && (builder.IsBuildModeActive || builder.IsDismantleMode)) return;

        if (HoveredDeposit != null)
        {
            int gained = HoveredDeposit.Mine(1);
            if (gained <= 0) return;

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
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node col && col.HasMeta("hazard_id"))
        {
            int hid = col.GetMeta("hazard_id").AsInt32();
            HazardNodeSpawner? spawner = GetNodeOrNull<HazardNodeSpawner>("../HazardNodeSpawner");
            spawner?.HitHazard(hid);
            _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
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

        if (_shakeTimer > 0.0f)
        {
            _shakeTimer = Mathf.Max(0.0f, _shakeTimer - dt);
            float t = _shakeTimer / _shakeDuration;
            float amp = _shakeMagnitude * t;
            _camera.HOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.VOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.Rotation = new Vector3(0.0f, 0.0f, (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp * 0.35f);
        }
        else
        {
            _camera.HOffset = 0.0f;
            _camera.VOffset = 0.0f;
            _camera.Rotation = Vector3.Zero;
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
