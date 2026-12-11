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

    [Export] public float SlideMinSpeed { get; set; } = 6.8f;
    [Export] public float SlideStopSpeed { get; set; } = 4.8f;
    [Export] public float SlideInitialBoost { get; set; } = 1.22f;
    [Export] public float SlideFriction { get; set; } = 10.5f;
    [Export] public float SlideDownslopeAccel { get; set; } = 22.0f;
    [Export] public float SlideSteerStrength { get; set; } = 2.4f;
    [Export] public float SlideJumpBoost { get; set; } = 1.28f;
    [Export] public float MaxSlideSpeed { get; set; } = 21.0f;
    [Export] public float RunDownslopeBoost { get; set; } = 4.0f;

    [Export] public float StandEyeHeight { get; set; } = 1.55f;
    [Export] public float CrouchEyeHeight { get; set; } = 0.92f;
    [Export] public float NoclipSpeed { get; set; } = 18.0f;
    [Export] public float NoclipSprintSpeed { get; set; } = 42.0f;
    [Export] public float MaxHealth { get; set; } = 100.0f;
    [Export] public float MaxStamina { get; set; } = 100.0f;
    [Export] public float SprintStaminaDrain { get; set; } = 22.0f;
    [Export] public float SlideStaminaCost { get; set; } = 14.0f;
    [Export] public float DoubleJumpStaminaCost { get; set; } = 12.0f;
    [Export] public float StaminaRegenRate { get; set; } = 26.0f;
    [Export] public float StaminaRegenDelay { get; set; } = 0.65f;
    [Export] public float MineReach { get; set; } = 7.0f;

    [Export] public bool StartInThirdPerson { get; set; } = false;
    [Export] public float ThirdPersonDistance { get; set; } = 5.0f;
    [Export] public float MinThirdPersonDistance { get; set; } = 2.5f;
    [Export] public float MaxThirdPersonDistance { get; set; } = 10.0f;

    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public ShaderMaterial? CharacterMaterial { get; set; }

    private Node3D _headPivot = null!;
    private SpringArm3D _springArm = null!;
    private Camera3D _camera = null!;
    private Node3D _visualBody = null!;
    private CollisionShape3D _collider = null!;
    private FootstepPlayer _footsteps = null!;
    private WorldTerrainView? _terrain;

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

    private readonly Dictionary<OreType, int> _inventory = new();

    public event Action<OreType, int, int>? DepositMined;

    public float Health { get; private set; } = 100.0f;
    public float Stamina { get; private set; } = 100.0f;
    public float CurrentSpeed { get; private set; }
    public float HorizontalSpeed { get; private set; }
    public float CurrentAccel { get; private set; }
    public TerrainBiome CurrentBiome { get; private set; } = TerrainBiome.Plains;
    public Vector3? LookHitPosition { get; private set; }
    public MineralDeposit? HoveredDeposit { get; private set; }
    public IReadOnlyDictionary<OreType, int> Inventory => _inventory;
    public bool IsNoclip => _isNoclip;
    public bool IsSliding => _isSliding;
    public bool IsCrouching => _isCrouching;
    public Camera3D ActiveCamera => _camera;

    public override void _Ready()
    {
        _isThirdPerson = StartInThirdPerson;
        _currentArmLength = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _spawnPosition = GlobalPosition;
        _jumpsRemaining = MaxJumps;
        Health = MaxHealth;
        Stamina = MaxStamina;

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
        if (_terrain?.Grid == null) return;

        float cx = _terrain.Grid.Width * _terrain.Grid.TileSize * 0.5f;
        float cz = _terrain.Grid.Height * _terrain.Grid.TileSize * 0.5f;
        float cy = _terrain.Grid.SampleHeightAtWorld(cx, cz);
        _spawnPosition = new Vector3(cx, cy + 1.5f, cz);
        Respawn();
    }

    private void Respawn()
    {
        GlobalPosition = _spawnPosition;
        Velocity = Vector3.Zero;
        _isSliding = false;
        _isCrouching = false;
        _jumpsRemaining = MaxJumps;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.F5)
            {
                _isThirdPerson = !_isThirdPerson;
                UpdateBodyVisibility();
            }
            else if (key.Keycode == Key.N)
            {
                ToggleNoclip();
            }
            else if (key.Keycode == Key.Space)
            {
                _jumpQueued = true;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (Input.MouseMode != Input.MouseModeEnum.Captured)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
                else
                {
                    TryMineHoveredDeposit();
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                if (_isThirdPerson)
                {
                    ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance - 0.6f, MinThirdPersonDistance, MaxThirdPersonDistance);
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                if (!_isThirdPerson)
                {
                    _isThirdPerson = true;
                    UpdateBodyVisibility();
                }
                else
                {
                    ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance + 0.6f, MinThirdPersonDistance, MaxThirdPersonDistance);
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

        if (_isNoclip)
        {
            ProcessNoclip(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        Vector3 vel = Velocity;
        bool onFloor = IsOnFloor();

        if (onFloor)
        {
            _jumpsRemaining = MaxJumps;
        }
        else
        {
            vel.Y -= Gravity * dt;
        }

        Vector2 inputDir = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W)) inputDir.Y -= 1.0f;
        if (Input.IsKeyPressed(Key.S)) inputDir.Y += 1.0f;
        if (Input.IsKeyPressed(Key.A)) inputDir.X -= 1.0f;
        if (Input.IsKeyPressed(Key.D)) inputDir.X += 1.0f;

        if (inputDir.LengthSquared() > 0.001f)
        {
            inputDir = inputDir.Normalized();
        }

        Vector3 wishDir = (Transform.Basis * new Vector3(inputDir.X, 0.0f, inputDir.Y)).Normalized();
        bool crouchHeld = Input.IsKeyPressed(Key.C);
        bool wantsSprint = Input.IsKeyPressed(Key.Shift) && !crouchHeld && wishDir.LengthSquared() > 0.001f;
        bool sprinting = wantsSprint && Stamina > 1.0f;

        if (sprinting && onFloor && !_isSliding)
        {
            ConsumeStamina(SprintStaminaDrain * dt);
        }

        Vector3 horizVel = new(vel.X, 0.0f, vel.Z);
        float horizSpeed = horizVel.Length();

        if (crouchHeld && onFloor)
        {
            if (!_isSliding && !_isCrouching)
            {
                if (horizSpeed >= SlideMinSpeed && Stamina >= 10.0f)
                {
                    _isSliding = true;
                    ConsumeStamina(SlideStaminaCost);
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
            if (onFloor)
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
                ConsumeStamina(DoubleJumpStaminaCost);
                _footsteps.PlayDoubleJump();
            }
        }

        UpdateStaminaRegen(dt, sprinting || _isSliding);

        vel.X = horizVel.X;
        vel.Z = horizVel.Z;

        Velocity = vel;
        MoveAndSlide();

        UpdateFootsteps(dt, sprinting);
        UpdateTelemetry(dt);

        if (GlobalPosition.Y < FallRespawnY)
        {
            Respawn();
        }

        UpdateCameraAndPosture(dt);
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

    private void ProcessNoclip(float dt)
    {
        Vector3 forward = -_camera.GlobalTransform.Basis.Z;
        Vector3 right = _camera.GlobalTransform.Basis.X;

        Vector3 move = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) move += forward;
        if (Input.IsKeyPressed(Key.S)) move -= forward;
        if (Input.IsKeyPressed(Key.D)) move += right;
        if (Input.IsKeyPressed(Key.A)) move -= right;
        if (Input.IsKeyPressed(Key.Space)) move += Vector3.Up;
        if (Input.IsKeyPressed(Key.C)) move -= Vector3.Up;

        if (move.LengthSquared() > 0.001f)
        {
            move = move.Normalized();
        }

        float speed = Input.IsKeyPressed(Key.Shift) ? NoclipSprintSpeed : NoclipSpeed;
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
        if (hit.Count > 0 && _terrain?.Grid != null)
        {
            Vector3 hitPos = hit["position"].AsVector3();
            if (hitPos.DistanceTo(GlobalPosition + Vector3.Up * 1.0f) <= MineReach)
            {
                var colliderObj = hit["collider"].AsGodotObject();
                if (colliderObj is Node colNode && colNode.HasMeta("deposit_id"))
                {
                    int depositId = colNode.GetMeta("deposit_id").AsInt32();
                    HoveredDeposit = _terrain.Grid.GetDepositById(depositId);
                }
            }
        }
    }

    private void TryMineHoveredDeposit()
    {
        if (HoveredDeposit == null) return;

        int gained = HoveredDeposit.Mine(1);
        if (gained <= 0) return;

        int total = _inventory.GetValueOrDefault(HoveredDeposit.Ore) + gained;
        _inventory[HoveredDeposit.Ore] = total;

        _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
        DepositMined?.Invoke(HoveredDeposit.Ore, gained, total);
    }

    private void UpdateCameraAndPosture(float dt)
    {
        float targetArm = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _currentArmLength = Mathf.Lerp(_currentArmLength, targetArm, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        _springArm.SpringLength = _currentArmLength;

        bool lowPosture = _isCrouching || _isSliding;
        float targetEyeY = lowPosture ? CrouchEyeHeight : StandEyeHeight;
        float targetShoulderX = _isThirdPerson ? 0.45f : 0.0f;

        Vector3 pivotPos = _headPivot.Position;
        pivotPos.X = Mathf.Lerp(pivotPos.X, targetShoulderX, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        pivotPos.Y = Mathf.Lerp(pivotPos.Y, targetEyeY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _headPivot.Position = pivotPos;

        float targetScaleY = _isSliding ? 0.55f : (_isCrouching ? 0.68f : 1.0f);
        Vector3 bodyScale = _visualBody.Scale;
        bodyScale.Y = Mathf.Lerp(bodyScale.Y, targetScaleY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _visualBody.Scale = bodyScale;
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
        else if (onFloor && !_isSliding)
        {
            float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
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
        if (_terrain?.Grid == null) return TerrainBiome.Plains;

        var (gx, gz) = _terrain.Grid.WorldToGrid(GlobalPosition.X, GlobalPosition.Z);
        if (!_terrain.Grid.InBounds(gx, gz)) return TerrainBiome.Plains;

        return _terrain.Grid.GetTile(gx, gz).Biome;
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

        Material mat = CharacterMaterial ?? CreateDefaultBodyMaterial();

        var meshInst = new MeshInstance3D
        {
            Name = "PillMesh",
            Mesh = BuildFacetedPillMesh(0.35f, 1.8f, 8),
            MaterialOverride = mat
        };
        _visualBody.AddChild(meshInst);
    }

    private static ArrayMesh BuildFacetedPillMesh(float radius, float totalHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        float cylHalf = Mathf.Max(0.01f, (totalHeight - 2.0f * radius) * 0.5f);
        float centerY = totalHeight * 0.5f;
        float topCylY = centerY + cylHalf;
        float botCylY = centerY - cylHalf;

        float capMidAngle = Mathf.Pi * 0.25f;
        float capMidR = Mathf.Cos(capMidAngle) * radius;
        float capMidOffset = Mathf.Sin(capMidAngle) * radius;

        Vector3 topApex = new(0.0f, topCylY + radius, 0.0f);
        Vector3 botApex = new(0.0f, botCylY - radius, 0.0f);

        Color bodyColor = new(0.72f, 0.70f, 0.64f);
        Color capColor = new(0.64f, 0.62f, 0.56f);

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            float c0 = Mathf.Cos(a0);
            float s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1);
            float s1 = Mathf.Sin(a1);

            Vector3 t0 = new(c0 * radius, topCylY, s0 * radius);
            Vector3 t1 = new(c1 * radius, topCylY, s1 * radius);
            Vector3 b0 = new(c0 * radius, botCylY, s0 * radius);
            Vector3 b1 = new(c1 * radius, botCylY, s1 * radius);

            Vector3 tm0 = new(c0 * capMidR, topCylY + capMidOffset, s0 * capMidR);
            Vector3 tm1 = new(c1 * capMidR, topCylY + capMidOffset, s1 * capMidR);
            Vector3 bm0 = new(c0 * capMidR, botCylY - capMidOffset, s0 * capMidR);
            Vector3 bm1 = new(c1 * capMidR, botCylY - capMidOffset, s1 * capMidR);

            AddFacetQuad(st, t1, t0, b0, b1, bodyColor);
            AddFacetQuad(st, tm1, tm0, t0, t1, capColor);
            AddFacetTri(st, topApex, tm0, tm1, capColor);
            AddFacetQuad(st, b1, b0, bm0, bm1, capColor);
            AddFacetTri(st, bm1, bm0, botApex, capColor);
        }

        return st.Commit();
    }

    private static void AddFacetQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddFacetTri(st, a, b, c, color);
        AddFacetTri(st, a, c, d, color);
    }

    private static void AddFacetTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    private static ShaderMaterial CreateDefaultBodyMaterial()
    {
        var shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        return new ShaderMaterial { Shader = shader };
    }
}
