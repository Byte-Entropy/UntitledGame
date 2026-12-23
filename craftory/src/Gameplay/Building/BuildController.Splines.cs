using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * BuildController.Splines.cs
 * Handles curved Hermite spline routing for conveyor belts and fluid pipes:
 * port-to-port snapping, auto-generated support poles, reverse levers, and
 * splicing inline addons (valves, splitters, mergers) onto existing splines.
 */
public partial class BuildController
{
    /*
     * Per-frame curved belt/pipe preview: snaps to compatible machine/pole ports (via look-ray cone or
     * hit-point radius), builds a CubicHermiteSpline from the start anchor, and renders the ghost mesh.
     */
    private void UpdateSplinePreview()
    {
        if (_player == null || _terrain?.Generator == null || _simRunner == null) return;

        bool isBelt = _selectedType == StructureType.Belt;
        Camera3D cam = _player.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 rayDir = -cam.GlobalTransform.Basis.Z;
        Vector3 end = origin + rayDir * BuildReach;
        var query = PreparePlayerRay(origin, end);

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        ConnectionPort? rayPort = FindPortNearLookRay(origin, rayDir, BuildReach, isBelt, _splineStartActive ? _splineStartPortId : -1);

        if (hit.Count == 0 && rayPort == null)
        {
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _previewSplineValid = false;
            return;
        }

        Vector3 hitPos = hit.Count > 0 ? hit[PositionKey].AsVector3() : new Vector3(rayPort!.X, rayPort.Y, rayPort.Z);
        ConnectionPort? snapped = rayPort ?? _simRunner.World.Ports.FindNearestCompatiblePort(
            hitPos.X, hitPos.Y, hitPos.Z,
            isBelt,
            lookingForEnd: _splineStartActive,
            maxRadius: PortSnapRadius,
            excludePortId: _splineStartPortId);

        Vector3 cursorPos;
        Vector3 cursorDir;
        if (snapped != null)
        {
            cursorPos = new Vector3(snapped.X, snapped.Y, snapped.Z);
            cursorDir = new Vector3(snapped.DirX, snapped.DirY, snapped.DirZ);
            _portHighlightMesh.Position = cursorPos;
            _portHighlightMesh.Visible = true;
        }
        else
        {
            _portHighlightMesh.Visible = false;
            float tile = _terrain.TileSize;
            bool gridless = Input.IsKeyPressed(Key.Alt);
            if (gridless)
            {
                cursorPos = hitPos + Vector3.Up * PoleHeightOffset;
            }
            else
            {
                var (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * tile;
                float wz = (gz + 0.5f) * tile;
                float groundY = Mathf.Max(hitPos.Y, _terrain.SampleHeightAtWorld(wx, wz));
                cursorPos = new Vector3(wx, groundY + PoleHeightOffset, wz);
            }

            Vector3 camFlat = -cam.GlobalTransform.Basis.Z;
            camFlat.Y = 0.0f;
            cursorDir = camFlat.LengthSquared() > 0.001f ? camFlat.Normalized() : Vector3.Forward;
        }

        _previewEndPortId = snapped?.PortId ?? -1;
        _previewEndPos = cursorPos;
        _previewEndDir = cursorDir;

        if (!_splineStartActive)
        {
            _splineGhost.Visible = false;
            _previewSpline = null;
            _previewSplineValid = true;
            return;
        }

        Vector3 startDir = _splineStartDir;
        Vector3 endDir = _previewEndDir;

        if (snapped != null && snapped.Type == PortType.Pole)
        {
            Vector3 toEnd = (_previewEndPos - _splineStartPos);
            toEnd.Y = 0.0f;
            endDir = toEnd.LengthSquared() > 0.01f ? toEnd.Normalized() : startDir;
        }
        else if (snapped != null && (snapped.Type == PortType.BeltIn || snapped.Type == PortType.PipeIn))
        {
            endDir = new Vector3(snapped.DirX, snapped.DirY, snapped.DirZ);
        }
        else if (snapped == null)
        {
            Vector3 toEnd = (_previewEndPos - _splineStartPos);
            toEnd.Y = 0.0f;
            endDir = toEnd.LengthSquared() > 0.01f ? toEnd.Normalized() : startDir;
        }

        if (_splineStartPortId > 0)
        {
            ConnectionPort? sp = _simRunner.World.Ports.GetPort(_splineStartPortId);
            if (sp != null && sp.Type == PortType.Pole)
            {
                Vector3 toEnd = (_previewEndPos - _splineStartPos);
                toEnd.Y = 0.0f;
                startDir = toEnd.LengthSquared() > 0.01f ? toEnd.Normalized() : startDir;
            }
        }

        _previewSpline = CubicHermiteSpline.FromEndpoints(
            _splineStartPos.X, _splineStartPos.Y, _splineStartPos.Z,
            startDir.X, startDir.Y, startDir.Z,
            _previewEndPos.X, _previewEndPos.Y, _previewEndPos.Z,
            endDir.X, endDir.Y, endDir.Z
        );

        _previewSplineValid = _previewSpline.IsValid();
        _splineGhost.Mesh = isBelt
            ? SplineLogisticsMeshBuilder.BuildBeltSplineMesh(_previewSpline)
            : SplineLogisticsMeshBuilder.BuildPipeSplineMesh(_previewSpline, includeIndicator: false);
        _splineGhost.MaterialOverride = _previewSplineValid ? _ghostValidMaterial : _ghostInvalidMaterial;
        _splineGhost.Visible = true;
    }

    /*
     * Two-click spline placement: first click anchors the start port (auto-spawning a SupportPole if
     * free-placed); second click consumes build cost, spawns an end pole if needed, and creates the spline.
     */
    private void HandleSplineClick()
    {
        if (_simRunner == null || _terrain?.Generator == null) return;

        if (!_splineStartActive)
        {
            int startPort = _previewEndPortId;
            Vector3 startPos = _previewEndPos;
            Vector3 startDir = _previewEndDir;
            _autoStartPoleId = -1;

            if (startPort < 0)
            {
                startPort = SpawnAutoSupportPole(startPos, startDir, out int poleStructId);
                _autoStartPoleId = poleStructId;
                ConnectionPort? created = _simRunner.World.Ports.GetPort(startPort);
                if (created != null) startPos = new Vector3(created.X, created.Y, created.Z);
            }

            _splineStartActive = true;
            _splineStartPortId = startPort;
            _splineStartPos = startPos;
            _splineStartDir = startDir;
            return;
        }

        if (_previewSpline == null || !_previewSplineValid) return;
        if (!TryConsumeBuildCost(_selectedType)) return;

        if (_autoStartPoleId > 0 && _placed.TryGetValue(_autoStartPoleId, out var startPoleEntry))
        {
            SplineSample s0 = _previewSpline.EvaluateAtT(0.0f);
            float startYaw = Mathf.Atan2(-s0.Tx, -s0.Tz);
            startPoleEntry.node.Rotation = new Vector3(0.0f, startYaw, 0.0f);
        }

        int endPort = _previewEndPortId;
        if (endPort < 0)
        {
            SplineSample s1 = _previewSpline.EvaluateAtT(1.0f);
            Vector3 endTan = new Vector3(s1.Tx, 0.0f, s1.Tz);
            endPort = SpawnAutoSupportPole(_previewEndPos, endTan.LengthSquared() > 0.001f ? endTan.Normalized() : _previewEndDir, out _);
        }

        SpawnSplineStructure(_selectedType, _previewSpline, _splineStartPortId, endPort);
        CancelAnchor();
    }

    /*
     * Spawns a SupportPole aligned to dir beneath topWorldPos (offset down by PoleHeightOffset),
     * culls grass, and registers its pole ConnectionPort. Returns the new port ID and structure ID.
     */
    private int SpawnAutoSupportPole(Vector3 topWorldPos, Vector3 dir, out int poleStructureId)
    {
        Vector3 basePos = new(topWorldPos.X, topWorldPos.Y - PoleHeightOffset, topWorldPos.Z);
        var (gx, gz) = _terrain!.WorldToGrid(basePos.X, basePos.Z);
        int yawSteps = DirToYawSteps(dir);
        var data = new PlacedStructure(_nextId++, StructureType.SupportPole, gx, gz, basePos.Y, yawSteps);
        Node3D root = BuildStructureNode(data, basePos);

        Vector3 flatDir = new(dir.X, 0.0f, dir.Z);
        if (flatDir.LengthSquared() > 0.001f)
        {
            float exactYaw = Mathf.Atan2(-flatDir.X, -flatDir.Z);
            root.Rotation = new Vector3(0.0f, exactYaw, 0.0f);
        }

        _structuresRoot.AddChild(root);
        _placed[data.Id] = (data, root);

        if (data.Type == StructureType.Floor)
        {
            _terrain?.CullGrassUnderBox(root.Position, _terrain.TileSize * 0.56f);
        }
        else if (PlacedStructure.IsMachine(data.Type) || PlacedStructure.IsRoutingBlock(data.Type))
        {
            Shape3D colShape = StructureMeshFactory.CreateColliderShape(data.Type, out _);
            float half = colShape is BoxShape3D box
                ? Mathf.Max(box.Size.X, box.Size.Z) * 0.55f
                : 2.0f;
            _terrain?.CullGrassUnderBox(root.Position, half);
        }
        poleStructureId = data.Id;
        return RegisterPortsFromPrefab(data.Id, root);
    }

    /*
     * Builds the 3D belt or fluid-pipe spline node (outer mesh, optional FluidCore mesh, segmented
     * colliders, and reverse lever for belts) and registers it with SimulationWorld and FactoryVisualManager.
     */
    private void SpawnSplineStructure(StructureType type, CubicHermiteSpline spline, int fromPortId, int toPortId)
    {
        bool isBelt = type == StructureType.Belt;
        var (gx, gz) = _terrain!.WorldToGrid(spline.P0x, spline.P0z);
        var data = new PlacedStructure(_nextId++, type, gx, gz, spline.P0y, 0);

        var root = new Node3D { Name = $"Spline_{data.Id}_{type}" };
        ArrayMesh mesh = isBelt
            ? SplineLogisticsMeshBuilder.BuildBeltSplineMesh(spline)
            : SplineLogisticsMeshBuilder.BuildPipeSplineMesh(spline);

        root.AddChild(new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = mesh,
            MaterialOverride = isBelt ? _beltMaterial : MeshBuilderUtil.LoadFluidShellMaterial()
        });

        if (!isBelt)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "FluidCore",
                Mesh = SplineLogisticsMeshBuilder.BuildPipeFluidCoreMesh(spline, new Color(0.22f, 0.74f, 0.88f)),
                MaterialOverride = _worldMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            });
        }

        SplineLogisticsMeshBuilder.AttachSplineColliders(root, spline, data.Id, isBelt);

        if (isBelt)
        {
            AttachSplineReverseLever(root, spline, data.Id);
            var simBelt = new SplineBelt(data.Id, spline, fromPortId, toPortId);
            _simRunner?.World.RegisterSplineBelt(simBelt);
        }
        else
        {
            var simPipe = new SplinePipe(data.Id, spline, fromPortId, toPortId);
            _simRunner?.World.RegisterSplinePipe(simPipe);
            _factoryVisuals?.TrackPipeVisual(data.Id, root);
        }

        _structuresRoot.AddChild(root);
        _placed[data.Id] = (data, root);

        if (data.Type == StructureType.Floor)
        {
            _terrain?.CullGrassUnderBox(root.Position, _terrain.TileSize * 0.56f);
        }
        else if (PlacedStructure.IsMachine(data.Type) || PlacedStructure.IsRoutingBlock(data.Type))
        {
            Shape3D colShape = StructureMeshFactory.CreateColliderShape(data.Type, out _);
            float half = colShape is BoxShape3D box
                ? Mathf.Max(box.Size.X, box.Size.Z) * 0.55f
                : 2.0f;
            _terrain?.CullGrassUnderBox(root.Position, half);
        }
    }

    /*
     * Places an interactive red lever alongside a belt's start segment with `belt_lever_id` metadata
     * so the player can click it to reverse belt flow direction.
     */
    private void AttachSplineReverseLever(Node3D root, CubicHermiteSpline spline, int structureId)
    {
        SplineSample start = spline.SampleAtDistance(Mathf.Min(1.0f, spline.TotalLength * 0.5f));
        Vector3 pos = new(start.X, start.Y, start.Z);
        Vector3 fwd = new Vector3(start.Tx, 0.0f, start.Tz).Normalized();
        Vector3 right = fwd.Cross(Vector3.Up).Normalized();
        if (right.LengthSquared() < 0.001f) right = Vector3.Right;

        var leverRoot = new Node3D
        {
            Name = "ReverseLever",
            Position = pos + right * 0.85f + Vector3.Up * 0.05f
        };
        leverRoot.AddChild(new MeshInstance3D { Mesh = _redLeverMesh, MaterialOverride = _worldMaterial });

        var leverBody = new StaticBody3D { Name = "LeverCollider" };
        leverBody.SetMeta("belt_lever_id", structureId);
        leverBody.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 0.25f, 0.0f),
            Shape = new BoxShape3D { Size = new Vector3(0.45f, 0.65f, 0.45f) }
        });
        leverRoot.AddChild(leverBody);
        root.AddChild(leverRoot);
    }

    /*
     * Reverses a placed SplineBelt's simulation direction in-place and rebuilds its visual mesh,
     * colliders, and lever. Invoked via PlayerController.BeltLeverPulled.
     */
    private void ReverseSplineBelt(int beltId)
    {
        if (_simRunner == null || !_simRunner.World.SplineBelts.TryGetValue(beltId, out SplineBelt? belt)) return;
        if (!_placed.TryGetValue(beltId, out var entry)) return;

        belt.ReverseInPlace();
        entry.node.QueueFree();

        var root = new Node3D { Name = $"Spline_{beltId}_Belt" };
        root.AddChild(new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = SplineLogisticsMeshBuilder.BuildBeltSplineMesh(belt.Spline),
            MaterialOverride = _beltMaterial
        });
        SplineLogisticsMeshBuilder.AttachSplineColliders(root, belt.Spline, beltId, isBelt: true);
        AttachSplineReverseLever(root, belt.Spline, beltId);

        _structuresRoot.AddChild(root);
        _placed[beltId] = (entry.data, root);
        ActionToast?.Invoke("Reversed Spline Belt");
    }


    /*
     * Returns true if addon can be spliced directly onto an existing belt (Splitter/Merger)
     * or fluid pipe (PipeValve/PipeJunction).
     */
    private static bool IsInlineAddonMatch(StructureType addon, StructureType target)
    {
        if (target == StructureType.Belt) return addon is StructureType.Splitter or StructureType.Merger;
        if (target == StructureType.FluidPipe) return addon is StructureType.PipeValve or StructureType.PipeJunction;
        return false;
    }

    /*
     * Samples the interior [15%..85%] of a spline to find the closest curve point to worldPos,
     * avoiding the extreme ends so inline addons leave enough room to re-link both halves.
     */
    private static SplineSample SampleClosestPointOnSpline(CubicHermiteSpline spline, Vector3 worldPos)
    {
        const int steps = 20;
        float bestSq = float.MaxValue;
        SplineSample best = spline.EvaluateAtT(0.5f);
        for (int i = 3; i <= steps - 3; i++)
        {
            SplineSample s = spline.EvaluateAtT(i / (float)steps);
            float dx = s.X - worldPos.X;
            float dy = s.Y - worldPos.Y;
            float dz = s.Z - worldPos.Z;
            float dSq = dx * dx + dy * dy + dz * dz;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = s;
            }
        }
        return best;
    }

    /*
     * Splices an inline addon (Splitter/Merger/Valve/Junction) onto an existing belt or pipe:
     * removes the old spline (preserving fluid or refunding belt items), spawns the addon, and
     * creates two new Hermite segments connecting the original endpoints to the addon's in/out ports.
     */
    private void SpawnAddonInlineOnSpline(PlacementCandidate c, int oldSplineId)
    {
        if (_simRunner == null || !_placed.TryGetValue(oldSplineId, out var oldEntry))
        {
            SpawnStructure(c);
            return;
        }

        bool isBelt = oldEntry.data.Type == StructureType.Belt;
        int fromPortId = -1;
        int toPortId = -1;
        CubicHermiteSpline? oldSpline = null;
        ItemId savedFluid = ItemId.None;
        float savedFill = 0.0f;
        var savedItems = new List<ItemId>();

        if (isBelt && _simRunner.World.SplineBelts.TryGetValue(oldSplineId, out SplineBelt? ob))
        {
            fromPortId = ob.FromPortId;
            toPortId = ob.ToPortId;
            oldSpline = ob.Spline;
            ob.ClearItems(savedItems);
        }
        else if (!isBelt && _simRunner.World.SplinePipes.TryGetValue(oldSplineId, out SplinePipe? op))
        {
            fromPortId = op.PortAId;
            toPortId = op.PortBId;
            oldSpline = op.Spline;
            savedFluid = op.Fluid;
            savedFill = op.FillRatio;
        }

        UnregisterSimulationEntity(oldEntry.data);
        oldEntry.node.QueueFree();
        _placed.Remove(oldSplineId);

        int addonId = _nextId;
        SpawnStructure(c);

        if (oldSpline == null) return;

        ConnectionPort? addonIn = null;
        ConnectionPort? addonOut = null;
        foreach (ConnectionPort p in _simRunner.World.Ports.AllPorts.Values)
        {
            if (p.OwnerStructureId != addonId) continue;
            if (isBelt)
            {
                if (p.Type == PortType.BeltIn && addonIn == null) addonIn = p;
                else if (p.Type == PortType.BeltOut && addonOut == null) addonOut = p;
            }
            else
            {
                if (p.Type == PortType.PipeIn && addonIn == null) addonIn = p;
                else if (p.Type == PortType.PipeOut && addonOut == null) addonOut = p;
                else if (p.Type == PortType.PipeBi)
                {
                    if (addonOut == null) addonOut = p;
                    else if (addonIn == null) addonIn = p;
                }
            }
        }

        if (addonIn == null || addonOut == null) return;

        SplineSample s0 = oldSpline.EvaluateAtT(0.0f);
        SplineSample s1 = oldSpline.EvaluateAtT(1.0f);
        Vector3 p0 = new(s0.X, s0.Y, s0.Z);
        Vector3 p1 = new(s1.X, s1.Y, s1.Z);
        Vector3 d0 = new Vector3(s0.Tx, s0.Ty, s0.Tz).Normalized();
        Vector3 d1 = new Vector3(s1.Tx, s1.Ty, s1.Tz).Normalized();
        Vector3 inPos = new(addonIn.X, addonIn.Y, addonIn.Z);
        Vector3 outPos = new(addonOut.X, addonOut.Y, addonOut.Z);

        // For bidirectional pipe ports, swap in/out if the first discovered port is actually closer to the start.
        if (p0.DistanceSquaredTo(outPos) < p0.DistanceSquaredTo(inPos) && addonIn.Type == PortType.PipeBi)
        {
            (addonIn, addonOut) = (addonOut, addonIn);
            (inPos, outPos) = (outPos, inPos);
        }

        StructureType splineType = isBelt ? StructureType.Belt : StructureType.FluidPipe;
        if (p0.DistanceTo(inPos) >= 0.45f)
        {
            int idA = _nextId;
            var curveA = CubicHermiteSpline.FromEndpoints(
                p0.X, p0.Y, p0.Z, d0.X, d0.Y, d0.Z,
                inPos.X, inPos.Y, inPos.Z, addonIn.DirX, addonIn.DirY, addonIn.DirZ);
            SpawnSplineStructure(splineType, curveA, fromPortId, addonIn.PortId);
            if (!isBelt && savedFluid != ItemId.None && _simRunner.World.SplinePipes.TryGetValue(idA, out SplinePipe? pa))
            {
                pa.Fluid = savedFluid;
                pa.FillRatio = savedFill;
            }
        }
        if (outPos.DistanceTo(p1) >= 0.45f)
        {
            int idB = _nextId;
            var curveB = CubicHermiteSpline.FromEndpoints(
                outPos.X, outPos.Y, outPos.Z, addonOut.DirX, addonOut.DirY, addonOut.DirZ,
                p1.X, p1.Y, p1.Z, d1.X, d1.Y, d1.Z);
            SpawnSplineStructure(splineType, curveB, addonOut.PortId, toPortId);
            if (!isBelt && savedFluid != ItemId.None && _simRunner.World.SplinePipes.TryGetValue(idB, out SplinePipe? pb))
            {
                pb.Fluid = savedFluid;
                pb.FillRatio = savedFill;
            }
        }

        for (int i = 0; i < savedItems.Count; i++) _player?.AddItem(savedItems[i], 1);
        ActionToast?.Invoke($"INSERTED {PlacedStructure.GetDisplayName(c.Valid ? _selectedType : StructureType.Floor).ToUpperInvariant()} INLINE");
    }


    /*
     * Aim-assist cone query: finds the closest unconnected compatible ConnectionPort (or any Pole)
     * within a 1.25m perpendicular radius of the camera look ray up to maxDist.
     */
    private ConnectionPort? FindPortNearLookRay(Vector3 origin, Vector3 rayDir, float maxDist, bool isBelt, int excludePortId)
    {
        if (_simRunner == null) return null;
        ConnectionPort? best = null;
        float bestPerpSq = 1.25f * 1.25f;

        foreach (ConnectionPort p in _simRunner.World.Ports.AllPorts.Values)
        {
            if (p.PortId == excludePortId) continue;
            bool compat = isBelt
                ? p.Type is PortType.BeltIn or PortType.BeltOut or PortType.Pole
                : p.Type is PortType.PipeIn or PortType.PipeOut or PortType.PipeBi or PortType.Pole;
            if (!compat) continue;
            if (p.Type != PortType.Pole && p.ConnectedSplineId > 0) continue;

            Vector3 pPos = new(p.X, p.Y, p.Z);
            Vector3 toP = pPos - origin;
            float proj = toP.Dot(rayDir);
            if (proj < 0.8f || proj > maxDist) continue;

            float perpSq = (toP - rayDir * proj).LengthSquared();
            if (perpSq < bestPerpSq)
            {
                bestPerpSq = perpSq;
                best = p;
            }
        }
        return best;
    }

    /*
     * Quantizes a world-space horizontal direction vector to the nearest 90-degree yaw step (0..3).
     */
    private static int DirToYawSteps(Vector3 dir)
    {
        if (Mathf.Abs(dir.Z) >= Mathf.Abs(dir.X)) return dir.Z <= 0.0f ? 0 : 2;
        return dir.X < 0.0f ? 1 : 3;
    }
}
