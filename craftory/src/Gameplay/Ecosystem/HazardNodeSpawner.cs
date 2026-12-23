using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Spawns and animates pulsing crystal hazard turrets registered in SimulationWorld,
 * handling telegraph audio/glow, expanding shockwave rings, player damage, and destruction.
 */
public partial class HazardNodeSpawner : Node3D
{
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }

    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private PlayerController? _player;

    private readonly List<TurretVisual> _visuals = new();
    private AudioStream? _cueStream;

    /*
     * Binds a simulation HazardNode model to its scene nodes, materials, audio player, and HP.
     */
    private sealed class TurretVisual
    {
        public HazardNode Model = null!;
        public Node3D Root = null!;
        public MeshInstance3D Crystal = null!;
        public StandardMaterial3D CrystalMat = null!;
        public MeshInstance3D Ring = null!;
        public StandardMaterial3D RingMat = null!;
        public AudioStreamPlayer3D Audio = null!;
        public float PulseAnim;
        public int Hp = 3;
    }

    /*
     * Applies one hit to the hazard matching hazardId; removes it from the simulation
     * and scene tree when HP reaches zero. Returns true if destroyed.
     */
    public bool HitHazard(int hazardId)
    {
        for (int i = _visuals.Count - 1; i >= 0; i--)
        {
            TurretVisual tv = _visuals[i];
            if (tv.Model.Id != hazardId) continue;

            tv.Hp--;
            tv.Audio.Play();
            if (tv.Hp <= 0)
            {
                _simRunner?.World.RemoveHazard(hazardId);
                if (IsInstanceValid(tv.Root)) tv.Root.QueueFree();
                _visuals.RemoveAt(i);
                return true;
            }
            tv.CrystalMat.EmissionEnergyMultiplier = 3.2f;
            return false;
        }
        return false;
    }

    /*
     * Resolves exported node references, loads the audio cue, and defers turret spawning
     * until terrain and simulation nodes have finished initializing.
     */
    public override void _Ready()
    {
        if (TerrainPath != null && !TerrainPath.IsEmpty)
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<PlayerController>(PlayerPath);

        const string cuePath = "res://assets/audio/footsteps/double_jump.wav";
        if (ResourceLoader.Exists(cuePath))
        {
            _cueStream = GD.Load<AudioStream>(cuePath);
        }

        CallDeferred(MethodName.SpawnTestHazards);
    }

    /*
     * Instantiates the test hazard turrets at fixed offsets around the origin, sharing
     * procedural pedestal, crystal, and shockwave ring meshes across all instances.
     */
    private void SpawnTestHazards()
    {
        if (_terrain?.Generator == null || _simRunner == null) return;

        (float dx, float dz, int phase)[] offsets =
        {
            (0.0f, -26.0f, 0),
            (-32.0f, 14.0f, 7),
            (34.0f, -16.0f, 13),
            (-20.0f, 38.0f, 4)
        };

        var worldShader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        var baseMat = new ShaderMaterial { Shader = worldShader };
        ArrayMesh baseMesh = BuildPedestalMesh();
        ArrayMesh crystalMesh = BuildCrystalMesh();
        ArrayMesh ringMesh = BuildRingMesh();

        int id = 1;
        foreach (var (dx, dz, phase) in offsets)
        {
            float wx = dx;
            float wz = dz;
            float wy = _terrain.SampleHeightAtWorld(wx, wz);
            if (wy < _terrain.Generator.WaterLevel + 0.3f) wy = _terrain.Generator.WaterLevel + 0.3f;

            var model = new HazardNode(id++, wx, wy, wz, radius: 7.0f, damage: 18.0f, phaseOffsetTicks: phase);
            _simRunner.World.AddHazard(model);

            var root = new Node3D
            {
                Name = $"HazardTurret_{model.Id}",
                Position = new Vector3(wx, wy, wz)
            };

            root.AddChild(new MeshInstance3D
            {
                Mesh = baseMesh,
                MaterialOverride = baseMat
            });

            var colBody = new StaticBody3D { Name = "HazardCollider" };
            colBody.SetMeta("hazard_id", model.Id);
            colBody.AddChild(new CollisionShape3D
            {
                Position = new Vector3(0.0f, 1.3f, 0.0f),
                Shape = new CylinderShape3D { Radius = 0.95f, Height = 2.8f }
            });
            root.AddChild(colBody);

            var crystalMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.55f, 0.16f, 0.42f),
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.14f, 0.48f),
                EmissionEnergyMultiplier = 0.6f,
                Roughness = 0.45f
            };

            var crystal = new MeshInstance3D
            {
                Name = "CoreCrystal",
                Mesh = crystalMesh,
                MaterialOverride = crystalMat,
                Position = new Vector3(0.0f, 1.55f, 0.0f)
            };
            root.AddChild(crystal);

            var ringMat = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(0.98f, 0.28f, 0.24f, 0.0f)
            };

            var ring = new MeshInstance3D
            {
                Name = "ShockwaveRing",
                Mesh = ringMesh,
                MaterialOverride = ringMat,
                Position = new Vector3(0.0f, 0.35f, 0.0f),
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(ring);

            var body = new StaticBody3D { Name = "TurretCollider" };
            body.AddChild(new CollisionShape3D
            {
                Position = new Vector3(0.0f, 1.0f, 0.0f),
                Shape = new CylinderShape3D { Radius = 0.85f, Height = 2.0f }
            });
            root.AddChild(body);

            var audio = new AudioStreamPlayer3D
            {
                MaxDistance = 24.0f,
                VolumeDb = -6.0f
            };
            root.AddChild(audio);

            AddChild(root);

            var vis = new TurretVisual
            {
                Model = model,
                Root = root,
                Crystal = crystal,
                CrystalMat = crystalMat,
                Ring = ring,
                RingMat = ringMat,
                Audio = audio
            };

            model.TelegraphStarted += _ => OnTelegraphStarted(vis);
            model.PulseFired += _ => OnPulseFired(vis);
            _visuals.Add(vis);
        }
    }

    /*
     * Plays a high-pitched warning cue when a turret begins charging its pulse.
     */
    private void OnTelegraphStarted(TurretVisual vis)
    {
        if (_cueStream == null) return;
        vis.Audio.Stream = _cueStream;
        vis.Audio.PitchScale = 1.45f;
        vis.Audio.VolumeDb = -10.0f;
        vis.Audio.Play();
    }

    /*
     * Triggers the expanding shockwave ring, plays the discharge audio cue, and deals
     * radial damage to the player if within range and not in noclip mode.
     */
    private void OnPulseFired(TurretVisual vis)
    {
        vis.PulseAnim = 1.0f;
        vis.Ring.Visible = true;

        if (_cueStream != null)
        {
            vis.Audio.Stream = _cueStream;
            vis.Audio.PitchScale = 0.62f;
            vis.Audio.VolumeDb = -5.0f;
            vis.Audio.Play();
        }

        if (_player != null && !_player.IsNoclip)
        {
            Vector3 turretPos = vis.Root.GlobalPosition;
            Vector3 playerPos = _player.GlobalPosition;
            float dist = turretPos.DistanceTo(playerPos);
            if (dist <= vis.Model.Radius)
            {
                _player.TakeDamage(vis.Model.Damage);
            }
        }
    }

    /*
     * Rotates and scales each turret's core crystal based on telegraph progress and
     * animates any active shockwave ring expansion and alpha fade.
     */
    public override void _Process(double delta)
    {
        float dt = (float)delta;

        for (int i = 0; i < _visuals.Count; i++)
        {
            TurretVisual vis = _visuals[i];
            float spin = vis.Model.IsTelegraphing ? 5.2f : 1.4f;
            vis.Crystal.RotateY(spin * dt);

            float t = vis.Model.TelegraphProgress;
            vis.CrystalMat.EmissionEnergyMultiplier = Mathf.Lerp(0.45f, 4.2f, t);
            float crystalScale = 1.0f + t * 0.35f;
            vis.Crystal.Scale = Vector3.One * crystalScale;

            if (vis.PulseAnim > 0.0f)
            {
                vis.PulseAnim = Mathf.Max(0.0f, vis.PulseAnim - dt * 2.8f);
                float expand = 1.0f - vis.PulseAnim;
                float r = Mathf.Lerp(0.9f, vis.Model.Radius, expand);
                vis.Ring.Scale = new Vector3(r, 1.0f, r);
                vis.RingMat.AlbedoColor = new Color(0.98f, 0.28f, 0.24f, vis.PulseAnim * 0.65f);
                if (vis.PulseAnim <= 0.001f)
                {
                    vis.Ring.Visible = false;
                }
            }
        }
    }

    /*
     * Builds the flat-shaded hexagonal pedestal ArrayMesh shared by all hazard turrets.
     */
    private static ArrayMesh BuildPedestalMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color darkSteel = new(0.24f, 0.26f, 0.29f);
        Color accent = new(0.38f, 0.32f, 0.36f);

        AddCylinderFrustum(st, 0.0f, 0.95f, 0.90f, 0.52f, 6, darkSteel);
        AddCylinderFrustum(st, 0.95f, 1.15f, 0.56f, 0.42f, 6, accent);

        return st.Commit();
    }

    /*
     * Builds the flat-shaded 5-sided bipyramid core crystal ArrayMesh.
     */
    private static ArrayMesh BuildCrystalMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color c = new(0.88f, 0.24f, 0.54f);
        Vector3 top = new(0.0f, 0.65f, 0.0f);
        Vector3 bot = new(0.0f, -0.50f, 0.0f);
        const int sides = 5;
        const float r = 0.42f;

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;
            Vector3 p0 = new(Mathf.Cos(a0) * r, 0.0f, Mathf.Sin(a0) * r);
            Vector3 p1 = new(Mathf.Cos(a1) * r, 0.0f, Mathf.Sin(a1) * r);

            AddTri(st, top, p0, p1, c);
            AddTri(st, p1, p0, bot, c * 0.8f);
        }

        return st.Commit();
    }

    /*
     * Builds a unit-radius flat annulus ArrayMesh scaled radially during shockwave pulses.
     */
    private static ArrayMesh BuildRingMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        const int segs = 24;
        const float rIn = 0.86f;
        const float rOut = 1.0f;

        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.Tau;
            float a1 = ((i + 1) / (float)segs) * Mathf.Tau;

            Vector3 i0 = new(Mathf.Cos(a0) * rIn, 0.0f, Mathf.Sin(a0) * rIn);
            Vector3 o0 = new(Mathf.Cos(a0) * rOut, 0.0f, Mathf.Sin(a0) * rOut);
            Vector3 i1 = new(Mathf.Cos(a1) * rIn, 0.0f, Mathf.Sin(a1) * rIn);
            Vector3 o1 = new(Mathf.Cos(a1) * rOut, 0.0f, Mathf.Sin(a1) * rOut);

            AddTri(st, i0, o0, o1, Colors.White);
            AddTri(st, i0, o1, i1, Colors.White);
        }

        return st.Commit();
    }

    /*
     * Appends a capped polygonal frustum between heights y0 and y1 with radii r0 and r1.
     */
    private static void AddCylinderFrustum(SurfaceTool st, float y0, float y1, float r0, float r1, int sides, Color color)
    {
        Vector3 topCenter = new(0.0f, y1, 0.0f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            Vector3 b0 = new(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
            Vector3 b1 = new(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
            Vector3 t0 = new(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
            Vector3 t1 = new(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);

            AddTri(st, t1, t0, b0, color);
            AddTri(st, t1, b0, b1, color);
            AddTri(st, topCenter, t0, t1, color * 1.08f);
        }
    }

    /*
     * Emits a single flat-shaded vertex-colored triangle with a computed face normal.
     */
    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 n = (c - a).Cross(b - a).Normalized();
        st.SetNormal(n);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }
}
