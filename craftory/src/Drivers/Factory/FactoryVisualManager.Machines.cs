using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * FactoryVisualManager.Machines.cs
 * Distance-culled machine animations (active-only when Working), status lights,
 * pipe fluid core visuals + X-ray cutaway, optical laser LOS beams, and pylon slack cables.
 */
public partial class FactoryVisualManager
{
    /*
     * Periodically (every ~0.22s) raycasts line-of-sight between pairs of LaserRelay
     * machines, updates PowerNetwork obstruction state, and spawns/orients beam meshes.
     */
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

                var query = PrepareRayQuery(rayFrom, rayTo);
                var hit = space.IntersectRay(query);
                bool obstructed = false;
                Vector3 endPos = posB;
                if (hit.Count > 0)
                {
                    bool selfHit = false;
                    if (hit[ColliderKey].Obj is Node col && col.HasMeta(StructureIdMeta))
                    {
                        int sid = (int)col.GetMeta(StructureIdMeta);
                        if (sid == ra.StructureId || sid == rb.StructureId) selfHit = true;
                    }
                    if (!selfHit)
                    {
                        obstructed = true;
                        endPos = (Vector3)hit[PositionKey];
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

    /*
     * Reconciles catenary slack power cables between nearby PowerPylon and LaserRelay
     * towers (excluding relay-to-relay optical links) and tints them by power state.
     */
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

    /*
     * Builds a 10-segment parabolic-sag cable ArrayMesh connecting world points from and to.
     */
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

    /*
     * Positions, aligns, and scales a unit-height CylinderMesh (radius ~0.09) so its +Y
     * axis spans from -> to with the requested visual radius.
     */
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

    /*
     * Distance-culls spline pipe nodes around focus and updates each visible pipe's
     * inner FluidCore mesh visibility and fluid-tinted material.
     */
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

                if (!_pipeFluidCores.TryGetValue(kvp.Key, out MeshInstance3D? core))
                {
                    core = node.GetNodeOrNull<MeshInstance3D>(FluidCorePath);
                    _pipeFluidCores[kvp.Key] = core;
                }
                if (core != null && IsInstanceValid(core))
                {
                    bool hasFluid = pipe.Fluid != ItemId.None && pipe.FillRatio > 0.02f;
                    if (core.Visible != hasFluid) core.Visible = hasFluid;
                    if (hasFluid)
                    {
                        StandardMaterial3D mat = GetFluidMaterial(pipe.Fluid);
                        if (!ReferenceEquals(core.MaterialOverride, mat))
                        {
                            core.MaterialOverride = mat;
                        }
                    }
                }
            }
        }
    }

    /*
     * Raycasts from the active camera to detect aimed fluid vessels/pipes and updates the
     * global fluid_xray_pos shader parameter so their outer casing cuts away smoothly.
     */
    private void UpdateFluidXRayCutaway(float dt)
    {
        BuildController? builder = _buildController;
        bool suppressForBuild = builder != null && (builder.IsBuildModeActive || builder.IsDismantleMode);

        if (!GameSettings.FluidXRayEnabled || suppressForBuild)
        {
            if (_xrayActive)
            {
                _xrayActive = false;
                _xrayPos = new Vector3(0.0f, -9999.0f, 0.0f);
                RenderingServer.GlobalShaderParameterSet(FluidXRayPosParam, _xrayPos);
            }
            return;
        }

        Camera3D? cam = GetViewport().GetCamera3D();
        if (cam == null) return;

        Vector3 from = cam.GlobalPosition;
        Vector3 to = from + (-cam.GlobalBasis.Z) * 9.5f;
        var query = PrepareRayQuery(from, to);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

        bool hitFluidVessel = false;
        Vector3 targetPos = Vector3.Zero;

        if (hit.Count > 0 && hit[ColliderKey].Obj is Node collider && collider.HasMeta(StructureIdMeta))
        {
            int sid = (int)collider.GetMeta(StructureIdMeta);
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
                targetPos = (Vector3)hit[PositionKey];
            }
        }

        if (hitFluidVessel)
        {
            _xrayPos = _xrayActive ? _xrayPos.Lerp(targetPos, Mathf.Min(1.0f, dt * 18.0f)) : targetPos;
            _xrayActive = true;
            RenderingServer.GlobalShaderParameterSet(FluidXRayPosParam, _xrayPos);
        }
        else if (_xrayActive)
        {
            _xrayActive = false;
            _xrayPos = new Vector3(0.0f, -9999.0f, 0.0f);
            RenderingServer.GlobalShaderParameterSet(FluidXRayPosParam, _xrayPos);
        }
    }

    /*
     * Distance-culls machine nodes, updates status indicator lights, syncs 3D audio loops,
     * and animates moving parts for machines within AnimateLodDistance.
     */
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

            if (!_machineCaches.TryGetValue(kvp.Key, out MachineVisualCache? cache))
            {
                cache = BuildMachineVisualCache(node, m.Kind);
                _machineCaches[kvp.Key] = cache;
            }

            UpdateStatusLight(cache, m);
            bool working = m.State == MachineState.Working;
            _audio.SyncMachineLoop(kvp.Key, m.Kind, node.GlobalPosition, working, distSq);
            if (distSq > animDistSq) continue;

            AnimateMachineNode(cache, m, working, dt);
        }
    }

    /*
     * Resolves and caches animated child node and material references for a machine prefab
     * once on first sight to avoid per-frame GetNode lookups.
     */
    private static MachineVisualCache BuildMachineVisualCache(Node3D root, MachineKind kind)
    {
        var cache = new MachineVisualCache();
        Node3D? visual = root.GetNodeOrNull<Node3D>(MachineVisualPath);
        cache.Visual = visual;
        if (visual == null) return cache;

        if (visual.GetNodeOrNull<MeshInstance3D>(StatusLightPath) is MeshInstance3D light)
        {
            cache.StatusLightMat = light.MaterialOverride as StandardMaterial3D;
        }

        switch (kind)
        {
            case MachineKind.SteamMiner:
                cache.Piston = visual.GetNodeOrNull<Node3D>(PistonPath);
                cache.DrillHead = cache.Piston?.GetNodeOrNull<Node3D>(DrillHeadPath);
                cache.Flywheel = visual.GetNodeOrNull<Node3D>(FlywheelPath);
                break;
            case MachineKind.ElectricMiner:
                cache.RotaryDrill = visual.GetNodeOrNull<Node3D>(RotaryDrillPath);
                break;
            case MachineKind.LaserOpticMiner:
                cache.LaserBeam = visual.GetNodeOrNull<MeshInstance3D>(LaserBeamPath);
                break;
            case MachineKind.WaterBoiler:
                cache.PressureNeedle = visual.GetNodeOrNull<Node3D>(PressureNeedlePath);
                cache.BoilerFluidCore = visual.GetNodeOrNull<Node3D>(BoilerFluidCorePath);
                break;
            case MachineKind.WaterPump:
                cache.PumpPlunger = visual.GetNodeOrNull<Node3D>(PumpPlungerPath);
                break;
            case MachineKind.WaterTower:
                cache.TowerFluidCore = visual.GetNodeOrNull<Node3D>(TowerFluidCorePath);
                break;
            case MachineKind.PcbAssembler:
                cache.SolderArm = visual.GetNodeOrNull<Node3D>(SolderArmPath);
                break;
            case MachineKind.ManualBloomery:
            case MachineKind.Smelter:
                cache.FireboxEmissive = visual.GetNodeOrNull<MeshInstance3D>(FireboxEmissivePath);
                break;
            case MachineKind.SteamTurbine:
                cache.TurbineRotor = visual.GetNodeOrNull<Node3D>(TurbineRotorPath);
                break;
            case MachineKind.PowerPylon:
            case MachineKind.LaserRelay:
                cache.PowerIndicator = visual.GetNodeOrNull<MeshInstance3D>(PowerIndicatorPath);
                break;
            case MachineKind.PortalGate:
                cache.PortalField = visual.GetNodeOrNull<MeshInstance3D>(PortalFieldPath);
                break;
            case MachineKind.PipeValve:
                cache.ValveWheel = visual.GetNodeOrNull<Node3D>(ValveWheelPath);
                break;
            case MachineKind.ConcreteMixer:
                cache.MixerDrum = visual.GetNodeOrNull<Node3D>(MixerDrumPath);
                break;
            case MachineKind.Pumpjack:
                cache.PumpArm = visual.GetNodeOrNull<Node3D>(PumpArmPath);
                break;
            case MachineKind.FlareStack:
                cache.FlareFlame = visual.GetNodeOrNull<MeshInstance3D>(FlareFlamePath);
                break;
        }

        Node3D? puffs = visual.GetNodeOrNull<Node3D>(ChimneySteamPuffsPath);
        cache.ChimneySteamPuffs = puffs;
        if (puffs != null)
        {
            int count = puffs.GetChildCount();
            var list = new List<(MeshInstance3D Puff, StandardMaterial3D? Mat)>(count);
            for (int i = 0; i < count; i++)
            {
                if (puffs.GetChild(i) is MeshInstance3D puff)
                {
                    list.Add((puff, puff.MaterialOverride as StandardMaterial3D));
                }
            }
            cache.ChimneyPuffs = list.ToArray();
        }

        return cache;
    }

    /*
     * Returns a cached emissive StandardMaterial3D tinted for the given fluid ItemId.
     */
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

    /*
     * Updates a machine's StatusLight material color and emission only when its operational
     * state or power status changes (purple=unpowered, green=working, amber=blocked, red=starved).
     */
    private static void UpdateStatusLight(MachineVisualCache cache, FactoryMachine m)
    {
        StandardMaterial3D? mat = cache.StatusLightMat;
        if (mat == null) return;

        bool drawsPower = m.PowerDrawMw > 0.0f;
        if (cache.HasStatus &&
            cache.LastState == m.State &&
            cache.LastPowered == m.IsPowered &&
            cache.LastDrawsPower == drawsPower)
        {
            return;
        }

        cache.HasStatus = true;
        cache.LastState = m.State;
        cache.LastPowered = m.IsPowered;
        cache.LastDrawsPower = drawsPower;

        Color col = (drawsPower && !m.IsPowered)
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

    /*
     * Drives per-machine-kind animations (pistons, drills, needles, fluid levels, rotors,
     * valves, emissives) and rising chimney steam puffs when the machine is working.
     */
    private void AnimateMachineNode(MachineVisualCache cache, FactoryMachine m, bool working, float dt)
    {
        if (cache.Visual == null) return;

        switch (m.Kind)
        {
            case MachineKind.SteamMiner:
                if (working)
                {
                    if (cache.Piston is Node3D piston)
                    {
                        Vector3 p = piston.Position;
                        p.Y = 2.35f + Mathf.Sin(_animTime * 9.0f) * 0.24f;
                        piston.Position = p;
                        cache.DrillHead?.RotateY(6.0f * dt);
                    }
                    cache.Flywheel?.RotateX(5.5f * dt);
                }
                break;

            case MachineKind.ElectricMiner:
                if (working)
                {
                    cache.RotaryDrill?.RotateY(9.0f * dt);
                }
                break;

            case MachineKind.LaserOpticMiner:
                if (cache.LaserBeam is MeshInstance3D beam)
                {
                    if (beam.Visible != working) beam.Visible = working;
                    if (working)
                    {
                        float s = 0.92f + Mathf.Sin(_animTime * 18.0f) * 0.12f;
                        beam.Scale = new Vector3(s, 1.0f, s);
                    }
                }
                break;

            case MachineKind.WaterBoiler:
                if (cache.PressureNeedle is Node3D needle)
                {
                    float targetAngle = Mathf.Lerp(0.95f, -0.95f, m.BoilerPressure);
                    needle.Rotation = new Vector3(0.0f, 0.0f, targetAngle);
                }
                if (cache.BoilerFluidCore is Node3D fluidCore)
                {
                    float fill = m.FluidInputItem == ItemId.FreshWater ? Mathf.Clamp(m.FluidInputLevel, 0.0f, 1.0f) : 0.0f;
                    bool vis = fill > 0.02f;
                    if (fluidCore.Visible != vis) fluidCore.Visible = vis;
                    if (vis)
                    {
                        fluidCore.Scale = new Vector3(1.0f, Mathf.Lerp(0.18f, 1.0f, fill), 1.0f);
                    }
                }
                break;

            case MachineKind.WaterPump:
                if (working && cache.PumpPlunger is Node3D plunger)
                {
                    Vector3 pp = plunger.Position;
                    pp.Y = 3.10f + Mathf.Sin(_animTime * 8.0f) * 0.34f;
                    plunger.Position = pp;
                }
                break;

            case MachineKind.WaterTower:
                if (cache.TowerFluidCore is Node3D towerCore)
                {
                    float fill = Mathf.Clamp(m.FluidStorageLevel, 0.0f, 1.0f);
                    bool vis = fill > 0.01f;
                    if (towerCore.Visible != vis) towerCore.Visible = vis;
                    if (vis)
                    {
                        towerCore.Scale = new Vector3(1.0f, Mathf.Lerp(0.05f, 1.0f, fill), 1.0f);
                    }
                }
                break;

            case MachineKind.PcbAssembler:
                if (working && cache.SolderArm is Node3D arm)
                {
                    arm.Rotation = new Vector3(0.0f, Mathf.Sin(_animTime * 3.5f) * 0.45f, 0.0f);
                }
                break;

            case MachineKind.ManualBloomery:
            case MachineKind.Smelter:
                if (cache.FireboxEmissive is MeshInstance3D glow && glow.Visible != working)
                {
                    glow.Visible = working;
                }
                break;

            case MachineKind.SteamTurbine:
                if (working && cache.TurbineRotor is Node3D rotor)
                {
                    rotor.RotateZ(8.5f * dt);
                }
                break;

            case MachineKind.PowerPylon:
            case MachineKind.LaserRelay:
                if (cache.PowerIndicator is MeshInstance3D ind && ind.Visible != working)
                {
                    ind.Visible = working;
                }
                break;

            case MachineKind.PortalGate:
                if (cache.PortalField is MeshInstance3D field && field.Visible != working)
                {
                    field.Visible = working;
                }
                break;

            case MachineKind.PipeValve:
                if (cache.ValveWheel is Node3D wheel)
                {
                    float targetRot = m.ValveOpen ? 0.0f : Mathf.Pi * 0.5f;
                    wheel.Rotation = new Vector3(0.0f, Mathf.Lerp(wheel.Rotation.Y, targetRot, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f)), 0.0f);
                }
                break;

            case MachineKind.ConcreteMixer:
                if (working && cache.MixerDrum is Node3D drum)
                {
                    drum.RotateZ(2.6f * dt);
                }
                break;

            case MachineKind.Pumpjack:
                if (working && cache.PumpArm is Node3D pumpArm)
                {
                    pumpArm.Rotation = new Vector3(Mathf.Sin(_animTime * 2.4f) * 0.32f, 0.0f, 0.0f);
                }
                break;

            case MachineKind.FlareStack:
                if (cache.FlareFlame is MeshInstance3D flame)
                {
                    if (flame.Visible != working) flame.Visible = working;
                    if (working)
                    {
                        float pulse = 0.88f + Mathf.Sin(_animTime * 9.5f) * 0.16f;
                        flame.Scale = new Vector3(1.0f, pulse, 1.0f);
                    }
                }
                break;
        }

        if (cache.ChimneySteamPuffs is Node3D puffs)
        {
            if (puffs.Visible != working) puffs.Visible = working;
            if (working && cache.ChimneyPuffs is { } puffArr)
            {
                int count = puffArr.Length;
                for (int i = 0; i < count; i++)
                {
                    (MeshInstance3D puff, StandardMaterial3D? pMat) = puffArr[i];
                    float phase = ((_animTime * 0.58f + i / (float)Mathf.Max(count, 1)) % 1.0f);
                    float drift = phase * 0.55f;
                    puff.Position = new Vector3(
                        Mathf.Sin(_animTime * 1.4f + i * 2.1f) * (0.14f + drift),
                        phase * 4.2f,
                        Mathf.Cos(_animTime * 1.1f + i * 1.7f) * (0.12f + drift));
                    float sc = Mathf.Lerp(0.55f, 1.85f, phase);
                    puff.Scale = new Vector3(sc, sc * Mathf.Lerp(0.85f, 1.25f, phase), sc);
                    puff.Rotation = new Vector3(phase * 1.1f + i, _animTime * 0.45f + i * 1.3f, phase * 0.7f);

                    if (pMat != null)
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
