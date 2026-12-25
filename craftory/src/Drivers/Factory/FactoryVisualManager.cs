using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Read-only visual bridge between SimulationWorld and Godot 3D nodes.
 * Drives distance-culled machine animations (only when State == Working), MultiMesh belt items,
 * pipe fluid cores + X-ray cutaway, optical laser beams + LOS raycasts, pylon slack cables,
 * and owns CompanionDog, FruitBushManager, BiomeWildlifeManager,
 * and IndustrialAudioManager.
 */
public partial class FactoryVisualManager : Node3D
{
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public float AnimateLodDistance { get; set; } = 42.0f;
    [Export] public float VisualCullDistance { get; set; } = 122.0f;
    [Export] public float BeltItemRenderDistance { get; set; } = 98.0f;

    private const int MaxInstancesPerSilhouette = 2048;

    private static readonly StringName FluidXRayPosParam = new("fluid_xray_pos");
    private static readonly StringName ColliderKey = new("collider");
    private static readonly StringName PositionKey = new("position");
    private static readonly StringName StructureIdMeta = new("structure_id");

    private static readonly NodePath FluidCorePath = new("FluidCore");
    private static readonly NodePath MachineVisualPath = new("MachineVisual");
    private static readonly NodePath StatusLightPath = new("StatusLight");
    private static readonly NodePath PistonPath = new("Piston");
    private static readonly NodePath DrillHeadPath = new("DrillHead");
    private static readonly NodePath FlywheelPath = new("Flywheel");
    private static readonly NodePath RotaryDrillPath = new("RotaryDrill");
    private static readonly NodePath LaserBeamPath = new("LaserBeam");
    private static readonly NodePath PressureNeedlePath = new("PressureNeedle");
    private static readonly NodePath BoilerFluidCorePath = new("BoilerFluidCore");
    private static readonly NodePath PumpPlungerPath = new("PumpPlunger");
    private static readonly NodePath TowerFluidCorePath = new("TowerFluidCore");
    private static readonly NodePath SolderArmPath = new("SolderArm");
    private static readonly NodePath FireboxEmissivePath = new("FireboxEmissive");
    private static readonly NodePath TurbineRotorPath = new("TurbineRotor");
    private static readonly NodePath PowerIndicatorPath = new("PowerIndicator");
    private static readonly NodePath PortalFieldPath = new("PortalField");
    private static readonly NodePath ValveWheelPath = new("ValveWheel");
    private static readonly NodePath MixerDrumPath = new("MixerDrum");
    private static readonly NodePath PumpArmPath = new("PumpArm");
    private static readonly NodePath FlareFlamePath = new("FlareFlame");
    private static readonly NodePath ChimneySteamPuffsPath = new("ChimneySteamPuffs");

    /*
     * Cached animated child nodes and status-light state for a single placed machine,
     * populated once on first visit to avoid per-frame scene tree lookups.
     */
    private sealed class MachineVisualCache
    {
        public Node3D? Visual;
        public StandardMaterial3D? StatusLightMat;
        public bool HasStatus;
        public MachineState LastState;
        public bool LastPowered;
        public bool LastDrawsPower;

        public Node3D? Piston;
        public Node3D? DrillHead;
        public Node3D? Flywheel;
        public Node3D? RotaryDrill;
        public MeshInstance3D? LaserBeam;
        public Node3D? PressureNeedle;
        public Node3D? BoilerFluidCore;
        public Node3D? PumpPlunger;
        public Node3D? TowerFluidCore;
        public Node3D? SolderArm;
        public MeshInstance3D? FireboxEmissive;
        public Node3D? TurbineRotor;
        public MeshInstance3D? PowerIndicator;
        public MeshInstance3D? PortalField;
        public Node3D? ValveWheel;
        public Node3D? MixerDrum;
        public Node3D? PumpArm;
        public MeshInstance3D? FlareFlame;
        public Node3D? ChimneySteamPuffs;
        public (MeshInstance3D Puff, StandardMaterial3D? Mat)[]? ChimneyPuffs;
    }

    private SimulationRunner? _simRunner;
    private Node3D? _player;
    private BuildController? _buildController;
    private PhysicsRayQueryParameters3D? _rayQuery;
    private IndustrialAudioManager _audio = null!;
    public CompanionDog? Dog { get; private set; }
    public FruitBushManager? Bushes { get; private set; }
    public BiomeWildlifeManager? Wildlife { get; private set; }

    private readonly MultiMesh[] _itemMultiMeshes = new MultiMesh[5];
    private readonly List<(Transform3D xform, Color color)>[] _itemScratch = new List<(Transform3D, Color)>[5];

    private readonly Dictionary<int, Node3D> _machineNodes = new();
    private readonly Dictionary<int, MachineVisualCache> _machineCaches = new();
    private readonly Dictionary<int, Node3D> _pipeNodes = new();
    private readonly Dictionary<int, MeshInstance3D?> _pipeFluidCores = new();
    private readonly Dictionary<ItemId, StandardMaterial3D> _fluidMaterials = new();
    private readonly Dictionary<long, (MeshInstance3D mesh, Vector3 a, Vector3 b, bool clear, bool energized)> _laserBeams = new();
    private readonly Dictionary<long, MeshInstance3D> _pylonCables = new();
    private Node3D _laserBeamsRoot = null!;
    private Node3D _pylonCablesRoot = null!;
    private StandardMaterial3D _laserActiveMat = null!;
    private StandardMaterial3D _laserStandbyMat = null!;
    private StandardMaterial3D _laserBlockedMat = null!;
    private StandardMaterial3D _cablePoweredMat = null!;
    private StandardMaterial3D _cableIdleMat = null!;
    private float _laserLosTimer;
    private float _animTime;
    private Vector3 _xrayPos = new(0.0f, -9999.0f, 0.0f);
    private bool _xrayActive;

    /*
     * Resolves scene references, spawns owned managers (audio, companion dog, berry bushes,
     * wildlife), wires HUD toasts, and allocates the 5 per-silhouette belt item MultiMeshes.
     */
    public override void _Ready()
    {
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<Node3D>(PlayerPath);
        _buildController = GetNodeOrNull<BuildController>("../BuildController");

        _audio = new IndustrialAudioManager { Name = "IndustrialAudioManager" };
        AddChild(_audio);

        PlayerController? pc = _player as PlayerController;
        WorldTerrainView? terrain = GetNodeOrNull<WorldTerrainView>("../WorldTerrain");
        Dog = new CompanionDog { Name = "CompanionDog" };
        Dog.Initialize(pc, terrain);
        AddChild(Dog);

        Bushes = new FruitBushManager { Name = "FruitBushManager" };
        Bushes.Initialize(pc, terrain);
        AddChild(Bushes);
        if (terrain != null) terrain.FootprintMasked += Bushes.CullUnderBox;

        Wildlife = new BiomeWildlifeManager { Name = "BiomeWildlifeManager" };
        Wildlife.Initialize(pc, terrain, Dog, Bushes);
        AddChild(Wildlife);

        Craftory.UI.InteractionHud? hud = GetNodeOrNull<Craftory.UI.InteractionHud>("../InteractionHud");
        if (hud != null)
        {
            Dog.DogToast += hud.ShowToast;
            Bushes.BushToast += hud.ShowToast;
            Wildlife.WildlifeToast += hud.ShowToast;
            if (terrain != null) terrain.WeatherToast += hud.ShowToast;
        }

        _laserBeamsRoot = new Node3D { Name = "OpticalLaserBeams" };
        AddChild(_laserBeamsRoot);
        _pylonCablesRoot = new Node3D { Name = "PylonSlackCables" };
        AddChild(_pylonCablesRoot);
        _laserActiveMat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.22f, 0.94f, 1.0f), 3.6f, 0.84f);
        _laserStandbyMat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.28f, 0.68f, 0.74f), 1.2f, 0.30f);
        _laserBlockedMat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.84f, 0.24f, 0.22f), 2.2f, 0.56f);
        _cablePoweredMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.20f, 0.22f),
            EmissionEnabled = true,
            Emission = new Color(0.45f, 0.34f, 0.14f),
            EmissionEnergyMultiplier = 0.55f,
            Roughness = 0.75f
        };
        _cableIdleMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.15f, 0.17f, 0.19f),
            Roughness = 0.88f
        };

        var worldShader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        var sharedItemMat = new ShaderMaterial { Shader = worldShader };

        for (int i = 0; i < 5; i++)
        {
            _itemScratch[i] = new List<(Transform3D, Color)>(256);

            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = PrefabRegistry.GetItemMesh((ItemSilhouette)i),
                InstanceCount = MaxInstancesPerSilhouette,
                VisibleInstanceCount = 0
            };
            _itemMultiMeshes[i] = mm;

            AddChild(new MultiMeshInstance3D
            {
                Name = $"BeltItems_{(ItemSilhouette)i}",
                Multimesh = mm,
                MaterialOverride = sharedItemMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    /*
     * Registers a placed machine's root Node3D for LOD culling, status lights, and animations.
     */
    public void TrackMachineVisual(int structureId, Node3D node)
    {
        _machineNodes[structureId] = node;
        _machineCaches.Remove(structureId);
    }

    /*
     * Stops tracking a demolished machine and releases its cached node refs and audio loop.
     */
    public void UntrackMachineVisual(int structureId)
    {
        _machineNodes.Remove(structureId);
        _machineCaches.Remove(structureId);
        _audio?.RemoveMachineLoop(structureId);
    }

    /*
     * Registers a placed spline pipe node for distance culling and inner FluidCore tinting.
     */
    public void TrackPipeVisual(int structureId, Node3D node)
    {
        _pipeNodes[structureId] = node;
        _pipeFluidCores.Remove(structureId);
    }

    /*
     * Unregisters a demolished spline pipe node and clears its cached FluidCore reference.
     */
    public void UntrackPipeVisual(int structureId)
    {
        _pipeNodes.Remove(structureId);
        _pipeFluidCores.Remove(structureId);
    }

    /*
     * Reuses a single PhysicsRayQueryParameters3D instance to avoid per-frame allocations.
     */
    private PhysicsRayQueryParameters3D PrepareRayQuery(Vector3 from, Vector3 to)
    {
        if (_rayQuery == null)
        {
            _rayQuery = PhysicsRayQueryParameters3D.Create(from, to);
        }
        else
        {
            _rayQuery.From = from;
            _rayQuery.To = to;
        }
        return _rayQuery;
    }

    /*
     * Main-thread per-frame visual sync: updates machine LOD/animations, pipe fluid cores,
     * belt item MultiMeshes, fluid X-ray cutaway, optical laser beams, and pylon cables.
     */
    public override void _Process(double delta)
    {
        if (_simRunner == null) return;
        long t0 = FrameProfiler.Begin();

        float dt = (float)delta;
        _animTime += dt;

        Vector3 focus = _player != null ? _player.GlobalPosition : Vector3.Zero;

        UpdateMachineLodAndAnimations(dt, focus);
        UpdatePipeFluidVisuals(focus);
        RenderSplineBeltItems(focus);
        UpdateFluidXRayCutaway(dt);
        UpdateOpticalLaserBeams(dt);
        UpdatePylonSlackCables();
        FrameProfiler.EndFactoryVis(t0);
    }

    /*
     * Finds the closest unobstructed, energized optical laser beam within maxDist of
     * playerPos (used for laser-grapple / zipline interaction) and outputs its endpoints.
     */
    public bool TryFindNearestActiveLaserBeam(Vector3 playerPos, float maxDist, out Vector3 a, out Vector3 b)
    {
        a = Vector3.Zero;
        b = Vector3.Zero;
        float bestDistSq = maxDist * maxDist;
        bool found = false;

        foreach (var entry in _laserBeams.Values)
        {
            if (!entry.clear || !entry.energized) continue;
            Vector3 ab = entry.b - entry.a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1.0f) continue;
            float t = Mathf.Clamp((playerPos - entry.a).Dot(ab) / lenSq, 0.0f, 1.0f);
            Vector3 closest = entry.a + ab * t;
            float dSq = closest.DistanceSquaredTo(playerPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                a = entry.a;
                b = entry.b;
                found = true;
            }
        }
        return found;
    }


    /*
     * Samples all SplineBelts within BeltItemRenderDistance, buckets items by ItemSilhouette
     * into scratch lists, and uploads transforms/colors to the 5 belt-item MultiMeshes.
     */
    private void RenderSplineBeltItems(Vector3 focus)
    {
        for (int i = 0; i < 5; i++) _itemScratch[i].Clear();

        float maxDistSq = BeltItemRenderDistance * BeltItemRenderDistance;

        foreach (SplineBelt belt in _simRunner!.World.SplineBelts.Values)
        {
            if (belt.Items.Count == 0) continue;

            Vector3 midPos = new(
                (belt.Spline.P0x + belt.Spline.P1x) * 0.5f,
                (belt.Spline.P0y + belt.Spline.P1y) * 0.5f,
                (belt.Spline.P0z + belt.Spline.P1z) * 0.5f
            );
            if (midPos.DistanceSquaredTo(focus) > maxDistSq) continue;

            for (int i = 0; i < belt.Items.Count; i++)
            {
                SplineBeltItem slot = belt.Items[i];
                SplineSample sample = belt.Spline.SampleAtDistance(slot.Distance);

                Vector3 pos = new(sample.X, sample.Y + 0.19f, sample.Z);
                Vector3 fwd = new Vector3(sample.Tx, sample.Ty, sample.Tz).Normalized();
                Vector3 right = fwd.Cross(Vector3.Up).Normalized();
                if (right.LengthSquared() < 0.001f) right = Vector3.Right;
                Vector3 up = right.Cross(fwd).Normalized();

                Basis rot = new(right, up, -fwd);
                int kindIdx = (int)ItemCatalog.GetMeshKind(slot.Item);
                var (r, g, b) = ItemCatalog.GetColorRgb(slot.Item);
                _itemScratch[kindIdx].Add((new Transform3D(rot, pos), new Color(r, g, b)));
            }
        }

        for (int i = 0; i < 5; i++)
        {
            var list = _itemScratch[i];
            int count = Mathf.Min(list.Count, MaxInstancesPerSilhouette);
            MultiMesh mm = _itemMultiMeshes[i];
            mm.VisibleInstanceCount = count;

            for (int j = 0; j < count; j++)
            {
                mm.SetInstanceTransform(j, list[j].xform);
                mm.SetInstanceColor(j, list[j].color);
            }
        }
    }
}
