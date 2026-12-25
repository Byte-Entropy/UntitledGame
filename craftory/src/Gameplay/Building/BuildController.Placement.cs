using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * BuildController.Placement.cs
 * Handles grid/foundation/machine placement preview, multi-segment build modes
 * (horizontal, vertical, grid, diagonal stairs), ghost meshes, alignment guides,
 * pylon/laser range preview beams, and spawning concrete structure nodes.
 */
public partial class BuildController
{
    /*
     * Handles LMB in grid/machine placement mode: places immediately in Single mode (or splices
     * inline onto a hovered spline), or sets/commits the two-click anchor in multi-build modes.
     */
    private void HandlePrimaryClick()
    {
        if (_currentPreview.Count == 0) return;

        if (_buildMode == BuildMode.Single)
        {
            PlacementCandidate c = _currentPreview[0];
            if (c.Valid && TryConsumeBuildCost(_selectedType))
            {
                if (_inlineTargetSplineId > 0) SpawnAddonInlineOnSpline(c, _inlineTargetSplineId);
                else SpawnStructure(c);
            }
            return;
        }

        if (!_anchorActive)
        {
            PlacementCandidate first = _currentPreview[0];
            if (!first.Valid) return;
            _anchorPoint = first;
            _anchorActive = true;
            return;
        }

        foreach (PlacementCandidate c in _currentPreview)
        {
            if (c.Valid && TryConsumeBuildCost(_selectedType)) SpawnStructure(c);
        }
        _anchorActive = false;
    }

    /*
     * Per-frame placement preview: raycasts from the camera (or intersects a vertical plane when
     * vertical-anchoring), computes snapped candidates, renders ghost meshes, and positions Ctrl guides.
     */
    private void UpdatePlacementPreview()
    {
        Camera3D cam = _player!.ActiveCamera;
        bool hardSnap = Input.IsKeyPressed(Key.Ctrl);
        bool gridless = Input.IsKeyPressed(Key.Alt);

        Vector3 origin = cam.GlobalPosition;
        Vector3 forward = -cam.GlobalTransform.Basis.Z;

        if (_anchorActive && _buildMode == BuildMode.Vertical && !gridless)
        {
            float targetY = IntersectVerticalAnchorPlaneY(origin, forward, _anchorPoint.WorldPos);
            var endCand = new PlacementCandidate
            {
                WorldPos = new Vector3(_anchorPoint.WorldPos.X, targetY, _anchorPoint.WorldPos.Z),
                GridX = _anchorPoint.GridX,
                GridZ = _anchorPoint.GridZ,
                BaseY = targetY,
                YawSteps = _anchorPoint.YawSteps,
                Valid = true
            };

            _currentPreview.Clear();
            BuildMultiPreview(_anchorPoint, endCand);
            RenderPreviewGhosts();
            _guidesRoot.Visible = hardSnap;
            if (hardSnap && _currentPreview.Count > 0) _guidesRoot.Position = _currentPreview[^1].WorldPos;
            return;
        }

        Vector3 end = origin + forward * BuildReach;
        var query = PreparePlayerRay(origin, end);

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0)
        {
            HideAllGhosts();
            _guidesRoot.Visible = false;
            _hoveredStructureId = -1;
            return;
        }

        Vector3 hitPos = hit[PositionKey].AsVector3();
        Vector3 hitNormal = hit[NormalKey].AsVector3();
        var colliderObj = hit[ColliderKey].AsGodotObject();

        _hoveredStructureId = -1;
        PlacedStructure? hitStruct = null;
        if (colliderObj is Node colNode && colNode.HasMeta(StructureIdMeta))
        {
            int sid = colNode.GetMeta(StructureIdMeta).AsInt32();
            if (_placed.TryGetValue(sid, out var entry))
            {
                _hoveredStructureId = sid;
                hitStruct = entry.data;
            }
        }

        PlacementCandidate cursor = ComputeSingleCandidate(hitPos, hitNormal, hitStruct, hardSnap, gridless);

        _currentPreview.Clear();
        if (_buildMode == BuildMode.Single || !_anchorActive || gridless)
        {
            _currentPreview.Add(cursor);
        }
        else
        {
            BuildMultiPreview(_anchorPoint, cursor);
        }

        RenderPreviewGhosts();

        if (hardSnap && _currentPreview.Count > 0)
        {
            _guidesRoot.Position = _currentPreview[^1].WorldPos;
            _guidesRoot.Visible = true;
        }
        else
        {
            _guidesRoot.Visible = false;
        }
    }

    /*
     * Computes a single snapped PlacementCandidate for hitPos/hitNormal/hitStruct, applying Alt gridless
     * mode, inline spline addon snapping, per-structure rules (Floor/Stairs/Wall/Roof/WaterPump), and miner node snapping.
     */
    private PlacementCandidate ComputeSingleCandidate(
        Vector3 hitPos,
        Vector3 hitNormal,
        PlacedStructure? hitStruct,
        bool hardSnap,
        bool gridless)
    {
        float tile = _terrain!.TileSize;

        if (gridless)
        {
            var (fgx, fgz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
            return new PlacementCandidate
            {
                WorldPos = hitPos,
                GridX = fgx,
                GridZ = fgz,
                BaseY = hitPos.Y,
                YawSteps = _yawSteps,
                Valid = true
            };
        }

        int gx;
        int gz;
        float baseY;
        int yaw = _yawSteps;
        bool validRule = true;
        _inlineTargetSplineId = -1;

        // Inline addon check: snap splitters/mergers onto belts and valves/junctions onto pipes >= 3.2m long.
        if (hitStruct != null && _simRunner != null && IsInlineAddonMatch(_selectedType, hitStruct.Type))
        {
            CubicHermiteSpline? targetSpline = hitStruct.Type == StructureType.Belt
                ? (_simRunner.World.SplineBelts.TryGetValue(hitStruct.Id, out SplineBelt? sb) ? sb.Spline : null)
                : (_simRunner.World.SplinePipes.TryGetValue(hitStruct.Id, out SplinePipe? sp) ? sp.Spline : null);
            if (targetSpline != null && targetSpline.TotalLength >= 3.2f)
            {
                SplineSample sample = SampleClosestPointOnSpline(targetSpline, hitPos);
                float portHeight = _selectedType is StructureType.PipeValve or StructureType.PipeJunction ? 0.72f : 0.34f;
                Vector3 snapPos = new(sample.X, sample.Y - portHeight, sample.Z);
                var (igx, igz) = _terrain.WorldToGrid(snapPos.X, snapPos.Z);
                int inlineYaw = DirToYawSteps(new Vector3(sample.Tx, 0.0f, sample.Tz));
                _inlineTargetSplineId = hitStruct.Id;
                return new PlacementCandidate
                {
                    WorldPos = snapPos,
                    GridX = igx,
                    GridZ = igz,
                    BaseY = snapPos.Y,
                    YawSteps = inlineYaw,
                    Valid = true
                };
            }
        }

        if (_selectedType == StructureType.Floor)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Floor)
            {
                Vector3 structCenter = new((hitStruct.GridX + 0.5f) * tile, hitStruct.BaseY, (hitStruct.GridZ + 0.5f) * tile);
                Vector3 localHit = hitPos - structCenter;
                bool centerTop = hitNormal.Y > 0.70f && Mathf.Abs(localHit.X) < tile * 0.30f && Mathf.Abs(localHit.Z) < tile * 0.30f;
                if (centerTop)
                {
                    gx = hitStruct.GridX;
                    gz = hitStruct.GridZ;
                    baseY = hitStruct.BaseY + StructureMeshFactory.FloorThickness;
                }
                else
                {
                    (int ox, int oz) = PickEdgeOffset(localHit, hitNormal);
                    gx = hitStruct.GridX + ox;
                    gz = hitStruct.GridZ + oz;
                    baseY = hitStruct.BaseY;
                }
            }
            else
            {
                (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * tile;
                float wz = (gz + 0.5f) * tile;
                float groundY = _terrain.SampleHeightAtWorld(wx, wz);
                baseY = hardSnap ? Mathf.Round(groundY * 2.0f) / 2.0f : Mathf.Round(groundY * 4.0f) / 4.0f;
                if (_terrain.IsWaterAtWorld(wx, wz)) validRule = false;
            }
        }
        else if (_selectedType == StructureType.Stairs)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Stairs)
            {
                yaw = hitStruct.YawSteps;
                (int fwdX, int fwdZ) = YawToGridStep(yaw);
                bool goUp = hitPos.Y >= hitStruct.BaseY + StructureMeshFactory.WallHeight * 0.45f;
                gx = hitStruct.GridX + (goUp ? fwdX : -fwdX);
                gz = hitStruct.GridZ + (goUp ? fwdZ : -fwdZ);
                baseY = hitStruct.BaseY + (goUp ? StructureMeshFactory.WallHeight : -StructureMeshFactory.WallHeight);
            }
            else if (hitStruct != null && (hitStruct.Type == StructureType.Floor || hitStruct.Type == StructureType.Roof))
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                float thick = hitStruct.Type == StructureType.Floor ? StructureMeshFactory.FloorThickness : StructureMeshFactory.RoofThickness;
                baseY = hitStruct.BaseY + thick;
            }
            else
            {
                (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * tile;
                float wz = (gz + 0.5f) * tile;
                baseY = Mathf.Round(_terrain.SampleHeightAtWorld(wx, wz) * 4.0f) / 4.0f;
            }
        }
        else if (_selectedType == StructureType.Wall)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Floor)
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                baseY = hitStruct.BaseY + StructureMeshFactory.FloorThickness;
                Vector3 structCenter = new((gx + 0.5f) * tile, hitStruct.BaseY, (gz + 0.5f) * tile);
                yaw = PickEdgeYaw(hitPos - structCenter);
            }
            else if (hitStruct != null && hitStruct.Type == StructureType.Wall)
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                baseY = hitStruct.BaseY + StructureMeshFactory.WallHeight;
                yaw = hitStruct.YawSteps;
            }
            else
            {
                (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                baseY = hitPos.Y;
                validRule = false;
            }
        }
        else if (_selectedType == StructureType.Roof)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Wall)
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                baseY = hitStruct.BaseY + StructureMeshFactory.WallHeight;
            }
            else if (hitStruct != null && hitStruct.Type == StructureType.Roof)
            {
                Vector3 structCenter = new((hitStruct.GridX + 0.5f) * tile, hitStruct.BaseY, (hitStruct.GridZ + 0.5f) * tile);
                (int ox, int oz) = PickEdgeOffset(hitPos - structCenter, hitNormal);
                gx = hitStruct.GridX + ox;
                gz = hitStruct.GridZ + oz;
                baseY = hitStruct.BaseY;
            }
            else
            {
                (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                baseY = hitPos.Y;
                validRule = false;
            }
        }
        else
        {
            if (hitStruct != null && (hitStruct.Type == StructureType.Floor || hitStruct.Type == StructureType.Roof))
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                float thick = hitStruct.Type == StructureType.Floor ? StructureMeshFactory.FloorThickness : StructureMeshFactory.RoofThickness;
                baseY = hitStruct.BaseY + thick;
            }
            else
            {
                (gx, gz) = _terrain.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * tile;
                float wz = (gz + 0.5f) * tile;
                float sampledY = _terrain.SampleHeightAtWorld(wx, wz);
                if (_selectedType == StructureType.WaterPump && sampledY < _terrain.WaterLevel)
                {
                    baseY = _terrain.WaterLevel;
                }
                else
                {
                    baseY = Mathf.Round(sampledY * 4.0f) / 4.0f;
                }
            }
        }

        bool occupied = IsOccupied(_selectedType, gx, gz, baseY, yaw);
        Vector3 finalWorldPos = new((gx + 0.5f) * tile, baseY, (gz + 0.5f) * tile);
        // Miners magnetically snap onto any loaded MineralDeposit within 7m and require an unoccupied node.
        if (validRule && _selectedType is StructureType.SteamMiner or StructureType.ElectricMiner or StructureType.LaserOpticMiner)
        {
            MineralDeposit? snappedNode = FindClosestDeposit(finalWorldPos, 7.0f);
            if (snappedNode != null)
            {
                float ny = _terrain.SampleHeightAtWorld(snappedNode.WorldX, snappedNode.WorldZ);
                finalWorldPos = new Vector3(snappedNode.WorldX, ny, snappedNode.WorldZ);
                (gx, gz) = _terrain.WorldToGrid(snappedNode.WorldX, snappedNode.WorldZ);
                baseY = ny;
                occupied = IsOccupied(_selectedType, gx, gz, baseY, yaw);
            }
            validRule = CanPlaceMinerOnNode(finalWorldPos);
        }

        return new PlacementCandidate
        {
            WorldPos = finalWorldPos,
            GridX = gx,
            GridZ = gz,
            BaseY = baseY,
            YawSteps = yaw,
            Valid = validRule && !occupied
        };
    }

    /*
     * Validates that a miner placement is within 7m of a loaded MineralDeposit and that no other
     * placed miner already claims that deposit within 7.5m.
     */
    private bool CanPlaceMinerOnNode(Vector3 worldPos)
    {
        if (_terrain == null) return false;
        MineralDeposit? target = null;
        float bestDistSq = 7.0f * 7.0f;

        foreach (MineralDeposit d in _terrain.GetLoadedDeposits())
        {
            float dx = d.WorldX - worldPos.X;
            float dz = d.WorldZ - worldPos.Z;
            float dSq = dx * dx + dz * dz;
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                target = d;
            }
        }

        if (target == null) return false;

        foreach (var entry in _placed.Values)
        {
            if (entry.data.Type is not (StructureType.SteamMiner or StructureType.ElectricMiner or StructureType.LaserOpticMiner))
                continue;
            if (!IsInstanceValid(entry.node)) continue;

            float dx = entry.node.GlobalPosition.X - target.WorldX;
            float dz = entry.node.GlobalPosition.Z - target.WorldZ;
            if (dx * dx + dz * dz <= 7.5f * 7.5f) return false;
        }

        return true;
    }

    /*
     * Populates _currentPreview with a line (Horizontal/Stairs), vertical stack (Vertical),
     * or rectangular patch (Grid, up to 10x10) of candidates between start and end anchors.
     */
    private void BuildMultiPreview(PlacementCandidate start, PlacementCandidate end)
    {
        const int maxSpan = 16;
        float tile = _terrain!.TileSize;

        if (_buildMode == BuildMode.Horizontal)
        {
            if (_selectedType == StructureType.Stairs)
            {
                (int fwdX, int fwdZ) = YawToGridStep(start.YawSteps);
                int proj = (end.GridX - start.GridX) * fwdX + (end.GridZ - start.GridZ) * fwdZ;
                int stairSteps = Mathf.Min(Mathf.Abs(proj), 10);
                int sign = proj >= 0 ? 1 : -1;
                for (int i = 0; i <= stairSteps; i++)
                {
                    AddGridCandidate(tile, start.GridX + fwdX * sign * i, start.GridZ + fwdZ * sign * i,
                        start.BaseY + sign * i * StructureMeshFactory.WallHeight, start.YawSteps);
                }
                return;
            }

            int dx = end.GridX - start.GridX;
            int dz = end.GridZ - start.GridZ;
            int steps;
            int stepX = 0;
            int stepZ = 0;

            if (_selectedType == StructureType.Wall)
            {
                if (start.YawSteps % 2 == 0)
                {
                    steps = Mathf.Min(Mathf.Abs(dx), maxSpan);
                    stepX = dx >= 0 ? 1 : -1;
                }
                else
                {
                    steps = Mathf.Min(Mathf.Abs(dz), maxSpan);
                    stepZ = dz >= 0 ? 1 : -1;
                }
            }
            else if (Mathf.Abs(dx) >= Mathf.Abs(dz))
            {
                steps = Mathf.Min(Mathf.Abs(dx), maxSpan);
                stepX = dx >= 0 ? 1 : -1;
            }
            else
            {
                steps = Mathf.Min(Mathf.Abs(dz), maxSpan);
                stepZ = dz >= 0 ? 1 : -1;
            }

            for (int i = 0; i <= steps; i++)
            {
                AddGridCandidate(tile, start.GridX + stepX * i, start.GridZ + stepZ * i, start.BaseY, start.YawSteps);
            }
        }
        else if (_buildMode == BuildMode.Vertical)
        {
            if (_selectedType != StructureType.Wall && _selectedType != StructureType.Floor) return;
            float stepH = _selectedType == StructureType.Floor
                ? StructureMeshFactory.FloorThickness
                : StructureMeshFactory.WallHeight;
            int count = Mathf.Clamp(Mathf.RoundToInt((end.BaseY - start.BaseY) / stepH), 0, 12);
            for (int i = 0; i <= count; i++)
            {
                AddGridCandidate(tile, start.GridX, start.GridZ, start.BaseY + i * stepH, start.YawSteps);
            }
        }
        else if (_buildMode == BuildMode.Grid)
        {
            if (_selectedType == StructureType.Stairs || _selectedType == StructureType.Wall) return;
            int minX = Mathf.Min(start.GridX, end.GridX);
            int maxX = Mathf.Min(Mathf.Max(start.GridX, end.GridX), minX + 9);
            int minZ = Mathf.Min(start.GridZ, end.GridZ);
            int maxZ = Mathf.Min(Mathf.Max(start.GridZ, end.GridZ), minZ + 9);

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    AddGridCandidate(tile, x, z, start.BaseY, start.YawSteps);
                }
            }
        }
    }

    /*
     * Appends one grid-centered PlacementCandidate to _currentPreview after checking occupancy.
     */
    private void AddGridCandidate(float tile, int gx, int gz, float baseY, int yaw)
    {
        bool occupied = IsOccupied(_selectedType, gx, gz, baseY, yaw);
        _currentPreview.Add(new PlacementCandidate
        {
            WorldPos = new Vector3((gx + 0.5f) * tile, baseY, (gz + 0.5f) * tile),
            GridX = gx,
            GridZ = gz,
            BaseY = baseY,
            YawSteps = yaw,
            Valid = !occupied
        });
    }

    /*
     * Materializes a PlacementCandidate into the scene tree, plays the placement clank, culls grass
     * underneath, registers prefab ports, and registers any router/machine in SimulationWorld and FactoryVisualManager.
     */
    private void SpawnStructure(PlacementCandidate c)
    {
        var data = new PlacedStructure(_nextId++, _selectedType, c.GridX, c.GridZ, c.BaseY, c.YawSteps);
        Node3D root = BuildStructureNode(data, c.WorldPos);
        _structuresRoot.AddChild(root);
        _placed[data.Id] = (data, root);
        IndustrialAudioManager.PlayPlaceClank();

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

        RegisterPortsFromPrefab(data.Id, root);

        if (_simRunner != null)
        {
            if (data.Type == StructureType.Splitter)
            {
                _simRunner.World.RegisterRouter(new BeltRouter(data.Id, RouterKind.Splitter));
            }
            else if (data.Type == StructureType.Merger)
            {
                _simRunner.World.RegisterRouter(new BeltRouter(data.Id, RouterKind.Merger));
            }
            else if (PlacedStructure.IsMachine(data.Type))
            {
                MachineKind kind = PlacedStructure.ToMachineKind(data.Type);
                ItemId extractOre = FindNearbyOreForMiner(c.WorldPos);
                ItemId fluidOut = kind == MachineKind.WaterPump
                    ? FindNearbyWaterForPump(c.WorldPos)
                    : kind == MachineKind.Pumpjack && extractOre == ItemId.CrudeOil
                        ? ItemId.CrudeOil
                        : kind == MachineKind.WaterBoiler ? ItemId.Steam : ItemId.None;

                var machine = new FactoryMachine(
                    data.Id, kind, data.GridX, data.GridZ,
                    c.WorldPos.X, c.WorldPos.Y, c.WorldPos.Z,
                    data.YawSteps, extractOre, fluidOut);
                _simRunner.World.RegisterMachine(machine);
                _factoryVisuals?.TrackMachineVisual(data.Id, root);
            }
        }
    }

    /*
     * Constructs the Node3D hierarchy (visual prefab or structural mesh + StaticBody3D collider with
     * `structure_id` metadata) for a placed structure.
     */
    private Node3D BuildStructureNode(PlacedStructure data, Vector3 worldPos)
    {
        var root = new Node3D
        {
            Name = $"Structure_{data.Id}_{data.Type}",
            Position = worldPos,
            Rotation = new Vector3(0.0f, data.YawSteps * Mathf.Pi * 0.5f, 0.0f)
        };

        if (PlacedStructure.IsMachine(data.Type) || PlacedStructure.IsRoutingBlock(data.Type))
        {
            Node3D prefab = PrefabRegistry.InstantiatePrefab(data.Type, _machineMaterial, _worldMaterial);
            prefab.Name = "MachineVisual";
            root.AddChild(prefab);
        }
        else
        {
            Material mat = data.Type == StructureType.Wall ? _wallMaterial : _floorMaterial;
            root.AddChild(new MeshInstance3D
            {
                Name = "Mesh",
                Mesh = PrefabRegistry.GetStructureMesh(data.Type),
                MaterialOverride = mat
            });
        }

        var body = new StaticBody3D { Name = "Collider" };
        body.SetMeta("structure_id", data.Id);
        if (data.Type == StructureType.WaterPump)
        {
            body.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 0.22f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(4.4f, 0.44f, 4.4f) } });
            body.AddChild(new CollisionShape3D { Position = new Vector3(0.0f, 1.85f, 0.0f), Shape = new BoxShape3D { Size = new Vector3(1.75f, 3.1f, 1.75f) } });
        }
        else
        {
            Shape3D colShape = StructureMeshFactory.CreateColliderShape(data.Type, out Vector3 colOffset);
            body.AddChild(new CollisionShape3D { Position = colOffset, Shape = colShape });
        }
        root.AddChild(body);

        return root;
    }

    /*
     * Finds the ore ItemId of the nearest loaded MineralDeposit within 7m of a newly placed miner.
     */
    private ItemId FindNearbyOreForMiner(Vector3 worldPos)
    {
        if (_terrain == null) return ItemId.None;
        foreach (MineralDeposit d in _terrain.GetLoadedDeposits())
        {
            float dx = d.WorldX - worldPos.X;
            float dz = d.WorldZ - worldPos.Z;
            if (dx * dx + dz * dz <= 7.0f * 7.0f) return ItemCatalog.FromOre(d.Ore);
        }
        return ItemId.None;
    }

    /*
     * Samples a 5x5 grid within 5.5m of a WaterPump to determine whether it extracts Brine or FreshWater.
     */
    private ItemId FindNearbyWaterForPump(Vector3 worldPos)
    {
        if (_terrain == null) return ItemId.None;
        for (int dz = -2; dz <= 2; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                float ox = dx * 2.5f;
                float oz = dz * 2.5f;
                if (ox * ox + oz * oz > 5.5f * 5.5f) continue;
                WaterResource wr = _terrain.SampleWaterResourceAtWorld(worldPos.X + ox, worldPos.Z + oz);
                if (wr == WaterResource.Brine) return ItemId.Brine;
                if (wr == WaterResource.FreshWater) return ItemId.FreshWater;
            }
        }
        return ItemId.None;
    }


    /*
     * Updates preview ghost visuals: renders a full prefab ghost with port spheres and range beams
     * for single machines/routers, or pooled simple meshes for multi-build structural blocks.
     */
    private void RenderPreviewGhosts()
    {
        bool usePrefabGhost = (PlacedStructure.IsMachine(_selectedType) || PlacedStructure.IsRoutingBlock(_selectedType))
            && _currentPreview.Count == 1;

        if (usePrefabGhost)
        {
            for (int i = 0; i < _ghostPool.Count; i++) _ghostPool[i].Visible = false;

            if (_prefabGhostRoot == null || _prefabGhostType != _selectedType)
            {
                if (_prefabGhostRoot != null && IsInstanceValid(_prefabGhostRoot)) _prefabGhostRoot.QueueFree();
                _prefabGhostRoot = BuildPrefabGhost(_selectedType);
                _prefabGhostType = _selectedType;
                _ghostsRoot.AddChild(_prefabGhostRoot);
            }

            PlacementCandidate c = _currentPreview[0];
            _prefabGhostRoot.Position = c.WorldPos;
            _prefabGhostRoot.Rotation = new Vector3(0.0f, c.YawSteps * Mathf.Pi * 0.5f, 0.0f);
            _prefabGhostRoot.Visible = true;
            ApplyGhostMaterialRecursive(_prefabGhostRoot, c.Valid ? _ghostValidMaterial : _ghostInvalidMaterial);
            UpdateLaserPreviewBeam(c.WorldPos);
            UpdatePylonPreviewCable(c.WorldPos);
            return;
        }

        _laserPreviewBeam.Visible = false;
        PylonLinkStatus = "";
        PylonOutOfRange = false;

        if (_prefabGhostRoot != null && IsInstanceValid(_prefabGhostRoot)) _prefabGhostRoot.Visible = false;

        ArrayMesh mesh = PrefabRegistry.GetStructureMesh(_selectedType);
        while (_ghostPool.Count < _currentPreview.Count)
        {
            var g = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _ghostsRoot.AddChild(g);
            _ghostPool.Add(g);
        }

        for (int i = 0; i < _ghostPool.Count; i++)
        {
            if (i < _currentPreview.Count)
            {
                PlacementCandidate c = _currentPreview[i];
                _ghostPool[i].Mesh = mesh;
                _ghostPool[i].Position = c.WorldPos;
                _ghostPool[i].Rotation = new Vector3(0.0f, c.YawSteps * Mathf.Pi * 0.5f, 0.0f);
                _ghostPool[i].MaterialOverride = c.Valid ? _ghostValidMaterial : _ghostInvalidMaterial;
                _ghostPool[i].Visible = true;
            }
            else
            {
                _ghostPool[i].Visible = false;
            }
        }
    }

    /*
     * Builds a translucent prefab ghost for a machine/router, attaching a forward yellow direction arrow
     * and color-coded emissive spheres at every `Port_*` marker.
     */
    private Node3D BuildPrefabGhost(StructureType type)
    {
        var root = new Node3D { Name = $"PrefabGhost_{type}" };
        Node3D prefab = PrefabRegistry.InstantiatePrefab(type, _ghostValidMaterial, _ghostValidMaterial);
        root.AddChild(prefab);

        Shape3D colShape = StructureMeshFactory.CreateColliderShape(type, out _);
        float halfZ = colShape is BoxShape3D b ? b.Size.Z * 0.5f : 1.4f;
        float arrowBaseZ = -(halfZ + 0.95f);

        var arrowSt = MeshBuilderUtil.BeginFlatMesh();
        Color arrowCol = new(0.95f, 0.78f, 0.24f);
        MeshBuilderUtil.AddBox(arrowSt, new Vector3(0.0f, 0.18f, arrowBaseZ), new Vector3(0.36f, 0.10f, 1.25f), arrowCol);
        MeshBuilderUtil.AddTri(arrowSt, new Vector3(-0.68f, 0.22f, arrowBaseZ - 0.55f), new Vector3(0.0f, 0.22f, arrowBaseZ - 1.45f), new Vector3(0.68f, 0.22f, arrowBaseZ - 0.55f), arrowCol);
        root.AddChild(new MeshInstance3D
        {
            Name = "GhostDirectionArrow",
            Mesh = arrowSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(arrowCol, 2.0f, 0.90f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        AttachGhostPortMarkers(prefab, root);
        return root;
    }

    /*
     * Recursively finds `Port_*` Marker3D nodes inside a prefab and spawns colored emissive indicator spheres on ghostRoot.
     */
    private static void AttachGhostPortMarkers(Node node, Node3D ghostRoot)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is Marker3D marker && marker.Name.ToString().StartsWith("Port_"))
            {
                string n = marker.Name.ToString();
                Color col = n.Contains("PipeIn") ? new Color(0.30f, 0.84f, 0.94f)
                    : n.Contains("PipeOut") ? new Color(0.92f, 0.94f, 0.96f)
                    : n.Contains("BeltIn") ? new Color(0.94f, 0.62f, 0.22f)
                    : new Color(0.38f, 0.92f, 0.48f);

                ghostRoot.AddChild(new MeshInstance3D
                {
                    Name = $"GhostPort_{n}",
                    Position = marker.Position,
                    Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f, RadialSegments = 8, Rings = 4 },
                    MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(col, 2.2f, 0.92f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
            AttachGhostPortMarkers(child, ghostRoot);
        }
    }

    /*
     * Recursively applies the valid (green) or invalid (red) ghost material to prefab meshes, skipping Ghost* indicators.
     */
    private static void ApplyGhostMaterialRecursive(Node node, Material mat)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child.Name.ToString().StartsWith("Ghost")) continue;
            if (child is MeshInstance3D mi)
            {
                mi.MaterialOverride = mat;
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            ApplyGhostMaterialRecursive(child, mat);
        }
    }

    /*
     * Hides all pooled structural ghosts, the prefab ghost, and preview beams when exiting build mode or missing terrain.
     */
    private void HideAllGhosts()
    {
        for (int i = 0; i < _ghostPool.Count; i++) _ghostPool[i].Visible = false;
        if (_prefabGhostRoot != null && IsInstanceValid(_prefabGhostRoot)) _prefabGhostRoot.Visible = false;
        _laserPreviewBeam.Visible = false;
        PylonLinkStatus = "";
        PylonOutOfRange = false;
    }

    /*
     * When previewing a PowerPylon, finds the nearest grid node (Pylon/LaserRelay/SteamTurbine),
     * updates HUD PylonLinkStatus/PylonOutOfRange, and draws a cyan (in-range) or red (out-of-range) link beam.
     */
    private void UpdatePylonPreviewCable(Vector3 candidatePos)
    {
        if (_selectedType != StructureType.PowerPylon || _simRunner == null)
        {
            PylonLinkStatus = "";
            PylonOutOfRange = false;
            return;
        }

        Vector3 from = candidatePos + new Vector3(0.0f, 6.25f, 0.0f);
        float bestDist = float.MaxValue;
        FactoryMachine? nearest = null;
        float nearestRange = PowerNetwork.PylonLinkRadius;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind is not (MachineKind.PowerPylon or MachineKind.LaserRelay or MachineKind.SteamTurbine)) continue;
            float range = m.Kind == MachineKind.SteamTurbine ? PowerNetwork.PylonMachineRadius : PowerNetwork.PylonLinkRadius;
            float yOff = m.Kind == MachineKind.PowerPylon ? 6.25f : (m.Kind == MachineKind.LaserRelay ? 4.60f : 2.80f);
            Vector3 p = new(m.WorldX, m.WorldY + yOff, m.WorldZ);
            float d = from.DistanceTo(p);
            if (d < bestDist)
            {
                bestDist = d;
                nearest = m;
                nearestRange = range;
            }
        }

        if (nearest == null)
        {
            PylonLinkStatus = "FIRST PYLON â€” PLACE NEAR STEAM TURBINE (35m)";
            PylonOutOfRange = false;
            _laserPreviewBeam.Visible = false;
            return;
        }

        bool inRange = bestDist <= nearestRange;
        PylonOutOfRange = !inRange;
        PylonLinkStatus = inRange
            ? $"GRID LINKED ({bestDist:F0}m / {nearestRange:F0}m)"
            : $"OUT OF RANGE ({bestDist:F0}m / MAX {nearestRange:F0}m)";

        float nyOff = nearest.Kind == MachineKind.PowerPylon ? 6.25f : (nearest.Kind == MachineKind.LaserRelay ? 4.60f : 2.80f);
        Vector3 to = new(nearest.WorldX, nearest.WorldY + nyOff, nearest.WorldZ);
        Vector3 diff = to - from;
        float len = diff.Length();
        if (len > 0.2f)
        {
            Vector3 up = diff / len;
            Vector3 refAxis = Mathf.Abs(up.Y) > 0.95f ? Vector3.Right : Vector3.Up;
            Vector3 right = refAxis.Cross(up).Normalized();
            Vector3 fwd = up.Cross(right).Normalized();
            _laserPreviewBeam.GlobalTransform = new Transform3D(new Basis(right, up * len, fwd), (from + to) * 0.5f);
            _laserPreviewBeam.MaterialOverride = inRange ? _laserPreviewClearMat : _laserPreviewBlockedMat;
            _laserPreviewBeam.Visible = true;
        }
    }

    /*
     * When previewing a LaserRelay, raycasts line-of-sight to the nearest existing LaserRelay within range
     * and renders a cyan (clear) or red (obstructed) preview beam between their optical emitter heads (y+5.25).
     */
    private void UpdateLaserPreviewBeam(Vector3 candidatePos)
    {
        if (_selectedType != StructureType.LaserRelay || _simRunner == null)
        {
            _laserPreviewBeam.Visible = false;
            return;
        }

        Vector3 from = candidatePos + new Vector3(0.0f, 5.25f, 0.0f);
        float bestSq = PowerNetwork.LaserRelayRange * PowerNetwork.LaserRelayRange;
        FactoryMachine? nearest = null;
        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind != MachineKind.LaserRelay) continue;
            Vector3 p = new(m.WorldX, m.WorldY + 5.25f, m.WorldZ);
            float dSq = from.DistanceSquaredTo(p);
            if (dSq > 4.0f && dSq < bestSq)
            {
                bestSq = dSq;
                nearest = m;
            }
        }

        if (nearest == null)
        {
            _laserPreviewBeam.Visible = false;
            return;
        }

        Vector3 to = new(nearest.WorldX, nearest.WorldY + 5.25f, nearest.WorldZ);
        Vector3 dir = (to - from).Normalized();
        var query = PreparePlainRay(from + dir * 1.45f, to - dir * 1.45f);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        bool blocked = false;
        if (hit.Count > 0)
        {
            if (!(hit[ColliderKey].Obj is Node col && col.HasMeta(StructureIdMeta) && (int)col.GetMeta(StructureIdMeta) == nearest.StructureId))
            {
                blocked = true;
                to = (Vector3)hit[PositionKey];
            }
        }

        Vector3 diff = to - from;
        float len = diff.Length();
        if (len < 0.2f)
        {
            _laserPreviewBeam.Visible = false;
            return;
        }

        Vector3 up = diff / len;
        Vector3 refAxis = Mathf.Abs(up.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 right = refAxis.Cross(up).Normalized();
        Vector3 fwd = up.Cross(right).Normalized();
        _laserPreviewBeam.GlobalTransform = new Transform3D(new Basis(right, up * len, fwd), (from + to) * 0.5f);
        _laserPreviewBeam.MaterialOverride = blocked ? _laserPreviewBlockedMat : _laserPreviewClearMat;
        _laserPreviewBeam.Visible = true;
    }

    /*
     * Builds the 3-axis translucent cyan alignment crosshair displayed at the cursor when holding Ctrl.
     */
    private void BuildAlignmentGuides()
    {
        _guidesRoot = new Node3D { Name = "AlignmentGuides", Visible = false };
        AddChild(_guidesRoot);
        AddGuideBeam(_guidesRoot, new Vector3(32.0f, 0.05f, 0.05f));
        AddGuideBeam(_guidesRoot, new Vector3(0.05f, 0.05f, 32.0f));
        AddGuideBeam(_guidesRoot, new Vector3(0.05f, 14.0f, 0.05f));
    }

    /*
     * Helper that adds a single unshaded box beam mesh to the AlignmentGuides parent node.
     */
    private void AddGuideBeam(Node3D parent, Vector3 size)
    {
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = _guideLineMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    /*
     * Checks whether a structure of the same type already occupies (gx, gz, baseY) (plus yaw for Walls).
     */
    private bool IsOccupied(StructureType type, int gx, int gz, float baseY, int yaw)
    {
        foreach (var entry in _placed.Values)
        {
            PlacedStructure s = entry.data;
            if (s.Type != type || s.GridX != gx || s.GridZ != gz) continue;
            if (Mathf.Abs(s.BaseY - baseY) > 0.25f) continue;
            if (type == StructureType.Wall && s.YawSteps != yaw) continue;
            return true;
        }
        return false;
    }

    /*
     * Projects the camera look ray onto the vertical cylinder/plane at anchorPos's horizontal distance
     * to compute target height during Vertical multi-build mode.
     */
    private static float IntersectVerticalAnchorPlaneY(Vector3 rayOrigin, Vector3 rayDir, Vector3 anchorPos)
    {
        Vector3 toAnchor = anchorPos - rayOrigin;
        float horizDist = new Vector2(toAnchor.X, toAnchor.Z).Length();
        float rayHorizLen = new Vector2(rayDir.X, rayDir.Z).Length();
        if (rayHorizLen < 0.05f) return anchorPos.Y + 6.0f;
        return rayOrigin.Y + rayDir.Y * (horizDist / rayHorizLen);
    }

    /*
     * Chooses the adjacent grid cell offset (ox, oz) based on hitNormal or dominant local axis on a Floor/Roof.
     */
    private static (int ox, int oz) PickEdgeOffset(Vector3 localPos, Vector3 hitNormal)
    {
        if (Mathf.Abs(hitNormal.X) > 0.6f) return (hitNormal.X > 0 ? 1 : -1, 0);
        if (Mathf.Abs(hitNormal.Z) > 0.6f) return (0, hitNormal.Z > 0 ? 1 : -1);
        return Mathf.Abs(localPos.X) >= Mathf.Abs(localPos.Z)
            ? (localPos.X >= 0.0f ? 1 : -1, 0)
            : (0, localPos.Z >= 0.0f ? 1 : -1);
    }

    /*
     * Picks the 90-degree edge yaw (0..3) nearest to localPos so walls snap cleanly to a floor tile's edge.
     */
    private static int PickEdgeYaw(Vector3 localPos)
    {
        if (Mathf.Abs(localPos.Z) >= Mathf.Abs(localPos.X)) return localPos.Z <= 0.0f ? 0 : 2;
        return localPos.X < 0.0f ? 1 : 3;
    }


    /*
     * Converts a 90-degree yaw step (0..3) into its unit grid forward offset (fx, fz).
     */
    private static (int fx, int fz) YawToGridStep(int yawSteps) => (((yawSteps % 4) + 4) % 4) switch
    {
        0 => (0, -1),
        1 => (-1, 0),
        2 => (0, 1),
        _ => (1, 0)
    };

    /*
     * Returns the closest loaded MineralDeposit within maxRadius of worldPos, or null if none is in range.
     */
    private MineralDeposit? FindClosestDeposit(Vector3 worldPos, float maxRadius)
    {
        if (_terrain == null) return null;
        MineralDeposit? best = null;
        float bestSq = maxRadius * maxRadius;
        foreach (MineralDeposit d in _terrain.GetLoadedDeposits())
        {
            float dx = d.WorldX - worldPos.X;
            float dz = d.WorldZ - worldPos.Z;
            float dSq = dx * dx + dz * dz;
            if (dSq <= bestSq)
            {
                bestSq = dSq;
                best = d;
            }
        }
        return best;
    }

}
