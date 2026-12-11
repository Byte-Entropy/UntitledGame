using System;
using System.Collections.Generic;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

public partial class BuildController : Node3D
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? FactoryVisualPath { get; set; }
    [Export] public float BuildReach { get; set; } = 24.0f;

    private const float BeltGroundClearance = 0.72f;
    private const float DismantleDuration = 2.0f;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private FactoryVisualManager? _factoryVisuals;

    private ShaderMaterial _floorMaterial = null!;
    private ShaderMaterial _wallMaterial = null!;
    private ShaderMaterial _beltMaterial = null!;
    private ShaderMaterial _leverMaterial = null!;
    private StandardMaterial3D _ghostValidMaterial = null!;
    private StandardMaterial3D _ghostInvalidMaterial = null!;
    private StandardMaterial3D _guideLineMaterial = null!;
    private StandardMaterial3D _dismantleHighlightMaterial = null!;

    private Node3D _ghostsRoot = null!;
    private Node3D _guidesRoot = null!;
    private Node3D _structuresRoot = null!;

    private readonly List<MeshInstance3D> _ghostPool = new();
    private readonly Dictionary<int, (PlacedStructure data, Node3D node)> _placed = new();
    private readonly Dictionary<StructureType, ArrayMesh> _meshCache = new();
    private ArrayMesh _beltCornerLeftMesh = null!;
    private ArrayMesh _beltCornerRightMesh = null!;
    private ArrayMesh _pipeCornerLeftMesh = null!;
    private ArrayMesh _pipeCornerRightMesh = null!;
    private ArrayMesh _redLeverMesh = null!;
    private readonly List<PlacementCandidate> _currentPreview = new();

    private int _nextId = 1;
    private StructureType _selectedType = StructureType.Floor;
    private BuildMode _buildMode = BuildMode.Single;
    private int _yawSteps;

    private bool _anchorActive;
    private PlacementCandidate _anchorPoint;
    private int _hoveredStructureId = -1;

    private bool _isDismantleMode;
    private StructureType? _dismantleFilter;
    private readonly HashSet<int> _dismantleSelection = new();
    private readonly HashSet<int> _highlightedIds = new();
    private float _dismantleHoldTimer;

    public event Action<StructureType>? StructureChanged;
    public event Action<BuildMode>? BuildModeChanged;
    public event Action<string>? ActionToast;

    public StructureType SelectedType => _selectedType;
    public BuildMode CurrentBuildMode => _buildMode;
    public int YawSteps => _yawSteps;
    public bool IsBuildModeActive => _player != null && _player.EquippedTool == ToolType.Mallet;
    public bool IsDismantleMode => IsBuildModeActive && _isDismantleMode;
    public StructureType? DismantleFilter => _dismantleFilter;
    public int DismantleTargetCount => _dismantleSelection.Count > 0 ? _dismantleSelection.Count : (_hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId) ? 1 : 0);
    public float DismantleProgress => Mathf.Clamp(_dismantleHoldTimer / DismantleDuration, 0.0f, 1.0f);
    public bool HasHoveredStructure => _hoveredStructureId > 0;
    public bool IsAnchoring => _anchorActive;

    private struct PlacementCandidate
    {
        public Vector3 WorldPos;
        public int GridX;
        public int GridZ;
        public float BaseY;
        public int YawSteps;
        public int BeltTurn;
        public float SlopePitch;
        public bool Valid;
    }

    public override void _Ready()
    {
        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
            if (_player != null)
            {
                _player.EquipmentChanged += (_, _) =>
                {
                    CancelAnchor();
                    ExitDismantleMode();
                };
                _player.BeltLeverPulled += ReverseConnectedBeltNetwork;
            }
        }

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }

        if (SimulationPath != null && !SimulationPath.IsEmpty)
        {
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        }

        if (FactoryVisualPath != null && !FactoryVisualPath.IsEmpty)
        {
            _factoryVisuals = GetNodeOrNull<FactoryVisualManager>(FactoryVisualPath);
        }

        var metalShader = GD.Load<Shader>("res://shaders/metal_structure.gdshader");
        _floorMaterial = new ShaderMaterial { Shader = metalShader };

        _wallMaterial = new ShaderMaterial { Shader = metalShader };
        _wallMaterial.SetShaderParameter("plate_size", 2.5f);
        _wallMaterial.SetShaderParameter("seam_width", 0.015f);
        _wallMaterial.SetShaderParameter("bolt_radius", 0.022f);
        _wallMaterial.SetShaderParameter("grain_strength", 0.016f);

        var beltShader = GD.Load<Shader>("res://shaders/conveyor_belt.gdshader");
        _beltMaterial = new ShaderMaterial { Shader = beltShader };

        var worldShader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        _leverMaterial = new ShaderMaterial { Shader = worldShader };

        _beltCornerLeftMesh = StructureMeshFactory.BuildBeltCornerMesh(turnRight: false);
        _beltCornerRightMesh = StructureMeshFactory.BuildBeltCornerMesh(turnRight: true);
        _pipeCornerLeftMesh = FluidPipeFactory.BuildPipeCornerMesh(turnRight: false);
        _pipeCornerRightMesh = FluidPipeFactory.BuildPipeCornerMesh(turnRight: true);
        _redLeverMesh = StructureMeshFactory.BuildRedLeverMesh();

        _ghostValidMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.24f, 0.88f, 0.60f, 0.42f)
        };

        _ghostInvalidMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.90f, 0.24f, 0.22f, 0.45f)
        };

        _guideLineMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.32f, 0.92f, 0.95f, 0.35f)
        };

        _dismantleHighlightMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.95f, 0.32f, 0.16f, 0.45f)
        };

        _structuresRoot = new Node3D { Name = "PlacedStructures" };
        AddChild(_structuresRoot);

        _ghostsRoot = new Node3D { Name = "BuildGhosts" };
        AddChild(_ghostsRoot);

        BuildAlignmentGuides();
    }

    public static bool IsModeSupported(StructureType type, BuildMode mode)
    {
        if (PlacedStructure.IsMachine(type))
        {
            return mode == BuildMode.Single;
        }
        if (mode == BuildMode.AutoConnect && type != StructureType.Belt && type != StructureType.FluidPipe)
        {
            return false;
        }
        if (mode == BuildMode.Grid && (type == StructureType.Stairs || type == StructureType.Wall || type == StructureType.FluidPipe))
        {
            return false;
        }
        if (mode == BuildMode.Vertical && type != StructureType.Wall && type != StructureType.Floor)
        {
            return false;
        }
        return true;
    }

    public void SelectStructure(StructureType type)
    {
        if (_selectedType == type) return;
        _selectedType = type;
        CancelAnchor();

        if (!IsModeSupported(_selectedType, _buildMode))
        {
            _buildMode = BuildMode.Single;
            BuildModeChanged?.Invoke(_buildMode);
        }

        StructureChanged?.Invoke(_selectedType);
    }

    private void CycleBuildMode()
    {
        int current = (int)_buildMode;
        for (int i = 1; i <= 5; i++)
        {
            BuildMode candidate = (BuildMode)((current + i) % 5);
            if (IsModeSupported(_selectedType, candidate))
            {
                _buildMode = candidate;
                CancelAnchor();
                BuildModeChanged?.Invoke(_buildMode);
                return;
            }
        }
    }

    private void CancelAnchor()
    {
        _anchorActive = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.F && !IsBuildModeActive && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                TryInteractHoveredMachine();
                return;
            }
        }

        if (!IsBuildModeActive || Input.MouseMode != Input.MouseModeEnum.Captured) return;

        if (@event is InputEventKey bkey && bkey.Pressed && !bkey.Echo)
        {
            if (KeybindConfig.Matches(bkey, GameAction.DismantleMode))
            {
                if (_isDismantleMode)
                {
                    ExitDismantleMode();
                    ActionToast?.Invoke("Build Mode");
                }
                else
                {
                    _isDismantleMode = true;
                    CancelAnchor();
                    ActionToast?.Invoke("Dismantle Mode");
                }
            }
            else if (_isDismantleMode && KeybindConfig.Matches(bkey, GameAction.DismantleFilter))
            {
                ToggleDismantleFilter();
            }
            else if (!_isDismantleMode && KeybindConfig.Matches(bkey, GameAction.BuildMode))
            {
                CycleBuildMode();
            }
            else if (!_isDismantleMode && KeybindConfig.Matches(bkey, GameAction.RotateBuild))
            {
                _yawSteps = (_yawSteps + 1) % 4;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Middle)
            {
                TryCopyHoveredStructure();
                return;
            }

            if (_player != null && _player.HoveredBeltLeverId > 0) return;

            if (_isDismantleMode)
            {
                if (mb.ButtonIndex == MouseButton.Right)
                {
                    ExitDismantleMode();
                    ActionToast?.Invoke("Build Mode");
                }
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                HandlePrimaryClick();
            }
            else if (mb.ButtonIndex == MouseButton.Right && _anchorActive)
            {
                CancelAnchor();
            }
        }
    }

    public FactoryMachine? GetHoveredMachine()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.Machines.GetValueOrDefault(_hoveredStructureId);
    }

    public PipeSegment? GetHoveredPipe()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.Pipes.GetValueOrDefault(_hoveredStructureId);
    }

    private void TryCopyHoveredStructure()
    {
        if (_hoveredStructureId <= 0 || !_placed.TryGetValue(_hoveredStructureId, out var entry)) return;

        ExitDismantleMode();
        CancelAnchor();
        _yawSteps = entry.data.YawSteps;
        SelectStructure(entry.data.Type);
        ActionToast?.Invoke($"Copied: {PlacedStructure.GetDisplayName(entry.data.Type)}");
    }

    private void TryInteractHoveredMachine()
    {
        if (_player == null) return;
        FactoryMachine? m = GetHoveredMachine();
        if (m == null) return;

        if (m.SlagCount > 0)
        {
            int slag = m.ClearSlag();
            ActionToast?.Invoke($"Cleared {slag} Slag from {m.Kind}");
            return;
        }

        if (m.OutputCount > 0)
        {
            int taken = m.CollectAllOutputs(out ItemId item);
            if (taken > 0)
            {
                OreType asOre = ItemCatalog.ToOre(item);
                if (asOre != OreType.None)
                {
                    _player.AddOreToInventory(asOre, taken);
                }
                ActionToast?.Invoke($"Collected {taken}x {ItemCatalog.GetDisplayName(item)}");
                return;
            }
        }

        if (m.Kind == MachineKind.ManualBloomery || m.Kind == MachineKind.WaterBoiler)
        {
            m.AddFuel(4);
            ActionToast?.Invoke($"Stoked {m.Kind} (+4 Fuel, Total: {m.FuelCount})");
            return;
        }

        if (m.Kind == MachineKind.Smelter || m.Kind == MachineKind.ChemicalReactor || m.Kind == MachineKind.PcbAssembler)
        {
            if (m.TryInsertItem(ItemId.Ilmenite))
            {
                ActionToast?.Invoke($"Loaded Ilmenite into {m.Kind}");
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Input.MouseMode != Input.MouseModeEnum.Captured || _player == null || _terrain?.Grid == null)
        {
            HideAllGhosts();
            _guidesRoot.Visible = false;
            _hoveredStructureId = -1;
            _dismantleHoldTimer = 0.0f;
            ClearDismantleHighlights();
            return;
        }

        if (!IsBuildModeActive)
        {
            HideAllGhosts();
            _guidesRoot.Visible = false;
            _dismantleHoldTimer = 0.0f;
            ClearDismantleHighlights();
            UpdateInspectRaycast();
            return;
        }

        if (_isDismantleMode)
        {
            HideAllGhosts();
            _guidesRoot.Visible = false;
            UpdateDismantleMode((float)delta);
            return;
        }

        ClearDismantleHighlights();
        _dismantleHoldTimer = 0.0f;
        UpdatePlacementPreview();
    }

    private void UpdateInspectRaycast()
    {
        Camera3D cam = _player!.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 10.0f;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _hoveredStructureId = -1;
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node colNode && colNode.HasMeta("structure_id"))
        {
            int sid = colNode.GetMeta("structure_id").AsInt32();
            if (_placed.ContainsKey(sid))
            {
                _hoveredStructureId = sid;
            }
        }
    }

    private void ExitDismantleMode()
    {
        _isDismantleMode = false;
        _dismantleFilter = null;
        _dismantleSelection.Clear();
        _dismantleHoldTimer = 0.0f;
        ClearDismantleHighlights();
    }

    private void ToggleDismantleFilter()
    {
        if (_hoveredStructureId > 0 && _placed.TryGetValue(_hoveredStructureId, out var entry))
        {
            if (_dismantleFilter == entry.data.Type)
            {
                _dismantleFilter = null;
                ActionToast?.Invoke("Dismantle Filter: Off");
            }
            else
            {
                _dismantleFilter = entry.data.Type;
                _dismantleSelection.RemoveWhere(id => !_placed.TryGetValue(id, out var e) || e.data.Type != _dismantleFilter.Value);
                ActionToast?.Invoke($"Dismantle Filter: {PlacedStructure.GetDisplayName(_dismantleFilter.Value)}");
            }
        }
        else if (_dismantleFilter.HasValue)
        {
            _dismantleFilter = null;
            ActionToast?.Invoke("Dismantle Filter: Off");
        }
    }

    private bool PassesDismantleFilter(int structureId)
    {
        if (!_placed.TryGetValue(structureId, out var entry)) return false;
        return !_dismantleFilter.HasValue || entry.data.Type == _dismantleFilter.Value;
    }

    private void UpdateDismantleMode(float dt)
    {
        Camera3D cam = _player!.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * BuildReach;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _hoveredStructureId = -1;
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node colNode && colNode.HasMeta("structure_id"))
        {
            int sid = colNode.GetMeta("structure_id").AsInt32();
            if (_placed.ContainsKey(sid))
            {
                _hoveredStructureId = sid;
            }
        }

        if (Input.IsKeyPressed(Key.Ctrl) && _hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId))
        {
            if (_dismantleSelection.Count < 30)
            {
                _dismantleSelection.Add(_hoveredStructureId);
            }
        }

        var activeHighlights = new HashSet<int>();
        foreach (int id in _dismantleSelection)
        {
            if (_placed.ContainsKey(id)) activeHighlights.Add(id);
        }
        if (_hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId))
        {
            activeHighlights.Add(_hoveredStructureId);
        }

        ApplyDismantleHighlights(activeHighlights);

        if (Input.IsMouseButtonPressed(MouseButton.Left) && activeHighlights.Count > 0)
        {
            _dismantleHoldTimer += dt;
            if (_dismantleHoldTimer >= DismantleDuration)
            {
                ExecuteDismantle(activeHighlights);
                _dismantleHoldTimer = 0.0f;
            }
        }
        else
        {
            _dismantleHoldTimer = 0.0f;
        }
    }

    private void ExecuteDismantle(HashSet<int> targets)
    {
        bool removedBelt = false;
        int removedCount = 0;

        foreach (int id in targets)
        {
            if (!_placed.TryGetValue(id, out var entry)) continue;
            if (entry.data.Type == StructureType.Belt) removedBelt = true;
            UnregisterSimulationEntity(entry.data);
            entry.node.QueueFree();
            _placed.Remove(id);
            removedCount++;
        }

        _dismantleSelection.Clear();
        _highlightedIds.Clear();
        _hoveredStructureId = -1;

        if (removedBelt)
        {
            RefreshBeltLevers();
        }

        if (removedCount > 0)
        {
            ActionToast?.Invoke($"Dismantled {removedCount} structure{(removedCount == 1 ? "" : "s")}");
        }
    }

    private void ApplyDismantleHighlights(HashSet<int> desired)
    {
        foreach (int oldId in _highlightedIds)
        {
            if (!desired.Contains(oldId) && _placed.TryGetValue(oldId, out var oldEntry))
            {
                SetNodeHighlight(oldEntry.node, false);
            }
        }

        foreach (int id in desired)
        {
            if (!_highlightedIds.Contains(id) && _placed.TryGetValue(id, out var entry))
            {
                SetNodeHighlight(entry.node, true);
            }
        }

        _highlightedIds.Clear();
        foreach (int id in desired) _highlightedIds.Add(id);
    }

    private void ClearDismantleHighlights()
    {
        if (_highlightedIds.Count == 0) return;

        foreach (int id in _highlightedIds)
        {
            if (_placed.TryGetValue(id, out var entry))
            {
                SetNodeHighlight(entry.node, false);
            }
        }
        _highlightedIds.Clear();
    }

    private void UnregisterSimulationEntity(PlacedStructure data)
    {
        if (_simRunner == null) return;

        if (data.Type == StructureType.Belt)
        {
            _simRunner.World.UnregisterBelt(data.Id);
        }
        else if (data.Type == StructureType.FluidPipe)
        {
            _simRunner.World.UnregisterPipe(data.Id);
            _factoryVisuals?.UntrackPipeVisual(data.Id);
        }
        else if (PlacedStructure.IsMachine(data.Type))
        {
            _simRunner.World.UnregisterMachine(data.Id);
            _factoryVisuals?.UntrackMachineVisual(data.Id);
        }
    }

    private void SetNodeHighlight(Node3D structureNode, bool on)
    {
        foreach (Node child in structureNode.GetChildren())
        {
            if (child is MeshInstance3D mesh)
            {
                mesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
            }
            else if (child is Node3D sub)
            {
                foreach (Node grand in sub.GetChildren())
                {
                    if (grand is MeshInstance3D gMesh)
                    {
                        gMesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
                    }
                }
            }
        }
    }

    private void HandlePrimaryClick()
    {
        if (_currentPreview.Count == 0) return;

        if (_buildMode == BuildMode.Single)
        {
            PlacementCandidate c = _currentPreview[0];
            if (c.Valid)
            {
                SpawnStructure(c);
                if (_selectedType == StructureType.Belt) RefreshBeltLevers();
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

        bool placedAnyBelt = false;
        foreach (PlacementCandidate c in _currentPreview)
        {
            if (c.Valid)
            {
                SpawnStructure(c);
                if (_selectedType == StructureType.Belt) placedAnyBelt = true;
            }
        }
        _anchorActive = false;

        if (placedAnyBelt)
        {
            RefreshBeltLevers();
        }
    }

    private void UpdatePlacementPreview()
    {
        Camera3D cam = _player!.ActiveCamera;
        WorldGrid grid = _terrain!.Grid!;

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
            BuildMultiPreview(grid, _anchorPoint, endCand);
            RenderPreviewGhosts();
            _guidesRoot.Visible = hardSnap;
            if (hardSnap && _currentPreview.Count > 0) _guidesRoot.Position = _currentPreview[^1].WorldPos;
            return;
        }

        Vector3 end = origin + forward * BuildReach;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0)
        {
            HideAllGhosts();
            _guidesRoot.Visible = false;
            _hoveredStructureId = -1;
            return;
        }

        Vector3 hitPos = hit["position"].AsVector3();
        Vector3 hitNormal = hit["normal"].AsVector3();
        var colliderObj = hit["collider"].AsGodotObject();

        _hoveredStructureId = -1;
        PlacedStructure? hitStruct = null;
        if (colliderObj is Node colNode && colNode.HasMeta("structure_id"))
        {
            int sid = colNode.GetMeta("structure_id").AsInt32();
            if (_placed.TryGetValue(sid, out var entry))
            {
                _hoveredStructureId = sid;
                hitStruct = entry.data;
            }
        }

        PlacementCandidate cursor = ComputeSingleCandidate(grid, hitPos, hitNormal, hitStruct, hardSnap, gridless);

        _currentPreview.Clear();
        if (_buildMode == BuildMode.Single || !_anchorActive || gridless)
        {
            _currentPreview.Add(cursor);
        }
        else
        {
            BuildMultiPreview(grid, _anchorPoint, cursor);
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

    private static float IntersectVerticalAnchorPlaneY(Vector3 rayOrigin, Vector3 rayDir, Vector3 anchorPos)
    {
        Vector3 toAnchor = anchorPos - rayOrigin;
        Vector3 horiz = new(toAnchor.X, 0.0f, toAnchor.Z);
        float horizDist = horiz.Length();
        Vector3 rayHoriz = new(rayDir.X, 0.0f, rayDir.Z);
        float rayHorizLen = rayHoriz.Length();

        if (rayHorizLen < 0.05f) return anchorPos.Y + 6.0f;

        float t = horizDist / rayHorizLen;
        return rayOrigin.Y + rayDir.Y * t;
    }

    private PlacementCandidate ComputeSingleCandidate(
        WorldGrid grid,
        Vector3 hitPos,
        Vector3 hitNormal,
        PlacedStructure? hitStruct,
        bool hardSnap,
        bool gridless)
    {
        if (gridless)
        {
            var (fgx, fgz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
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

        if (_selectedType == StructureType.Floor)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Floor)
            {
                Vector3 structCenter = new((hitStruct.GridX + 0.5f) * grid.TileSize, hitStruct.BaseY, (hitStruct.GridZ + 0.5f) * grid.TileSize);
                (int ox, int oz) = PickEdgeOffset(hitPos - structCenter, hitNormal);
                gx = hitStruct.GridX + ox;
                gz = hitStruct.GridZ + oz;
                baseY = hitStruct.BaseY;
            }
            else
            {
                (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * grid.TileSize;
                float wz = (gz + 0.5f) * grid.TileSize;
                float groundY = grid.SampleHeightAtWorld(wx, wz);
                baseY = hardSnap ? Mathf.Round(groundY * 2.0f) / 2.0f : Mathf.Round(groundY * 4.0f) / 4.0f;
                if (grid.InBounds(gx, gz) && grid.GetTile(gx, gz).IsWater)
                {
                    validRule = false;
                }
            }
        }
        else if (_selectedType == StructureType.Wall)
        {
            if (hitStruct != null && hitStruct.Type == StructureType.Floor)
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                baseY = hitStruct.BaseY + StructureMeshFactory.FloorThickness;
                Vector3 structCenter = new((gx + 0.5f) * grid.TileSize, hitStruct.BaseY, (gz + 0.5f) * grid.TileSize);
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
                (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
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
                Vector3 structCenter = new((hitStruct.GridX + 0.5f) * grid.TileSize, hitStruct.BaseY, (hitStruct.GridZ + 0.5f) * grid.TileSize);
                (int ox, int oz) = PickEdgeOffset(hitPos - structCenter, hitNormal);
                gx = hitStruct.GridX + ox;
                gz = hitStruct.GridZ + oz;
                baseY = hitStruct.BaseY;
            }
            else
            {
                (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
                baseY = hitPos.Y;
                validRule = false;
            }
        }
        else if (_selectedType == StructureType.Stairs || PlacedStructure.IsMachine(_selectedType))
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
                (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
                float wx = (gx + 0.5f) * grid.TileSize;
                float wz = (gz + 0.5f) * grid.TileSize;
                baseY = Mathf.Round(grid.SampleHeightAtWorld(wx, wz) * 4.0f) / 4.0f;
            }
        }
        else
        {
            if (hitStruct != null && (hitStruct.Type == StructureType.Belt || hitStruct.Type == StructureType.FluidPipe) && hitStruct.Type == _selectedType)
            {
                Vector3 structCenter = new((hitStruct.GridX + 0.5f) * grid.TileSize, hitStruct.BaseY, (hitStruct.GridZ + 0.5f) * grid.TileSize);
                (int ox, int oz) = PickEdgeOffset(hitPos - structCenter, hitNormal);
                gx = hitStruct.GridX + ox;
                gz = hitStruct.GridZ + oz;
                baseY = ComputeBeltTerrainAdaptedY(grid, gx, gz);
                yaw = OffsetToYaw(ox, oz, _yawSteps);
            }
            else if (hitStruct != null && (hitStruct.Type == StructureType.Floor || hitStruct.Type == StructureType.Roof))
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                float thick = hitStruct.Type == StructureType.Floor ? StructureMeshFactory.FloorThickness : StructureMeshFactory.RoofThickness;
                baseY = hitStruct.BaseY + thick + 0.28f;
            }
            else
            {
                (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
                baseY = ComputeBeltTerrainAdaptedY(grid, gx, gz);
            }
        }

        bool inBounds = grid.InBounds(gx, gz);
        bool occupied = inBounds && IsOccupied(_selectedType, gx, gz, baseY, yaw);

        return new PlacementCandidate
        {
            WorldPos = new Vector3((gx + 0.5f) * grid.TileSize, baseY, (gz + 0.5f) * grid.TileSize),
            GridX = gx,
            GridZ = gz,
            BaseY = baseY,
            YawSteps = yaw,
            Valid = inBounds && validRule && !occupied
        };
    }

    private float ComputeBeltTerrainAdaptedY(WorldGrid grid, int gx, int gz)
    {
        if (!grid.InBounds(gx, gz)) return 0.0f;

        float wx = (gx + 0.5f) * grid.TileSize;
        float wz = (gz + 0.5f) * grid.TileSize;
        float groundY = grid.SampleHeightAtWorld(wx, wz) + BeltGroundClearance;

        foreach (var entry in _placed.Values)
        {
            PlacedStructure s = entry.data;
            if ((s.Type == StructureType.Floor || s.Type == StructureType.Roof) && s.GridX == gx && s.GridZ == gz)
            {
                float deckY = s.BaseY + (s.Type == StructureType.Floor ? StructureMeshFactory.FloorThickness : StructureMeshFactory.RoofThickness) + 0.28f;
                if (deckY > groundY) groundY = deckY;
            }
        }

        return groundY;
    }

    private void BuildMultiPreview(WorldGrid grid, PlacementCandidate start, PlacementCandidate end)
    {
        const int maxSpan = 16;

        if (_buildMode == BuildMode.Horizontal)
        {
            int dx = end.GridX - start.GridX;
            int dz = end.GridZ - start.GridZ;
            int steps;
            int stepX = 0;
            int stepZ = 0;

            if (Mathf.Abs(dx) >= Mathf.Abs(dz))
            {
                steps = Mathf.Min(Mathf.Abs(dx), maxSpan);
                stepX = dx >= 0 ? 1 : -1;
            }
            else
            {
                steps = Mathf.Min(Mathf.Abs(dz), maxSpan);
                stepZ = dz >= 0 ? 1 : -1;
            }

            if (_selectedType == StructureType.Belt || _selectedType == StructureType.FluidPipe)
            {
                int yaw = OffsetToYaw(stepX, stepZ, start.YawSteps);
                var pts = new List<(int gx, int gz, int yaw, int turn)>();
                for (int i = 0; i <= steps; i++)
                {
                    pts.Add((start.GridX + stepX * i, start.GridZ + stepZ * i, yaw, 0));
                }
                AddTerrainAdaptedBeltChain(grid, pts);
            }
            else
            {
                for (int i = 0; i <= steps; i++)
                {
                    AddGridCandidate(grid, start.GridX + stepX * i, start.GridZ + stepZ * i, start.BaseY, start.YawSteps, 0, 0f);
                }
            }
        }
        else if (_buildMode == BuildMode.Vertical)
        {
            if (_selectedType != StructureType.Wall && _selectedType != StructureType.Floor) return;

            float stepH = _selectedType == StructureType.Wall
                ? StructureMeshFactory.WallHeight
                : StructureMeshFactory.WallHeight;
            int count = Mathf.Clamp(Mathf.RoundToInt((end.BaseY - start.BaseY) / stepH), 0, 10);
            for (int i = 0; i <= count; i++)
            {
                AddGridCandidate(grid, start.GridX, start.GridZ, start.BaseY + i * stepH, start.YawSteps, 0, 0f);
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
                    float y = _selectedType == StructureType.Belt ? ComputeBeltTerrainAdaptedY(grid, x, z) : start.BaseY;
                    AddGridCandidate(grid, x, z, y, start.YawSteps, 0, 0f);
                }
            }
        }
        else if (_buildMode == BuildMode.AutoConnect)
        {
            int cx = start.GridX;
            int cz = start.GridZ;
            int tx = Mathf.Clamp(end.GridX, start.GridX - maxSpan, start.GridX + maxSpan);
            int tz = Mathf.Clamp(end.GridZ, start.GridZ - maxSpan, start.GridZ + maxSpan);

            int sx = tx >= cx ? 1 : -1;
            int sz = tz >= cz ? 1 : -1;

            int xYaw = _selectedType == StructureType.Belt ? OffsetToYaw(sx, 0, start.YawSteps) : start.YawSteps;
            int zYaw = _selectedType == StructureType.Belt ? OffsetToYaw(0, sz, start.YawSteps) : start.YawSteps;

            bool hasX = cx != tx;
            bool hasZ = cz != tz;

            if (_selectedType == StructureType.Belt || _selectedType == StructureType.FluidPipe)
            {
                var pts = new List<(int gx, int gz, int yaw, int turn)>();
                while (cx != tx)
                {
                    pts.Add((cx, cz, xYaw, 0));
                    cx += sx;
                }

                int cornerTurn = 0;
                int cornerYaw = zYaw;
                if (hasX && hasZ)
                {
                    cornerYaw = xYaw;
                    int diff = (zYaw - xYaw + 4) % 4;
                    cornerTurn = diff == 3 ? 1 : -1;
                }

                pts.Add((cx, cz, cornerYaw, cornerTurn));

                while (cz != tz)
                {
                    cz += sz;
                    pts.Add((cx, cz, zYaw, 0));
                }

                AddTerrainAdaptedBeltChain(grid, pts);
            }
            else
            {
                while (cx != tx)
                {
                    AddGridCandidate(grid, cx, cz, start.BaseY, xYaw, 0, 0f);
                    cx += sx;
                }
                while (cz != tz)
                {
                    AddGridCandidate(grid, cx, cz, start.BaseY, zYaw, 0, 0f);
                    cz += sz;
                }
                AddGridCandidate(grid, cx, cz, start.BaseY, zYaw, 0, 0f);
            }
        }
    }

    private void AddTerrainAdaptedBeltChain(WorldGrid grid, List<(int gx, int gz, int yaw, int turn)> pts)
    {
        float[] ys = new float[pts.Count];
        for (int i = 0; i < pts.Count; i++)
        {
            ys[i] = ComputeBeltTerrainAdaptedY(grid, pts[i].gx, pts[i].gz);
        }

        for (int i = 0; i < pts.Count; i++)
        {
            float pitch = 0.0f;
            if (pts[i].turn == 0 && pts.Count > 1)
            {
                float yPrev = i > 0 ? ys[i - 1] : ys[i];
                float yNext = i < pts.Count - 1 ? ys[i + 1] : ys[i];
                float dy = (yNext - yPrev) * (i > 0 && i < pts.Count - 1 ? 0.5f : 1.0f);
                pitch = Mathf.Clamp(Mathf.Atan2(dy, grid.TileSize), -0.45f, 0.45f);
            }

            AddGridCandidate(grid, pts[i].gx, pts[i].gz, ys[i], pts[i].yaw, pts[i].turn, pitch);
        }
    }

    private void AddGridCandidate(WorldGrid grid, int gx, int gz, float baseY, int yaw, int beltTurn, float slopePitch)
    {
        bool inBounds = grid.InBounds(gx, gz);
        bool occupied = inBounds && IsOccupied(_selectedType, gx, gz, baseY, yaw);
        _currentPreview.Add(new PlacementCandidate
        {
            WorldPos = new Vector3((gx + 0.5f) * grid.TileSize, baseY, (gz + 0.5f) * grid.TileSize),
            GridX = gx,
            GridZ = gz,
            BaseY = baseY,
            YawSteps = yaw,
            BeltTurn = beltTurn,
            SlopePitch = slopePitch,
            Valid = inBounds && !occupied
        });
    }

    private static (int ox, int oz) PickEdgeOffset(Vector3 localPos, Vector3 hitNormal)
    {
        if (Mathf.Abs(hitNormal.X) > 0.6f) return (hitNormal.X > 0 ? 1 : -1, 0);
        if (Mathf.Abs(hitNormal.Z) > 0.6f) return (0, hitNormal.Z > 0 ? 1 : -1);

        if (Mathf.Abs(localPos.X) >= Mathf.Abs(localPos.Z))
        {
            return (localPos.X >= 0.0f ? 1 : -1, 0);
        }
        return (0, localPos.Z >= 0.0f ? 1 : -1);
    }

    private static int PickEdgeYaw(Vector3 localPos)
    {
        if (Mathf.Abs(localPos.Z) >= Mathf.Abs(localPos.X))
        {
            return localPos.Z <= 0.0f ? 0 : 2;
        }
        return localPos.X < 0.0f ? 1 : 3;
    }

    private static int OffsetToYaw(int ox, int oz, int fallback)
    {
        if (oz < 0) return 0;
        if (ox < 0) return 1;
        if (oz > 0) return 2;
        if (ox > 0) return 3;
        return fallback;
    }

    private static (int dx, int dz) YawToOffset(int yaw) => ((yaw % 4 + 4) % 4) switch
    {
        0 => (0, -1),
        1 => (-1, 0),
        2 => (0, 1),
        3 => (1, 0),
        _ => (0, -1)
    };

    private void RenderPreviewGhosts()
    {
        while (_ghostPool.Count < _currentPreview.Count)
        {
            var g = new MeshInstance3D
            {
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _ghostsRoot.AddChild(g);
            _ghostPool.Add(g);
        }

        for (int i = 0; i < _ghostPool.Count; i++)
        {
            if (i < _currentPreview.Count)
            {
                PlacementCandidate c = _currentPreview[i];
                _ghostPool[i].Mesh = GetMeshForCandidate(_selectedType, c.BeltTurn);
                _ghostPool[i].Position = c.WorldPos;
                _ghostPool[i].Rotation = new Vector3(c.SlopePitch, c.YawSteps * Mathf.Pi * 0.5f, 0.0f);
                _ghostPool[i].MaterialOverride = c.Valid ? _ghostValidMaterial : _ghostInvalidMaterial;
                _ghostPool[i].Visible = true;
            }
            else
            {
                _ghostPool[i].Visible = false;
            }
        }
    }

    private ArrayMesh GetMeshForCandidate(StructureType type, int beltTurn)
    {
        if (type == StructureType.Belt)
        {
            if (beltTurn > 0) return _beltCornerRightMesh;
            if (beltTurn < 0) return _beltCornerLeftMesh;
        }
        if (type == StructureType.FluidPipe)
        {
            if (beltTurn > 0) return _pipeCornerRightMesh;
            if (beltTurn < 0) return _pipeCornerLeftMesh;
        }
        return GetCachedMesh(type);
    }

    private void HideAllGhosts()
    {
        for (int i = 0; i < _ghostPool.Count; i++)
        {
            _ghostPool[i].Visible = false;
        }
    }

    private void BuildAlignmentGuides()
    {
        _guidesRoot = new Node3D { Name = "AlignmentGuides", Visible = false };
        AddChild(_guidesRoot);

        AddGuideBeam(_guidesRoot, new Vector3(32.0f, 0.05f, 0.05f));
        AddGuideBeam(_guidesRoot, new Vector3(0.05f, 0.05f, 32.0f));
        AddGuideBeam(_guidesRoot, new Vector3(0.05f, 14.0f, 0.05f));
    }

    private void AddGuideBeam(Node3D parent, Vector3 size)
    {
        var beam = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = _guideLineMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(beam);
    }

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

    private void SpawnStructure(PlacementCandidate c)
    {
        var data = new PlacedStructure(_nextId++, _selectedType, c.GridX, c.GridZ, c.BaseY, c.YawSteps, c.BeltTurn, c.SlopePitch);
        Node3D root = BuildStructureNode(data, c.WorldPos);
        _structuresRoot.AddChild(root);
        _placed[data.Id] = (data, root);
        RegisterSimulationEntity(data, root, c.WorldPos);
    }

    private void RegisterSimulationEntity(PlacedStructure data, Node3D root, Vector3 worldPos)
    {
        if (_simRunner == null) return;

        if (data.Type == StructureType.Belt)
        {
            var seg = new BeltSegment(
                data.Id, data.GridX, data.GridZ,
                worldPos.X, worldPos.Y, worldPos.Z,
                data.YawSteps, data.BeltTurn, data.SlopePitch);
            _simRunner.World.RegisterBelt(seg);
        }
        else if (data.Type == StructureType.FluidPipe)
        {
            var pipe = new PipeSegment(
                data.Id, data.GridX, data.GridZ,
                worldPos.X, worldPos.Y, worldPos.Z,
                data.YawSteps, data.BeltTurn);
            _simRunner.World.RegisterPipe(pipe);
            _factoryVisuals?.TrackPipeVisual(data.Id, root);
        }
        else if (PlacedStructure.IsMachine(data.Type))
        {
            MachineKind kind = PlacedStructure.ToMachineKind(data.Type);
            ItemId extractOre = FindNearbyOreForMiner(worldPos);
            ItemId waterSource = FindNearbyWaterForBoiler(data.GridX, data.GridZ);

            var machine = new FactoryMachine(
                data.Id, kind, data.GridX, data.GridZ,
                worldPos.X, worldPos.Y, worldPos.Z,
                data.YawSteps,
                extractionSource: extractOre,
                fluidOutput: waterSource);
            _simRunner.World.RegisterMachine(machine);
            _factoryVisuals?.TrackMachineVisual(data.Id, root);
        }
    }

    private ItemId FindNearbyOreForMiner(Vector3 worldPos)
    {
        if (_terrain?.Grid == null) return ItemId.None;

        foreach (MineralDeposit d in _terrain.Grid.Deposits)
        {
            float dx = d.WorldX - worldPos.X;
            float dz = d.WorldZ - worldPos.Z;
            if (dx * dx + dz * dz <= 6.5f * 6.5f)
            {
                return ItemCatalog.FromOre(d.Ore);
            }
        }
        return ItemId.None;
    }

    private ItemId FindNearbyWaterForBoiler(int gx, int gz)
    {
        if (_terrain?.Grid == null) return ItemId.None;

        for (int dz = -4; dz <= 4; dz++)
        {
            for (int dx = -4; dx <= 4; dx++)
            {
                int nx = gx + dx;
                int nz = gz + dz;
                if (!_terrain.Grid.InBounds(nx, nz)) continue;
                GridTile tile = _terrain.Grid.GetTile(nx, nz);
                if (tile.IsWater)
                {
                    return tile.WaterType == WaterResource.Brine ? ItemId.Brine : ItemId.FreshWater;
                }
            }
        }
        return ItemId.FreshWater;
    }

    private Node3D BuildStructureNode(PlacedStructure data, Vector3 worldPos)
    {
        var root = new Node3D
        {
            Name = $"Structure_{data.Id}_{data.Type}",
            Position = worldPos,
            Rotation = new Vector3(data.SlopePitch, data.YawSteps * Mathf.Pi * 0.5f, 0.0f)
        };

        if (PlacedStructure.IsMachine(data.Type))
        {
            MachineArchetype arch = data.Type switch
            {
                StructureType.ManualBloomery => MachineArchetype.ManualBloomery,
                StructureType.WaterBoiler => MachineArchetype.WaterBoiler,
                StructureType.SteamMiner => MachineArchetype.SteamMiner,
                StructureType.ElectricMiner => MachineArchetype.ElectricMiner,
                StructureType.LaserOpticMiner => MachineArchetype.LaserOpticMiner,
                StructureType.Smelter => MachineArchetype.Smelter,
                StructureType.ChemicalReactor => MachineArchetype.ChemicalReactor,
                StructureType.PcbAssembler => MachineArchetype.PcbAssembler,
                _ => MachineArchetype.ManualBloomery
            };

            Node3D machineVis = AssetCatalog.CreateMachineVisual(arch, _floorMaterial, _leverMaterial);
            machineVis.Name = "MachineVisual";
            root.AddChild(machineVis);
        }
        else if (data.Type == StructureType.FluidPipe)
        {
            if (data.BeltTurn == 0)
            {
                Node3D pipeVis = FluidPipeFactory.CreateStraightPipe(_floorMaterial);
                pipeVis.Name = "PipeVisual";
                root.AddChild(pipeVis);
            }
            else
            {
                root.AddChild(new MeshInstance3D
                {
                    Name = "Mesh",
                    Mesh = GetMeshForCandidate(data.Type, data.BeltTurn),
                    MaterialOverride = _floorMaterial
                });
            }

            if (_terrain?.Grid != null)
            {
                float groundY = _terrain.Grid.SampleHeightAtWorld(worldPos.X, worldPos.Z);
                float postH = worldPos.Y - groundY;
                if (postH > 0.12f)
                {
                    root.AddChild(new MeshInstance3D
                    {
                        Name = "SupportPost",
                        Mesh = FluidPipeFactory.BuildPipePostMesh(postH + 0.25f),
                        MaterialOverride = _floorMaterial
                    });
                }
            }
        }
        else
        {
            Material mat = data.Type switch
            {
                StructureType.Wall => _wallMaterial,
                StructureType.Belt => _beltMaterial,
                _ => _floorMaterial
            };

            root.AddChild(new MeshInstance3D
            {
                Name = "Mesh",
                Mesh = GetMeshForCandidate(data.Type, data.BeltTurn),
                MaterialOverride = mat
            });
        }

        Shape3D colShape = StructureMeshFactory.CreateColliderShape(data.Type, out Vector3 colOffset);
        var body = new StaticBody3D { Name = "Collider" };
        body.SetMeta("structure_id", data.Id);

        if (data.Type == StructureType.Belt)
        {
            Vector3 beltDir = ComputeBeltPushDir(data);
            body.SetMeta("belt_dir", beltDir);

            if (_terrain?.Grid != null)
            {
                float groundY = _terrain.Grid.SampleHeightAtWorld(worldPos.X, worldPos.Z);
                float postH = worldPos.Y - groundY;
                if (postH > 0.12f)
                {
                    var post = new MeshInstance3D
                    {
                        Name = "SupportPost",
                        Mesh = StructureMeshFactory.BuildBeltPostMesh(postH + 0.25f),
                        MaterialOverride = _floorMaterial,
                        Rotation = new Vector3(-data.SlopePitch, 0.0f, 0.0f)
                    };
                    root.AddChild(post);
                }
            }
        }

        var shape = new CollisionShape3D
        {
            Position = colOffset,
            Shape = colShape
        };
        body.AddChild(shape);
        root.AddChild(body);

        return root;
    }

    private static Vector3 ComputeBeltPushDir(PlacedStructure belt)
    {
        int outYaw = belt.BeltTurn == 0
            ? belt.YawSteps
            : (belt.YawSteps + (belt.BeltTurn > 0 ? 3 : 1)) % 4;
        var (dx, dz) = YawToOffset(outYaw);
        return new Vector3(dx, 0.0f, dz).Normalized();
    }

    private void RefreshBeltLevers()
    {
        var belts = new List<(PlacedStructure data, Node3D node)>();
        foreach (var entry in _placed.Values)
        {
            if (entry.data.Type == StructureType.Belt)
            {
                belts.Add(entry);
            }
        }

        foreach (var (data, node) in belts)
        {
            Node? existing = node.GetNodeOrNull("ReverseLever");
            existing?.QueueFree();

            int neighborCount = 0;
            foreach (var (other, _) in belts)
            {
                if (other.Id == data.Id) continue;
                int dist = Mathf.Abs(other.GridX - data.GridX) + Mathf.Abs(other.GridZ - data.GridZ);
                if (dist == 1) neighborCount++;
            }

            if (neighborCount <= 1)
            {
                var leverRoot = new Node3D
                {
                    Name = "ReverseLever",
                    Position = new Vector3(0.84f, 0.08f, 0.0f)
                };

                var leverMesh = new MeshInstance3D
                {
                    Mesh = _redLeverMesh,
                    MaterialOverride = _leverMaterial
                };
                leverRoot.AddChild(leverMesh);

                var leverBody = new StaticBody3D { Name = "LeverCollider" };
                leverBody.SetMeta("belt_lever_id", data.Id);
                leverBody.AddChild(new CollisionShape3D
                {
                    Position = new Vector3(0.0f, 0.25f, 0.0f),
                    Shape = new BoxShape3D { Size = new Vector3(0.45f, 0.65f, 0.45f) }
                });
                leverRoot.AddChild(leverBody);

                node.AddChild(leverRoot);
            }
        }
    }

    private void ReverseConnectedBeltNetwork(int startBeltId)
    {
        if (!_placed.TryGetValue(startBeltId, out var startEntry) || startEntry.data.Type != StructureType.Belt)
        {
            return;
        }

        var visited = new HashSet<int>();
        var queue = new Queue<int>();
        visited.Add(startBeltId);
        queue.Enqueue(startBeltId);

        while (queue.Count > 0)
        {
            int curId = queue.Dequeue();
            PlacedStructure cur = _placed[curId].data;

            foreach (var entry in _placed.Values)
            {
                if (entry.data.Type != StructureType.Belt || visited.Contains(entry.data.Id)) continue;
                int dist = Mathf.Abs(entry.data.GridX - cur.GridX) + Mathf.Abs(entry.data.GridZ - cur.GridZ);
                if (dist == 1)
                {
                    visited.Add(entry.data.Id);
                    queue.Enqueue(entry.data.Id);
                }
            }
        }

        foreach (int id in visited)
        {
            var (data, oldNode) = _placed[id];
            Vector3 pos = oldNode.Position;

            if (data.BeltTurn == 0)
            {
                data.YawSteps = (data.YawSteps + 2) % 4;
                data.SlopePitch = -data.SlopePitch;
            }
            else
            {
                int oldOutYaw = (data.YawSteps + (data.BeltTurn > 0 ? 3 : 1)) % 4;
                data.YawSteps = (oldOutYaw + 2) % 4;
                data.BeltTurn = -data.BeltTurn;
            }

            oldNode.QueueFree();
            Node3D rebuilt = BuildStructureNode(data, pos);
            _structuresRoot.AddChild(rebuilt);
            _placed[id] = (data, rebuilt);

            if (_simRunner != null && _simRunner.World.Belts.TryGetValue(id, out BeltSegment? simBelt))
            {
                simBelt.YawSteps = data.YawSteps;
                simBelt.BeltTurn = data.BeltTurn;
                simBelt.SlopePitch = data.SlopePitch;
            }
        }

        _simRunner?.World.RebuildTopology();
        RefreshBeltLevers();
        ActionToast?.Invoke($"Reversed belt line ({visited.Count} segments)");
    }

    private void TryRemoveHovered()
    {
        if (_hoveredStructureId <= 0) return;
        if (!_placed.TryGetValue(_hoveredStructureId, out var entry)) return;

        bool wasBelt = entry.data.Type == StructureType.Belt;
        entry.node.QueueFree();
        _placed.Remove(_hoveredStructureId);
        _hoveredStructureId = -1;

        if (wasBelt)
        {
            RefreshBeltLevers();
        }
    }

    private ArrayMesh GetCachedMesh(StructureType type)
    {
        if (!_meshCache.TryGetValue(type, out ArrayMesh? mesh))
        {
            mesh = StructureMeshFactory.BuildStructureMesh(type);
            _meshCache[type] = mesh;
        }
        return mesh;
    }
}
