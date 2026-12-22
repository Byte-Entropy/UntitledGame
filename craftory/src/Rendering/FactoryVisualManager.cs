using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public partial class FactoryVisualManager : Node3D
{
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public float AnimateLodDistance { get; set; } = 42.0f;
    [Export] public float VisualCullDistance { get; set; } = 122.0f;
    [Export] public float BeltItemRenderDistance { get; set; } = 98.0f;

    private const int MaxInstancesPerSilhouette = 2048;

    private SimulationRunner? _simRunner;
    private Node3D? _player;
    private IndustrialAudioManager _audio = null!;
    public CompanionDog? Dog { get; private set; }
    public BiomeWildlifeManager? Wildlife { get; private set; }

    private readonly MultiMesh[] _itemMultiMeshes = new MultiMesh[5];
    private readonly List<(Transform3D xform, Color color)>[] _itemScratch = new List<(Transform3D, Color)>[5];

    private readonly Dictionary<int, Node3D> _machineNodes = new();
    private readonly Dictionary<int, Node3D> _pipeNodes = new();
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

    public override void _Ready()
    {
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<Node3D>(PlayerPath);

        _audio = new IndustrialAudioManager { Name = "IndustrialAudioManager" };
        AddChild(_audio);

        PlayerController? pc = _player as PlayerController;
        WorldTerrainView? terrain = GetNodeOrNull<WorldTerrainView>("../WorldTerrain");
        Dog = new CompanionDog { Name = "CompanionDog" };
        Dog.Initialize(pc, terrain);
        AddChild(Dog);

        Wildlife = new BiomeWildlifeManager { Name = "BiomeWildlifeManager" };
        Wildlife.Initialize(pc, terrain, Dog);
        AddChild(Wildlife);

        Craftory.UI.InteractionHud? hud = GetNodeOrNull<Craftory.UI.InteractionHud>("../InteractionHud");
        if (hud != null) Dog.DogToast += hud.ShowToast;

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

    public void TrackMachineVisual(int structureId, Node3D node) => _machineNodes[structureId] = node;

    public void UntrackMachineVisual(int structureId)
    {
        _machineNodes.Remove(structureId);
        _audio?.RemoveMachineLoop(structureId);
    }

    public void TrackPipeVisual(int structureId, Node3D node) => _pipeNodes[structureId] = node;

    public void UntrackPipeVisual(int structureId) => _pipeNodes.Remove(structureId);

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

    private void UpdateOpticalLaserBeams(float dt)
    {
        _laserLosTimer += dt;
        if (_laserLosTimer < 0.22f || _simRunner == null) return;
        _laserLosTimer = 0.0f;

        var relays = new List<FactoryMachine>();
        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind == MachineKind.LaserRelay) relays.Add(m);
        }

        var activeKeys = new HashSet<long>();
        var space = GetWorld3D().DirectSpaceState;
        float maxRangeSq = PowerNetwork.LaserRelayRange * PowerNetwork.LaserRelayRange;

        for (int i = 0; i < relays.Count; i++)
        {
            for (int j = i + 1; j < relays.Count; j++)
            {
                FactoryMachine ra = relays[i];
                FactoryMachine rb = relays[j];
                Vector3 posA = new(ra.WorldX, ra.WorldY + 5.25f, ra.WorldZ);
                Vector3 posB = new(rb.WorldX, rb.WorldY + 5.25f, rb.WorldZ);
                Vector3 diff = posB - posA;
                float distSq = diff.LengthSquared();
                if (distSq > maxRangeSq || distSq < 4.0f) continue;

                long key = PowerNetwork.MakePairKey(ra.StructureId, rb.StructureId);
                activeKeys.Add(key);

                float dist = Mathf.Sqrt(distSq);
                Vector3 dir = diff / dist;
                Vector3 rayFrom = posA + dir * 1.45f;
                Vector3 rayTo = posB - dir * 1.45f;

                var query = PhysicsRayQueryParameters3D.Create(rayFrom, rayTo);
                var hit = space.IntersectRay(query);
                bool obstructed = false;
                Vector3 endPos = posB;
                if (hit.Count > 0)
                {
                    bool selfHit = false;
                    if (hit["collider"].Obj is Node col && col.HasMeta("structure_id"))
                    {
                        int sid = (int)col.GetMeta("structure_id");
                        if (sid == ra.StructureId || sid == rb.StructureId) selfHit = true;
                    }
                    if (!selfHit)
                    {
                        obstructed = true;
                        endPos = (Vector3)hit["position"];
                    }
                }

                _simRunner.World.Power.SetLaserLinkObstructed(ra.StructureId, rb.StructureId, obstructed);
                bool energized = !obstructed && (_simRunner.World.Power.IsMachinePowered(ra.StructureId) || _simRunner.World.Power.IsMachinePowered(rb.StructureId));

                if (!_laserBeams.TryGetValue(key, out var existing) || !IsInstanceValid(existing.mesh))
                {
                    var beamNode = new MeshInstance3D
                    {
                        Name = $"LaserBeam_{ra.StructureId}_{rb.StructureId}",
                        Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 1.0f, RadialSegments = 6 },
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    };
                    _laserBeamsRoot.AddChild(beamNode);
                    existing = (beamNode, posA, endPos, !obstructed, energized);
                }

                OrientBeamMesh(existing.mesh, posA, endPos, obstructed ? 0.07f : (energized ? 0.11f : 0.06f));
                existing.mesh.MaterialOverride = obstructed ? _laserBlockedMat : (energized ? _laserActiveMat : _laserStandbyMat);
                _laserBeams[key] = (existing.mesh, posA, endPos, !obstructed, energized);
            }
        }

        var stale = new List<long>();
        foreach (long k in _laserBeams.Keys)
        {
            if (!activeKeys.Contains(k)) stale.Add(k);
        }
        foreach (long k in stale)
        {
            if (IsInstanceValid(_laserBeams[k].mesh)) _laserBeams[k].mesh.QueueFree();
            _laserBeams.Remove(k);
        }
    }

    private void UpdatePylonSlackCables()
    {
        if (_simRunner == null || _laserLosTimer > 0.01f) return;

        var nodes = new List<FactoryMachine>();
        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind is MachineKind.PowerPylon or MachineKind.LaserRelay) nodes.Add(m);
        }

        var activeKeys = new HashSet<long>();
        float maxSq = PowerNetwork.PylonLinkRadius * PowerNetwork.PylonLinkRadius;

        for (int i = 0; i < nodes.Count; i++)
        {
            for (int j = i + 1; j < nodes.Count; j++)
            {
                FactoryMachine a = nodes[i];
                FactoryMachine b = nodes[j];
                if (a.Kind == MachineKind.LaserRelay && b.Kind == MachineKind.LaserRelay) continue;

                Vector3 pA = new(a.WorldX, a.WorldY + (a.Kind == MachineKind.PowerPylon ? 6.25f : 4.60f), a.WorldZ);
                Vector3 pB = new(b.WorldX, b.WorldY + (b.Kind == MachineKind.PowerPylon ? 6.25f : 4.60f), b.WorldZ);
                float dSq = pA.DistanceSquaredTo(pB);
                if (dSq > maxSq || dSq < 1.0f) continue;

                long key = PowerNetwork.MakePairKey(a.StructureId, b.StructureId);
                activeKeys.Add(key);
                bool powered = _simRunner.World.Power.IsMachinePowered(a.StructureId) || _simRunner.World.Power.IsMachinePowered(b.StructureId);

                if (!_pylonCables.TryGetValue(key, out MeshInstance3D? cable) || !IsInstanceValid(cable))
                {
                    cable = new MeshInstance3D
                    {
                        Name = $"PylonCable_{a.StructureId}_{b.StructureId}",
                        Mesh = BuildSlackCableMesh(pA, pB, 0.055f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    };
                    _pylonCablesRoot.AddChild(cable);
                    _pylonCables[key] = cable;
                }
                cable.MaterialOverride = powered ? _cablePoweredMat : _cableIdleMat;
            }
        }

        var stale = new List<long>();
        foreach (long k in _pylonCables.Keys)
        {
            if (!activeKeys.Contains(k)) stale.Add(k);
        }
        foreach (long k in stale)
        {
            if (IsInstanceValid(_pylonCables[k])) _pylonCables[k].QueueFree();
            _pylonCables.Remove(k);
        }
    }

    public static ArrayMesh BuildSlackCableMesh(Vector3 from, Vector3 to, float thickness)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color col = new(0.24f, 0.26f, 0.28f);
        const int segs = 10;
        float dist = from.DistanceTo(to);
        float sag = Mathf.Clamp(dist * 0.055f, 0.35f, 2.2f);
        Vector3 prev = from;
        for (int i = 1; i <= segs; i++)
        {
            float t = i / (float)segs;
            Vector3 p = from.Lerp(to, t);
            p.Y -= 4.0f * t * (1.0f - t) * sag;
            MeshBuilderUtil.AddStrut(st, prev, p, thickness, col);
            prev = p;
        }
        return st.Commit();
    }

    private static void OrientBeamMesh(MeshInstance3D mesh, Vector3 from, Vector3 to, float radius)
    {
        Vector3 diff = to - from;
        float len = diff.Length();
        if (len < 0.05f)
        {
            mesh.Visible = false;
            return;
        }
        mesh.Visible = true;
        Vector3 mid = (from + to) * 0.5f;
        Vector3 up = diff / len;
        Vector3 refAxis = Mathf.Abs(up.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 right = refAxis.Cross(up).Normalized();
        Vector3 fwd = up.Cross(right).Normalized();
        var basis = new Basis(right * radius * 10.0f, up * len, fwd * radius * 10.0f);
        mesh.GlobalTransform = new Transform3D(basis, mid);
    }

    private void UpdatePipeFluidVisuals(Vector3 focus)
    {
        float cullDistSq = VisualCullDistance * VisualCullDistance;
        foreach (var kvp in _pipeNodes)
        {
            Node3D node = kvp.Value;
            if (!IsInstanceValid(node)) continue;

            if (_simRunner!.World.SplinePipes.TryGetValue(kvp.Key, out SplinePipe? pipe))
            {
                Vector3 mid = new(
                    (pipe.Spline.P0x + pipe.Spline.P1x) * 0.5f,
                    (pipe.Spline.P0y + pipe.Spline.P1y) * 0.5f,
                    (pipe.Spline.P0z + pipe.Spline.P1z) * 0.5f
                );
                bool vis = mid.DistanceSquaredTo(focus) <= cullDistSq;
                if (node.Visible != vis) node.Visible = vis;
                if (!vis) continue;

                if (node.GetNodeOrNull<MeshInstance3D>("FluidCore") is MeshInstance3D core)
                {
                    bool hasFluid = pipe.Fluid != ItemId.None && pipe.FillRatio > 0.02f;
                    core.Visible = hasFluid;
                    if (hasFluid)
                    {
                        core.MaterialOverride = GetFluidMaterial(pipe.Fluid);
                    }
                }
            }
        }
    }

    private void UpdateFluidXRayCutaway(float dt)
    {
        BuildController? builder = GetNodeOrNull<BuildController>("../BuildController");
        bool suppressForBuild = builder != null && (builder.IsBuildModeActive || builder.IsDismantleMode);

        if (!GameSettings.FluidXRayEnabled || suppressForBuild)
        {
            if (_xrayActive)
            {
                _xrayActive = false;
                _xrayPos = new Vector3(0.0f, -9999.0f, 0.0f);
                RenderingServer.GlobalShaderParameterSet("fluid_xray_pos", _xrayPos);
            }
            return;
        }

        Camera3D? cam = GetViewport().GetCamera3D();
        if (cam == null) return;

        Vector3 from = cam.GlobalPosition;
        Vector3 to = from + (-cam.GlobalBasis.Z) * 9.5f;
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

        bool hitFluidVessel = false;
        Vector3 targetPos = Vector3.Zero;

        if (hit.Count > 0 && hit["collider"].Obj is Node collider && collider.HasMeta("structure_id"))
        {
            int sid = (int)collider.GetMeta("structure_id");
            if (_simRunner != null)
            {
                if (_simRunner.World.SplinePipes.ContainsKey(sid))
                {
                    hitFluidVessel = true;
                }
                else if (_simRunner.World.Machines.TryGetValue(sid, out FactoryMachine? m) &&
                         (m.Kind == MachineKind.WaterBoiler || m.Kind == MachineKind.ChemicalReactor))
                {
                    hitFluidVessel = true;
                }
                else
                {
                    foreach (ConnectionPort p in _simRunner.World.Ports.AllPorts.Values)
                    {
                        if (p.OwnerStructureId == sid &&
                            (p.Type == PortType.PipeBi || p.Type == PortType.PipeIn || p.Type == PortType.PipeOut))
                        {
                            hitFluidVessel = true;
                            break;
                        }
                    }
                }
            }

            if (hitFluidVessel)
            {
                targetPos = (Vector3)hit["position"];
            }
        }

        if (hitFluidVessel)
        {
            _xrayPos = _xrayActive ? _xrayPos.Lerp(targetPos, Mathf.Min(1.0f, dt * 18.0f)) : targetPos;
            _xrayActive = true;
            RenderingServer.GlobalShaderParameterSet("fluid_xray_pos", _xrayPos);
        }
        else if (_xrayActive)
        {
            _xrayActive = false;
            _xrayPos = new Vector3(0.0f, -9999.0f, 0.0f);
            RenderingServer.GlobalShaderParameterSet("fluid_xray_pos", _xrayPos);
        }
    }

    private void UpdateMachineLodAndAnimations(float dt, Vector3 focus)
    {
        float animDistSq = AnimateLodDistance * AnimateLodDistance;
        float cullDistSq = VisualCullDistance * VisualCullDistance;

        foreach (var kvp in _machineNodes)
        {
            if (!_simRunner!.World.Machines.TryGetValue(kvp.Key, out FactoryMachine? m)) continue;
            Node3D node = kvp.Value;
            if (!IsInstanceValid(node)) continue;

            float distSq = node.GlobalPosition.DistanceSquaredTo(focus);
            bool visible = distSq <= cullDistSq;
            if (node.Visible != visible) node.Visible = visible;
            if (!visible) continue;

            UpdateStatusLight(node, m);
            bool working = m.State == MachineState.Working;
            _audio.SyncMachineLoop(kvp.Key, m.Kind, node.GlobalPosition, working, distSq);
            if (distSq > animDistSq) continue;

            AnimateMachineNode(node, m, working, dt);
        }
    }

    private StandardMaterial3D GetFluidMaterial(ItemId fluid)
    {
        if (_fluidMaterials.TryGetValue(fluid, out StandardMaterial3D? cached)) return cached;

        var (r, g, b) = ItemCatalog.GetColorRgb(fluid);
        Color col = new(r, g, b);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = col,
            EmissionEnabled = true,
            Emission = col,
            EmissionEnergyMultiplier = fluid == ItemId.Steam ? 1.15f : 0.75f,
            Roughness = 0.25f
        };
        _fluidMaterials[fluid] = mat;
        return mat;
    }

    private static void UpdateStatusLight(Node3D root, FactoryMachine m)
    {
        if (root.GetNodeOrNull<Node3D>("MachineVisual")?.GetNodeOrNull<MeshInstance3D>("StatusLight") is not MeshInstance3D light)
        {
            return;
        }
        if (light.MaterialOverride is not StandardMaterial3D mat) return;

        Color col = (m.PowerDrawMw > 0.0f && !m.IsPowered)
            ? new Color(0.76f, 0.34f, 1.0f)
            : m.State switch
            {
                MachineState.Working => new Color(0.24f, 0.94f, 0.44f),
                MachineState.Blocked => new Color(0.96f, 0.68f, 0.20f),
                MachineState.Starved => new Color(0.96f, 0.24f, 0.22f),
                _ => new Color(0.36f, 0.40f, 0.42f)
            };

        mat.AlbedoColor = col;
        mat.Emission = col;
        mat.EmissionEnergyMultiplier = m.State == MachineState.Idle ? 0.5f : 2.1f;
    }

    private void AnimateMachineNode(Node3D root, FactoryMachine m, bool working, float dt)
    {
        Node3D? visual = root.GetNodeOrNull<Node3D>("MachineVisual");
        if (visual == null) return;

        switch (m.Kind)
        {
            case MachineKind.SteamMiner:
                if (working)
                {
                    if (visual.GetNodeOrNull<Node3D>("Piston") is Node3D piston)
                    {
                        Vector3 p = piston.Position;
                        p.Y = 2.35f + Mathf.Sin(_animTime * 9.0f) * 0.24f;
                        piston.Position = p;
                        piston.GetNodeOrNull<Node3D>("DrillHead")?.RotateY(6.0f * dt);
                    }
                    visual.GetNodeOrNull<Node3D>("Flywheel")?.RotateX(5.5f * dt);
                }
                break;

            case MachineKind.ElectricMiner:
                if (working)
                {
                    visual.GetNodeOrNull<Node3D>("RotaryDrill")?.RotateY(9.0f * dt);
                }
                break;

            case MachineKind.LaserOpticMiner:
                if (visual.GetNodeOrNull<MeshInstance3D>("LaserBeam") is MeshInstance3D beam)
                {
                    beam.Visible = working;
                    if (working)
                    {
                        float s = 0.92f + Mathf.Sin(_animTime * 18.0f) * 0.12f;
                        beam.Scale = new Vector3(s, 1.0f, s);
                    }
                }
                break;

            case MachineKind.WaterBoiler:
                if (visual.GetNodeOrNull<Node3D>("PressureNeedle") is Node3D needle)
                {
                    float targetAngle = Mathf.Lerp(0.95f, -0.95f, m.BoilerPressure);
                    needle.Rotation = new Vector3(0.0f, 0.0f, targetAngle);
                }
                if (visual.GetNodeOrNull<Node3D>("BoilerFluidCore") is Node3D fluidCore)
                {
                    float fill = m.FluidInputItem == ItemId.FreshWater ? Mathf.Clamp(m.FluidInputLevel, 0.0f, 1.0f) : 0.0f;
                    fluidCore.Visible = fill > 0.02f;
                    if (fluidCore.Visible)
                    {
                        fluidCore.Scale = new Vector3(1.0f, Mathf.Lerp(0.18f, 1.0f, fill), 1.0f);
                    }
                }
                break;

            case MachineKind.WaterPump:
                if (working && visual.GetNodeOrNull<Node3D>("PumpPlunger") is Node3D plunger)
                {
                    Vector3 pp = plunger.Position;
                    pp.Y = 3.10f + Mathf.Sin(_animTime * 8.0f) * 0.34f;
                    plunger.Position = pp;
                }
                break;

            case MachineKind.WaterTower:
                if (visual.GetNodeOrNull<Node3D>("TowerFluidCore") is Node3D towerCore)
                {
                    float fill = Mathf.Clamp(m.FluidStorageLevel, 0.0f, 1.0f);
                    towerCore.Visible = fill > 0.01f;
                    if (towerCore.Visible)
                    {
                        towerCore.Scale = new Vector3(1.0f, Mathf.Lerp(0.05f, 1.0f, fill), 1.0f);
                    }
                }
                break;

            case MachineKind.PcbAssembler:
                if (working && visual.GetNodeOrNull<Node3D>("SolderArm") is Node3D arm)
                {
                    arm.Rotation = new Vector3(0.0f, Mathf.Sin(_animTime * 3.5f) * 0.45f, 0.0f);
                }
                break;

            case MachineKind.ManualBloomery:
            case MachineKind.Smelter:
                if (visual.GetNodeOrNull<MeshInstance3D>("FireboxEmissive") is MeshInstance3D glow)
                {
                    glow.Visible = working;
                }
                break;

            case MachineKind.SteamTurbine:
                if (working && visual.GetNodeOrNull<Node3D>("TurbineRotor") is Node3D rotor)
                {
                    rotor.RotateZ(8.5f * dt);
                }
                break;

            case MachineKind.PowerPylon:
            case MachineKind.LaserRelay:
                if (visual.GetNodeOrNull<MeshInstance3D>("PowerIndicator") is MeshInstance3D ind)
                {
                    ind.Visible = working;
                }
                break;

            case MachineKind.PortalGate:
                if (visual.GetNodeOrNull<MeshInstance3D>("PortalField") is MeshInstance3D field)
                {
                    field.Visible = working;
                }
                break;

            case MachineKind.PipeValve:
                if (visual.GetNodeOrNull<Node3D>("ValveWheel") is Node3D wheel)
                {
                    float targetRot = m.ValveOpen ? 0.0f : Mathf.Pi * 0.5f;
                    wheel.Rotation = new Vector3(0.0f, Mathf.Lerp(wheel.Rotation.Y, targetRot, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f)), 0.0f);
                }
                break;
        }

        if (visual.GetNodeOrNull<Node3D>("ChimneySteamPuffs") is Node3D puffs)
        {
            puffs.Visible = working;
            if (working)
            {
                int count = puffs.GetChildCount();
                for (int i = 0; i < count; i++)
                {
                    if (puffs.GetChild(i) is MeshInstance3D puff)
                    {
                        float phase = ((_animTime * 0.58f + i / (float)Mathf.Max(count, 1)) % 1.0f);
                        float drift = phase * 0.55f;
                        puff.Position = new Vector3(
                            Mathf.Sin(_animTime * 1.4f + i * 2.1f) * (0.14f + drift),
                            phase * 4.2f,
                            Mathf.Cos(_animTime * 1.1f + i * 1.7f) * (0.12f + drift));
                        float sc = Mathf.Lerp(0.55f, 1.85f, phase);
                        puff.Scale = new Vector3(sc, sc * Mathf.Lerp(0.85f, 1.25f, phase), sc);
                        puff.Rotation = new Vector3(phase * 1.1f + i, _animTime * 0.45f + i * 1.3f, phase * 0.7f);

                        if (puff.MaterialOverride is StandardMaterial3D pMat)
                        {
                            float fadeIn = Mathf.Clamp(phase / 0.16f, 0.0f, 1.0f);
                            float fadeOut = 1.0f - Mathf.Clamp((phase - 0.38f) / 0.62f, 0.0f, 1.0f);
                            float alpha = fadeIn * fadeOut * 0.52f;
                            Color c = pMat.AlbedoColor;
                            c.A = alpha;
                            pMat.AlbedoColor = c;
                        }
                    }
                }
            }
        }
    }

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
