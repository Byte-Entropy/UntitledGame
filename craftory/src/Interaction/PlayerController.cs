using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

public partial class PlayerController : CharacterBody3D
{
    [Export] public float WalkSpeed { get; set; } = 7.0f;
    [Export] public float SprintSpeed { get; set; } = 12.5f;
    [Export] public float Acceleration { get; set; } = 12.0f;
    [Export] public float JumpVelocity { get; set; } = 6.0f;
    [Export] public float Gravity { get; set; } = 16.0f;
    [Export] public float MouseSensitivity { get; set; } = 0.0026f;
    [Export] public float FallRespawnY { get; set; } = -20.0f;
    [Export] public float WalkStepDistance { get; set; } = 2.1f;
    [Export] public float SprintStepDistance { get; set; } = 2.75f;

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
    private FootstepPlayer _footsteps = null!;
    private WorldTerrainView? _terrain;

    private bool _isThirdPerson;
    private float _pitch;
    private float _currentArmLength;
    private Vector3 _spawnPosition;
    private float _stepDistanceAccum;
    private bool _wasOnFloor;

    public override void _Ready()
    {
        _isThirdPerson = StartInThirdPerson;
        _currentArmLength = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _spawnPosition = GlobalPosition;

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
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.V)
            {
                _isThirdPerson = !_isThirdPerson;
                UpdateBodyVisibility();
            }
            else if (key.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                    ? Input.MouseModeEnum.Visible
                    : Input.MouseModeEnum.Captured;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left && Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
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

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 vel = Velocity;

        if (!IsOnFloor())
        {
            vel.Y -= Gravity * dt;
        }
        else if (Input.IsKeyPressed(Key.Space))
        {
            vel.Y = JumpVelocity;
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
        float speed = Input.IsKeyPressed(Key.Shift) ? SprintSpeed : WalkSpeed;

        Vector3 targetHoriz = wishDir * speed;
        vel.X = Mathf.Lerp(vel.X, targetHoriz.X, Mathf.Clamp(Acceleration * dt, 0f, 1f));
        vel.Z = Mathf.Lerp(vel.Z, targetHoriz.Z, Mathf.Clamp(Acceleration * dt, 0f, 1f));

        Velocity = vel;
        MoveAndSlide();

        UpdateFootsteps(dt, Input.IsKeyPressed(Key.Shift));

        if (GlobalPosition.Y < FallRespawnY)
        {
            Respawn();
        }

        float targetArm = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _currentArmLength = Mathf.Lerp(_currentArmLength, targetArm, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        _springArm.SpringLength = _currentArmLength;

        float targetShoulderX = _isThirdPerson ? 0.45f : 0.0f;
        Vector3 pivotPos = _headPivot.Position;
        pivotPos.X = Mathf.Lerp(pivotPos.X, targetShoulderX, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        _headPivot.Position = pivotPos;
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
        else if (onFloor)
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
        if (_terrain?.Grid == null) return TerrainBiome.Meadow;

        var (gx, gz) = _terrain.Grid.WorldToGrid(GlobalPosition.X, GlobalPosition.Z);
        if (!_terrain.Grid.InBounds(gx, gz)) return TerrainBiome.Meadow;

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
        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") != null) return;

        var shape = new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Position = new Vector3(0.0f, 0.9f, 0.0f),
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }
        };
        AddChild(shape);
    }

    private void BuildCameraRig()
    {
        _headPivot = new Node3D
        {
            Name = "HeadPivot",
            Position = new Vector3(0.0f, 1.55f, 0.0f)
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
