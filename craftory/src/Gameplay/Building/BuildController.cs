using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * BuildController.cs (Core)
 * Construction, spline routing, dismantling, and world-interact ([F]) controller.
 * Split across partial files by responsibility:
 *   - BuildController.cs              : Core state, build costs, lifecycle (_Ready/_Input/_PhysicsProcess), [F] interact
 *   - BuildController.Placement.cs    : Ghost previews, grid snapping, multi-build, spawning structures
 *   - BuildController.Splines.cs      : Curved belt/pipe routing, port snapping, inline addons
 *   - BuildController.Dismantle.cs    : Hold-to-remove dismantle mode, filters, highlights, refunds
 *   - BuildController.Persistence.cs  : Save/Load snapshot export/import and clearing world state
 */
public partial class BuildController : Node3D
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? FactoryVisualPath { get; set; }
    [Export] public float BuildReach { get; set; } = 28.0f;

    private const float DismantleDuration = 2.0f;
    private const float PortSnapRadius = 2.6f;
    private const float PoleHeightOffset = 1.44f;

    private static readonly StringName ColliderKey = new("collider");
    private static readonly StringName PositionKey = new("position");
    private static readonly StringName NormalKey = new("normal");
    private static readonly StringName CompanionDogMeta = new("companion_dog");
    private static readonly StringName BushIdMeta = new("bush_id");
    private static readonly StringName StructureIdMeta = new("structure_id");

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private FactoryVisualManager? _factoryVisuals;
    private PhysicsRayQueryParameters3D? _playerRayQuery;
    private Godot.Collections.Array<Rid>? _playerExclude;
    private PhysicsRayQueryParameters3D? _plainRayQuery;
    private bool _isLookingAtCompanionDog;
    private int _hoveredBushId = -1;
    public int HoveredBushId => _hoveredBushId;

    private ShaderMaterial _floorMaterial = null!;
    private ShaderMaterial _wallMaterial = null!;
    private ShaderMaterial _machineMaterial = null!;
    private ShaderMaterial _beltMaterial = null!;
    private ShaderMaterial _worldMaterial = null!;
    private StandardMaterial3D _ghostValidMaterial = null!;
    private StandardMaterial3D _ghostInvalidMaterial = null!;
    private StandardMaterial3D _guideLineMaterial = null!;
    private StandardMaterial3D _dismantleHighlightMaterial = null!;
    private StandardMaterial3D _portHighlightMaterial = null!;

    private Node3D _ghostsRoot = null!;
    private Node3D _guidesRoot = null!;
    private Node3D _structuresRoot = null!;
    private MeshInstance3D _splineGhost = null!;
    private MeshInstance3D _portHighlightMesh = null!;
    private MeshInstance3D _laserPreviewBeam = null!;
    private StandardMaterial3D _laserPreviewClearMat = null!;
    private StandardMaterial3D _laserPreviewBlockedMat = null!;

    private readonly List<MeshInstance3D> _ghostPool = new();
    private Node3D? _prefabGhostRoot;
    private StructureType? _prefabGhostType;
    private readonly Dictionary<int, (PlacedStructure data, Node3D node)> _placed = new();
    private readonly List<PlacementCandidate> _currentPreview = new();
    private ArrayMesh _redLeverMesh = null!;

    private int _nextId = 1;
    private StructureType _selectedType = StructureType.Floor;
    private BuildMode _buildMode = BuildMode.Single;
    private int _yawSteps;

    private bool _anchorActive;
    private PlacementCandidate _anchorPoint;
    private int _hoveredStructureId = -1;
    private int _inlineTargetSplineId = -1;

    private bool _splineStartActive;
    private Vector3 _splineStartPos;
    private Vector3 _splineStartDir;
    private int _splineStartPortId = -1;
    private int _autoStartPoleId = -1;
    private CubicHermiteSpline? _previewSpline;
    private int _previewEndPortId = -1;
    private Vector3 _previewEndPos;
    private Vector3 _previewEndDir;
    private bool _previewSplineValid;

    private bool _isDismantleMode;
    private StructureType? _dismantleFilter;
    private readonly HashSet<int> _dismantleSelection = new();
    private readonly HashSet<int> _highlightedIds = new();
    private float _dismantleHoldTimer;

    public event Action<StructureType>? StructureChanged;
    public event Action<BuildMode>? BuildModeChanged;
    public event Action<string>? ActionToast;
    public event Action<FactoryMachine>? MachineInspectRequested;
    public event Action<SplinePipe>? PipeInspectRequested;

    public StructureType SelectedType => _selectedType;
    private bool _buildModeEnabled;
    public BuildMode CurrentBuildMode => _buildMode;
    public int YawSteps => _yawSteps;
    public bool IsBuildModeActive => _buildModeEnabled;
    public bool IsDismantleMode => _isDismantleMode;

    /*
     * Enables or disables build mode, playing a UI click on state change and cleaning up
     * any active multi-build anchor or dismantle selection when turning off.
     */
    public void SetBuildMode(bool active)
    {
        if (_buildModeEnabled != active) IndustrialAudioManager.PlayUiClick();
        _buildModeEnabled = active;
        if (!active)
        {
            CancelAnchor();
            ExitDismantleMode();
        }
    }
    public StructureType? DismantleFilter => _dismantleFilter;
    public int DismantleTargetCount => _dismantleSelection.Count > 0
        ? _dismantleSelection.Count
        : (_hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId) ? 1 : 0);
    public float DismantleProgress => Mathf.Clamp(_dismantleHoldTimer / DismantleDuration, 0.0f, 1.0f);
    public bool HasHoveredStructure => _hoveredStructureId > 0;
    public bool IsAnchoring => _anchorActive || _splineStartActive;
    public string PylonLinkStatus { get; private set; } = "";
    public bool PylonOutOfRange { get; private set; }
    public bool IsSandboxMode => _simRunner == null || _simRunner.World.Progression.SandboxUnlockAll;

    /*
     * Checks whether the player's inventory contains every ingredient required
     * by BuildCostCatalog for the given structure type.
     * Always returns true in Sandbox mode (Progression.SandboxUnlockAll).
     * Flow: CanAffordStructure -> GetSelectedCostPreview (HUD) -> TryConsumeBuildCost (on LMB place).
     */
    public bool CanAffordStructure(StructureType type)
    {
        if (IsSandboxMode || _player == null) return true;
        RecipeIngredient[] cost = BuildCostCatalog.GetCost(type);
        for (int i = 0; i < cost.Length; i++)
        {
            if (_player.GetItemCount(cost[i].Item) < cost[i].Count) return false;
        }
        return true;
    }

    /*
     * Formats the currently selected structure's build cost for the bottom InteractionHud strip
     * (e.g. "14/1 ILMENITE ORE") and outputs whether the player can currently afford it.
     * Returns an empty string in Sandbox mode so no cost clutter is shown.
     */
    public string GetSelectedCostPreview(out bool canAfford)
    {
        if (IsSandboxMode)
        {
            canAfford = true;
            return "";
        }
        canAfford = CanAffordStructure(_selectedType);
        return BuildCostCatalog.FormatCost(_selectedType, _player != null ? _player.GetItemCount : null);
    }

    /*
     * Verifies affordability via CanAffordStructure and deducts every required ingredient
     * from PlayerController's inventory right before spawning a structure or spline.
     * Emits an ActionToast with the missing materials if the player cannot afford it.
     */
    private bool TryConsumeBuildCost(StructureType type)
    {
        if (IsSandboxMode || _player == null) return true;
        if (!CanAffordStructure(type))
        {
            ActionToast?.Invoke($"MISSING: {BuildCostCatalog.FormatCost(type, _player.GetItemCount)}");
            return false;
        }
        RecipeIngredient[] cost = BuildCostCatalog.GetCost(type);
        for (int i = 0; i < cost.Length; i++)
        {
            _player.TryConsumeItem(cost[i].Item, cost[i].Count);
        }
        return true;
    }

    /*
     * Returns 100% of a structure's BuildCostCatalog ingredients to the player's inventory
     * when dismantling a placed building or spline (no-op in Sandbox mode).
     */
    private void RefundBuildCost(StructureType type)
    {
        if (IsSandboxMode || _player == null) return;
        RecipeIngredient[] cost = BuildCostCatalog.GetCost(type);
        for (int i = 0; i < cost.Length; i++)
        {
            _player.AddItem(cost[i].Item, cost[i].Count);
        }
    }

    /*
     * Represents one snapped preview placement (world position, grid cell, height, 90-degree yaw, validity).
     */
    private struct PlacementCandidate
    {
        public Vector3 WorldPos;
        public int GridX;
        public int GridZ;
        public float BaseY;
        public int YawSteps;
        public bool Valid;
    }

    /*
     * Resolves sibling scene references, subscribes to PlayerController equipment/lever events,
     * preloads shared shaders/ghost materials, and creates the PlacedStructures, BuildGhosts,
     * spline preview, laser preview, port highlight, and alignment guide child nodes.
     */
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
                _player.BeltLeverPulled += ReverseSplineBelt;
            }
        }

        if (TerrainPath != null && !TerrainPath.IsEmpty)
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (FactoryVisualPath != null && !FactoryVisualPath.IsEmpty)
            _factoryVisuals = GetNodeOrNull<FactoryVisualManager>(FactoryVisualPath);

        var metalShader = GD.Load<Shader>("res://shaders/metal_structure.gdshader");
        _floorMaterial = new ShaderMaterial { Shader = metalShader };

        _wallMaterial = new ShaderMaterial { Shader = metalShader };
        _wallMaterial.SetShaderParameter("plate_size", 2.5f);
        _wallMaterial.SetShaderParameter("seam_width", 0.015f);
        _wallMaterial.SetShaderParameter("bolt_radius", 0.022f);
        _wallMaterial.SetShaderParameter("grain_strength", 0.016f);

        _machineMaterial = MeshBuilderUtil.LoadHeavyMachineMaterial();
        var outlinedMachineMat = OutlineUtil.WithOutline(_machineMaterial, 0.026f, 70.0f);
        if (outlinedMachineMat is ShaderMaterial sm) _machineMaterial = sm;
        var outlinedWallMat = OutlineUtil.WithOutline(_wallMaterial, 0.020f, 65.0f);
        if (outlinedWallMat is ShaderMaterial sw) _wallMaterial = sw;
        var outlinedFloorMat = OutlineUtil.WithOutline(_floorMaterial, 0.018f, 60.0f);
        if (outlinedFloorMat is ShaderMaterial sf) _floorMaterial = sf;

        _beltMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/conveyor_belt.gdshader") };
        _worldMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader") };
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

        _portHighlightMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.28f, 0.96f, 0.46f, 0.72f)
        };

        _structuresRoot = new Node3D { Name = "PlacedStructures" };
        AddChild(_structuresRoot);

        _ghostsRoot = new Node3D { Name = "BuildGhosts" };
        AddChild(_ghostsRoot);

        _splineGhost = new MeshInstance3D
        {
            Name = "SplineGhost",
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_splineGhost);

        _laserPreviewClearMat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.24f, 0.94f, 1.0f), 2.8f, 0.65f);
        _laserPreviewBlockedMat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.86f, 0.24f, 0.22f), 2.4f, 0.65f);
        _laserPreviewBeam = new MeshInstance3D
        {
            Name = "LaserPreviewBeam",
            Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = 1.0f, RadialSegments = 6 },
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_laserPreviewBeam);

        _portHighlightMesh = new MeshInstance3D
        {
            Name = "PortSnapHighlight",
            Mesh = new SphereMesh { Radius = 0.36f, Height = 0.72f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = _portHighlightMaterial,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_portHighlightMesh);

        BuildAlignmentGuides();
    }

    /*
     * Returns whether a given BuildMode (Single, Horizontal, Vertical, Grid, AutoConnect)
     * is allowed for the specified StructureType.
     */
    public static bool IsModeSupported(StructureType type, BuildMode mode)
    {
        if (PlacedStructure.IsSplineType(type)) return mode == BuildMode.AutoConnect;
        if (PlacedStructure.IsMachine(type) || PlacedStructure.IsRoutingBlock(type)) return mode == BuildMode.Single;
        if (mode == BuildMode.AutoConnect) return false;
        if (mode == BuildMode.Grid && (type == StructureType.Stairs || type == StructureType.Wall)) return false;
        if (mode == BuildMode.Vertical && type != StructureType.Wall && type != StructureType.Floor) return false;
        return true;
    }

    /*
     * Switches the active buildable StructureType, cancels any in-progress anchor/spline,
     * coerces _buildMode to a supported mode, and notifies HUD listeners.
     */
    public void SelectStructure(StructureType type)
    {
        if (_selectedType == type) return;
        _selectedType = type;
        CancelAnchor();

        if (PlacedStructure.IsSplineType(_selectedType))
        {
            _buildMode = BuildMode.AutoConnect;
        }
        else if (!IsModeSupported(_selectedType, _buildMode))
        {
            _buildMode = BuildMode.Single;
        }

        BuildModeChanged?.Invoke(_buildMode);
        StructureChanged?.Invoke(_selectedType);
    }

    /*
     * Advances _buildMode to the next BuildMode supported by _selectedType when [R] is pressed.
     */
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

    /*
     * Aborts any in-progress multi-build anchor or two-click spline drag and hides the spline ghost.
     */
    private void CancelAnchor()
    {
        _anchorActive = false;
        _splineStartActive = false;
        _splineStartPortId = -1;
        _autoStartPoleId = -1;
        _previewSpline = null;
        _splineGhost.Visible = false;
    }


    /*
     * Returns the FactoryMachine under the player's crosshair, or null if none is hovered.
     */
    public FactoryMachine? GetHoveredMachine()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.Machines.GetValueOrDefault(_hoveredStructureId);
    }

    /*
     * Returns the SplinePipe under the player's crosshair, or null if none is hovered.
     */
    public SplinePipe? GetHoveredSplinePipe()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.SplinePipes.GetValueOrDefault(_hoveredStructureId);
    }

    /*
     * Returns the SplineBelt under the player's crosshair, or null if none is hovered.
     */
    public SplineBelt? GetHoveredSplineBelt()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.SplineBelts.GetValueOrDefault(_hoveredStructureId);
    }

    /*
     * Handles build/dismantle/interact shortcuts: [Q] build mode, [X] dismantle mode, [F] interact,
     * [G] dismantle filter, [R] build mode style, scroll wheel 90-degree rotation, MMB eyedropper copy,
     * LMB placement/spline click, and RMB cancel.
     */
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (KeybindConfig.Matches(key, GameAction.ToggleBuild))
            {
                _buildModeEnabled = !_buildModeEnabled;
                if (!_buildModeEnabled)
                {
                    CancelAnchor();
                    ExitDismantleMode();
                }
                ActionToast?.Invoke(_buildModeEnabled ? "BUILD MODE: ON" : "BUILD MODE: OFF");
                return;
            }
            if (KeybindConfig.Matches(key, GameAction.DismantleMode))
            {
                if (_isDismantleMode)
                {
                    ExitDismantleMode();
                    ActionToast?.Invoke("DISMANTLE MODE: OFF");
                }
                else
                {
                    _isDismantleMode = true;
                    CancelAnchor();
                    ActionToast?.Invoke("DISMANTLE MODE: ON");
                }
                return;
            }
            if (key.Keycode == Key.F && !IsBuildModeActive && !_isDismantleMode)
            {
                TryInteractHoveredMachine();
                return;
            }
        }

        if ((!IsBuildModeActive && !_isDismantleMode) || Input.MouseMode != Input.MouseModeEnum.Captured) return;

        if (@event is InputEventKey bkey && bkey.Pressed && !bkey.Echo)
        {
            if (_isDismantleMode && KeybindConfig.Matches(bkey, GameAction.DismantleFilter))
            {
                ToggleDismantleFilter();
            }
            else if (!_isDismantleMode && KeybindConfig.Matches(bkey, GameAction.BuildMode))
            {
                CycleBuildMode();
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (!_isDismantleMode && mb.ButtonIndex == MouseButton.WheelUp)
            {
                _yawSteps = (_yawSteps + 1) % 4;
                GetViewport().SetInputAsHandled();
                return;
            }
            if (!_isDismantleMode && mb.ButtonIndex == MouseButton.WheelDown)
            {
                _yawSteps = (_yawSteps + 3) % 4;
                GetViewport().SetInputAsHandled();
                return;
            }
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
                if (PlacedStructure.IsSplineType(_selectedType))
                {
                    HandleSplineClick();
                }
                else
                {
                    HandlePrimaryClick();
                }
            }
            else if (mb.ButtonIndex == MouseButton.Right && IsAnchoring)
            {
                CancelAnchor();
            }
        }
    }

    /*
     * Routes per-frame raycasting and ghost visuals based on active mode:
     * idle inspect raycast, dismantle hold-to-remove, spline routing preview, or grid placement preview.
     */
    public override void _PhysicsProcess(double delta)
    {
        if (Input.MouseMode != Input.MouseModeEnum.Captured || _player == null || _terrain?.Generator == null)
        {
            HideAllGhosts();
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _guidesRoot.Visible = false;
            _hoveredStructureId = -1;
            _isLookingAtCompanionDog = false;
            _hoveredBushId = -1;
            _dismantleHoldTimer = 0.0f;
            ClearDismantleHighlights();
            return;
        }

        if (!IsBuildModeActive && !_isDismantleMode)
        {
            HideAllGhosts();
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _guidesRoot.Visible = false;
            _dismantleHoldTimer = 0.0f;
            ClearDismantleHighlights();
            UpdateInspectRaycast();
            return;
        }

        _isLookingAtCompanionDog = false;
        _hoveredBushId = -1;

        if (_isDismantleMode)
        {
            HideAllGhosts();
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _guidesRoot.Visible = false;
            UpdateDismantleMode((float)delta);
            return;
        }

        ClearDismantleHighlights();
        _dismantleHoldTimer = 0.0f;

        if (PlacedStructure.IsSplineType(_selectedType))
        {
            HideAllGhosts();
            UpdateSplinePreview();
        }
        else
        {
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            UpdatePlacementPreview();
        }
    }


    /*
     * Scans Marker3D children named `Port_*` on a newly spawned prefab's MachineVisual and registers
     * each port (BeltIn/Out, PipeIn/Out/Bi, Pole) with SimulationWorld.Ports. Returns the first port ID.
     */
    private int RegisterPortsFromPrefab(int ownerId, Node3D root)
    {
        if (_simRunner == null) return -1;

        Node3D? visual = root.GetNodeOrNull<Node3D>("MachineVisual");
        if (visual == null) return -1;

        int firstPortId = -1;
        foreach (Node child in visual.GetChildren())
        {
            if (child is not Marker3D marker) continue;
            string n = marker.Name.ToString();
            if (!n.StartsWith("Port_")) continue;

            PortType pt;
            if (n.StartsWith("Port_BeltIn")) pt = PortType.BeltIn;
            else if (n.StartsWith("Port_BeltOut")) pt = PortType.BeltOut;
            else if (n.StartsWith("Port_PipeIn")) pt = PortType.PipeIn;
            else if (n.StartsWith("Port_PipeOut")) pt = PortType.PipeOut;
            else if (n.StartsWith("Port_PipeBi")) pt = PortType.PipeBi;
            else pt = PortType.Pole;

            Vector3 worldPos = marker.GlobalPosition;
            Vector3 fwd = -marker.GlobalTransform.Basis.Z;
            ConnectionPort reg = _simRunner.World.Ports.RegisterPort(ownerId, pt, worldPos.X, worldPos.Y, worldPos.Z, fwd.X, fwd.Y, fwd.Z);
            if (firstPortId < 0) firstPortId = reg.PortId;
        }

        return firstPortId;
    }

    /*
     * Eyedropper (MMB): copies the hovered placed structure's type and yaw into the active build tool.
     */
    private void TryCopyHoveredStructure()
    {
        if (_hoveredStructureId <= 0 || !_placed.TryGetValue(_hoveredStructureId, out var entry)) return;

        ExitDismantleMode();
        CancelAnchor();
        _yawSteps = entry.data.YawSteps;
        SelectStructure(entry.data.Type);
        ActionToast?.Invoke($"Copied: {PlacedStructure.GetDisplayName(entry.data.Type)}");
    }

    /*
     * Handles [F] interaction when not in build/dismantle mode.
     * Priority order: Companion Dog -> Berry Bush -> Factory Machine (Inspector)
     * -> Spline Pipe (Flush/Inspect) -> Spline Belt (Collect items).
     */
    private void TryInteractHoveredMachine()
    {
        if (_player == null) return;

        if (_factoryVisuals?.Dog != null && IsLookingAtCompanionDog())
        {
            _factoryVisuals.Dog.Interact(_player);
            return;
        }

        if (_hoveredBushId > 0 && _factoryVisuals?.Bushes != null)
        {
            _factoryVisuals.Bushes.TryHarvestBush(_hoveredBushId, _player);
            return;
        }

        FactoryMachine? m = GetHoveredMachine();
        if (m != null)
        {
            MachineInspectRequested?.Invoke(m);
            return;
        }
        SplinePipe? p = GetHoveredSplinePipe();
        if (p != null)
        {
            IndustrialAudioManager.PlayPipeFlush();
            PipeInspectRequested?.Invoke(p);
            return;
        }
        SplineBelt? b = GetHoveredSplineBelt();
        if (b != null)
        {
            var collected = new List<ItemId>();
            int cleared = b.ClearItems(collected);
            for (int i = 0; i < collected.Count; i++) _player.AddItem(collected[i], 1);
            IndustrialAudioManager.PlayPipeFlush();
            ActionToast?.Invoke(cleared > 0 ? $"CLEARED {cleared} ITEMS FROM BELT" : "BELT IS ALREADY EMPTY");
        }
    }

    /*
     * Reuses a cached PhysicsRayQueryParameters3D excluding the player's collider RID.
     */
    private PhysicsRayQueryParameters3D PreparePlayerRay(Vector3 from, Vector3 to)
    {
        if (_playerRayQuery == null)
        {
            _playerRayQuery = PhysicsRayQueryParameters3D.Create(from, to);
            if (_player != null)
            {
                _playerExclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
                _playerRayQuery.Exclude = _playerExclude;
            }
        }
        else
        {
            _playerRayQuery.From = from;
            _playerRayQuery.To = to;
            if (_player != null)
            {
                Rid rid = _player.GetRid();
                if (_playerExclude == null)
                {
                    _playerExclude = new Godot.Collections.Array<Rid> { rid };
                    _playerRayQuery.Exclude = _playerExclude;
                }
                else if (_playerExclude.Count != 1 || _playerExclude[0] != rid)
                {
                    _playerExclude.Clear();
                    _playerExclude.Add(rid);
                    _playerRayQuery.Exclude = _playerExclude;
                }
            }
        }
        return _playerRayQuery;
    }

    /*
     * Reuses a cached PhysicsRayQueryParameters3D with no exclusions (used for laser line-of-sight checks).
     */
    private PhysicsRayQueryParameters3D PreparePlainRay(Vector3 from, Vector3 to)
    {
        if (_plainRayQuery == null)
        {
            _plainRayQuery = PhysicsRayQueryParameters3D.Create(from, to);
        }
        else
        {
            _plainRayQuery.From = from;
            _plainRayQuery.To = to;
        }
        return _plainRayQuery;
    }

    /*
     * Returns true if the player's crosshair is aimed at the companion dog within 7.5m;
     * uses the cached inspect raycast result in normal gameplay or casts a fresh ray otherwise.
     */
    public bool IsLookingAtCompanionDog()
    {
        if (_player == null) return false;
        if (!IsBuildModeActive && !_isDismantleMode && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            return _isLookingAtCompanionDog;
        }
        Camera3D cam = _player.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 7.5f;
        var query = PreparePlayerRay(origin, end);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit[ColliderKey].AsGodotObject() is Node n && n.HasMeta(CompanionDogMeta);
    }

    /*
     * Runs a forward look raycast while in normal gameplay (not building/dismantling)
     * to identify whatever world object is under the crosshair (dog, berry bush, or structure)
     * so InteractionHud can show the right contextual [F] prompt.
     */
    private void UpdateInspectRaycast()
    {
        Camera3D cam = _player!.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 12.0f;
        var query = PreparePlayerRay(origin, end);

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _hoveredStructureId = -1;
        _isLookingAtCompanionDog = false;
        _hoveredBushId = -1;
        if (hit.Count > 0 && hit[ColliderKey].AsGodotObject() is Node colNode)
        {
            if (colNode.HasMeta(CompanionDogMeta))
            {
                Vector3 hitPos = hit[PositionKey].AsVector3();
                _isLookingAtCompanionDog = origin.DistanceSquaredTo(hitPos) <= 7.5f * 7.5f;
            }
            if (colNode.HasMeta(BushIdMeta))
            {
                Vector3 hitPos = hit[PositionKey].AsVector3();
                if (origin.DistanceSquaredTo(hitPos) <= 6.0f * 6.0f)
                {
                    _hoveredBushId = colNode.GetMeta(BushIdMeta).AsInt32();
                }
            }
            if (colNode.HasMeta(StructureIdMeta))
            {
                int sid = colNode.GetMeta(StructureIdMeta).AsInt32();
                if (_placed.ContainsKey(sid)) _hoveredStructureId = sid;
            }
        }
    }

}
