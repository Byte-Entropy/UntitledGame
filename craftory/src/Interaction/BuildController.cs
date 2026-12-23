using System;
using System.Collections.Generic;
using Craftory.Audio;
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
    [Export] public float BuildReach { get; set; } = 28.0f;

    private const float DismantleDuration = 2.0f;
    private const float PortSnapRadius = 2.6f;
    private const float PoleHeightOffset = 1.44f;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private FactoryVisualManager? _factoryVisuals;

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

    private void RefundBuildCost(StructureType type)
    {
        if (IsSandboxMode || _player == null) return;
        RecipeIngredient[] cost = BuildCostCatalog.GetCost(type);
        for (int i = 0; i < cost.Length; i++)
        {
            _player.AddItem(cost[i].Item, cost[i].Count);
        }
    }

    private struct PlacementCandidate
    {
        public Vector3 WorldPos;
        public int GridX;
        public int GridZ;
        public float BaseY;
        public int YawSteps;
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

    public static bool IsModeSupported(StructureType type, BuildMode mode)
    {
        if (PlacedStructure.IsSplineType(type)) return mode == BuildMode.AutoConnect;
        if (PlacedStructure.IsMachine(type) || PlacedStructure.IsRoutingBlock(type)) return mode == BuildMode.Single;
        if (mode == BuildMode.AutoConnect) return false;
        if (mode == BuildMode.Grid && (type == StructureType.Stairs || type == StructureType.Wall)) return false;
        if (mode == BuildMode.Vertical && type != StructureType.Wall && type != StructureType.Floor) return false;
        return true;
    }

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
        _splineStartActive = false;
        _splineStartPortId = -1;
        _autoStartPoleId = -1;
        _previewSpline = null;
        _splineGhost.Visible = false;
    }

    public void ClearAllPlaced()
    {
        CancelAnchor();
        ExitDismantleMode();
        foreach (var entry in _placed.Values)
        {
            if (IsInstanceValid(entry.node)) entry.node.QueueFree();
        }
        _placed.Clear();
        _nextId = 1;
        _simRunner?.World.ClearAllFactoryState();
    }

    public void ExportToSave(CraftorySaveData save)
    {
        save.Structures.Clear();
        save.Splines.Clear();
        save.Machines.Clear();

        foreach (var kvp in _placed)
        {
            PlacedStructure ps = kvp.Value.data;
            Node3D node = kvp.Value.node;
            if (!IsInstanceValid(node)) continue;

            if (PlacedStructure.IsSplineType(ps.Type))
            {
                CubicHermiteSpline? sp = null;
                ItemId pFluid = ItemId.None;
                float pFill = 0.0f;

                if (ps.Type == StructureType.Belt && _simRunner != null && _simRunner.World.SplineBelts.TryGetValue(ps.Id, out SplineBelt? b))
                {
                    sp = b.Spline;
                }
                else if (ps.Type == StructureType.FluidPipe && _simRunner != null && _simRunner.World.SplinePipes.TryGetValue(ps.Id, out SplinePipe? p))
                {
                    sp = p.Spline;
                    pFluid = p.Fluid;
                    pFill = p.FillRatio;
                }

                if (sp != null)
                {
                    save.Splines.Add(new SavedSpline
                    {
                        Id = ps.Id,
                        Type = ps.Type.ToString(),
                        P0x = sp.P0x, P0y = sp.P0y, P0z = sp.P0z,
                        P1x = sp.P1x, P1y = sp.P1y, P1z = sp.P1z,
                        T0x = sp.T0x, T0y = sp.T0y, T0z = sp.T0z,
                        T1x = sp.T1x, T1y = sp.T1y, T1z = sp.T1z,
                        PipeFluid = pFluid.ToString(),
                        PipeFill = pFill
                    });
                }
                continue;
            }

            save.Structures.Add(new SavedStructure
            {
                Id = ps.Id,
                Type = ps.Type.ToString(),
                X = node.GlobalPosition.X,
                Y = node.GlobalPosition.Y,
                Z = node.GlobalPosition.Z,
                GridX = ps.GridX,
                GridZ = ps.GridZ,
                YawSteps = ps.YawSteps,
                ExactYaw = node.Rotation.Y
            });
        }

        if (_simRunner != null)
        {
            foreach (FactoryMachine m in _simRunner.World.Machines.Values)
            {
                var sm = new SavedMachine
                {
                    StructureId = m.StructureId,
                    SelectedRecipeId = m.SelectedRecipeId,
                    FuelCount = m.FuelCount,
                    SlagCount = m.SlagCount,
                    OutputItem = m.OutputItem.ToString(),
                    OutputCount = m.OutputCount,
                    FluidInputItem = m.FluidInputItem.ToString(),
                    FluidInputLevel = m.FluidInputLevel,
                    StoredFluid = m.StoredFluid.ToString(),
                    FluidStorageLevel = m.FluidStorageLevel,
                    BoilerPressure = m.BoilerPressure,
                    ClockScale = m.ClockScale
                };
                foreach (var buf in m.InputBuffers)
                {
                    if (buf.Value > 0) sm.InputBuffers[buf.Key.ToString()] = buf.Value;
                }
                save.Machines.Add(sm);
            }
        }
    }

    public void ImportFromSave(CraftorySaveData save)
    {
        ClearAllPlaced();

        var oldToNewId = new Dictionary<int, int>();

        for (int i = 0; i < save.Structures.Count; i++)
        {
            SavedStructure ss = save.Structures[i];
            if (!Enum.TryParse(ss.Type, out StructureType stType)) continue;
            var cand = new PlacementCandidate
            {
                WorldPos = new Vector3(ss.X, ss.Y, ss.Z),
                GridX = ss.GridX,
                GridZ = ss.GridZ,
                BaseY = ss.Y,
                YawSteps = ss.YawSteps,
                Valid = true
            };

            StructureType prev = _selectedType;
            _selectedType = stType;
            int assignedId = _nextId;
            SpawnStructure(cand);
            _selectedType = prev;

            if (_placed.TryGetValue(assignedId, out var entry))
            {
                entry.node.Rotation = new Vector3(0.0f, ss.ExactYaw, 0.0f);
                oldToNewId[ss.Id] = assignedId;
            }
        }

        for (int i = 0; i < save.Splines.Count; i++)
        {
            SavedSpline sp = save.Splines[i];
            if (!Enum.TryParse(sp.Type, out StructureType stType)) continue;
            var curve = new CubicHermiteSpline(
                sp.P0x, sp.P0y, sp.P0z,
                sp.T0x, sp.T0y, sp.T0z,
                sp.P1x, sp.P1y, sp.P1z,
                sp.T1x, sp.T1y, sp.T1z);

            bool isBelt = stType == StructureType.Belt;
            int p0 = FindClosestPortId(new Vector3(sp.P0x, sp.P0y, sp.P0z), isBelt);
            int p1 = FindClosestPortId(new Vector3(sp.P1x, sp.P1y, sp.P1z), isBelt);
            int assignedId = _nextId;
            SpawnSplineStructure(stType, curve, p0, p1);

            if (!isBelt && _simRunner != null && _simRunner.World.SplinePipes.TryGetValue(assignedId, out SplinePipe? pipe))
            {
                if (Enum.TryParse(sp.PipeFluid, out ItemId fid)) pipe.Fluid = fid;
                pipe.FillRatio = sp.PipeFill;
            }
        }

        if (_simRunner != null)
        {
            for (int i = 0; i < save.Machines.Count; i++)
            {
                SavedMachine sm = save.Machines[i];
                if (!oldToNewId.TryGetValue(sm.StructureId, out int newId)) continue;
                if (!_simRunner.World.Machines.TryGetValue(newId, out FactoryMachine? m)) continue;

                var inBufs = new Dictionary<ItemId, int>();
                foreach (var kvp in sm.InputBuffers)
                {
                    if (Enum.TryParse(kvp.Key, out ItemId id)) inBufs[id] = kvp.Value;
                }

                Enum.TryParse(sm.OutputItem, out ItemId outItem);
                Enum.TryParse(sm.FluidInputItem, out ItemId fluidIn);
                Enum.TryParse(sm.StoredFluid, out ItemId storedFluid);

                m.RestoreState(
                    sm.SelectedRecipeId,
                    inBufs,
                    sm.FuelCount,
                    sm.SlagCount,
                    outItem,
                    sm.OutputCount,
                    fluidIn,
                    sm.FluidInputLevel,
                    storedFluid,
                    sm.FluidStorageLevel,
                    sm.BoilerPressure,
                    sm.ClockScale);
            }
        }
    }

    private int FindClosestPortId(Vector3 pos, bool isBelt)
    {
        if (_simRunner == null) return -1;
        int bestId = -1;
        float bestDistSq = 2.25f * 2.25f;

        foreach (ConnectionPort p in _simRunner.World.Ports.AllPorts.Values)
        {
            bool compat = isBelt
                ? p.Type is PortType.BeltIn or PortType.BeltOut or PortType.Pole
                : p.Type is PortType.PipeIn or PortType.PipeOut or PortType.PipeBi or PortType.Pole;
            if (!compat) continue;

            float dSq = new Vector3(p.X, p.Y, p.Z).DistanceSquaredTo(pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestId = p.PortId;
            }
        }
        return bestId;
    }

    public FactoryMachine? GetHoveredMachine()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.Machines.GetValueOrDefault(_hoveredStructureId);
    }

    public SplinePipe? GetHoveredSplinePipe()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.SplinePipes.GetValueOrDefault(_hoveredStructureId);
    }

    public SplineBelt? GetHoveredSplineBelt()
    {
        if (_hoveredStructureId <= 0 || _simRunner == null) return null;
        return _simRunner.World.SplineBelts.GetValueOrDefault(_hoveredStructureId);
    }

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

    public override void _PhysicsProcess(double delta)
    {
        if (Input.MouseMode != Input.MouseModeEnum.Captured || _player == null || _terrain?.Generator == null)
        {
            HideAllGhosts();
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _guidesRoot.Visible = false;
            _hoveredStructureId = -1;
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

    private void UpdateSplinePreview()
    {
        if (_player == null || _terrain?.Generator == null || _simRunner == null) return;

        bool isBelt = _selectedType == StructureType.Belt;
        Camera3D cam = _player.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 rayDir = -cam.GlobalTransform.Basis.Z;
        Vector3 end = origin + rayDir * BuildReach;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        ConnectionPort? rayPort = FindPortNearLookRay(origin, rayDir, BuildReach, isBelt, _splineStartActive ? _splineStartPortId : -1);

        if (hit.Count == 0 && rayPort == null)
        {
            _splineGhost.Visible = false;
            _portHighlightMesh.Visible = false;
            _previewSplineValid = false;
            return;
        }

        Vector3 hitPos = hit.Count > 0 ? hit["position"].AsVector3() : new Vector3(rayPort!.X, rayPort.Y, rayPort.Z);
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

        if (_factoryVisuals?.Dog != null && IsLookingAtCompanionDog())
        {
            _factoryVisuals.Dog.Interact(_player);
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

    public bool IsLookingAtCompanionDog()
    {
        if (_player == null) return false;
        Camera3D cam = _player.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 7.5f;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit["collider"].AsGodotObject() is Node n && n.HasMeta("companion_dog");
    }

    private void UpdateInspectRaycast()
    {
        Camera3D cam = _player!.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 12.0f;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _hoveredStructureId = -1;
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node colNode && colNode.HasMeta("structure_id"))
        {
            int sid = colNode.GetMeta("structure_id").AsInt32();
            if (_placed.ContainsKey(sid)) _hoveredStructureId = sid;
        }
    }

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
            if (_placed.ContainsKey(sid)) _hoveredStructureId = sid;
        }

        if (Input.IsKeyPressed(Key.Ctrl) && _hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId))
        {
            if (_dismantleSelection.Count < 30) _dismantleSelection.Add(_hoveredStructureId);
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
        int removedCount = 0;

        foreach (int id in targets)
        {
            if (!_placed.TryGetValue(id, out var entry)) continue;
            RefundBuildCost(entry.data.Type);
            UnregisterSimulationEntity(entry.data);
            entry.node.QueueFree();
            _placed.Remove(id);
            removedCount++;
        }

        _dismantleSelection.Clear();
        _highlightedIds.Clear();
        _hoveredStructureId = -1;

        if (removedCount > 0)
        {
            ActionToast?.Invoke($"Dismantled {removedCount} structure{(removedCount == 1 ? "" : "s")}");
        }
    }

    private void UnregisterSimulationEntity(PlacedStructure data)
    {
        if (_simRunner == null) return;

        _simRunner.World.Ports.UnregisterPortsForStructure(data.Id);
        if (data.Type == StructureType.Belt) _simRunner.World.UnregisterSplineBelt(data.Id);
        else if (data.Type == StructureType.FluidPipe)
        {
            _simRunner.World.UnregisterSplinePipe(data.Id);
            _factoryVisuals?.UntrackPipeVisual(data.Id);
        }
        else if (data.Type == StructureType.Splitter || data.Type == StructureType.Merger)
        {
            _simRunner.World.UnregisterRouter(data.Id);
        }
        else if (PlacedStructure.IsMachine(data.Type))
        {
            _simRunner.World.UnregisterMachine(data.Id);
            _factoryVisuals?.UntrackMachineVisual(data.Id);
        }
    }

    private void ApplyDismantleHighlights(HashSet<int> desired)
    {
        foreach (int oldId in _highlightedIds)
        {
            if (!desired.Contains(oldId) && _placed.TryGetValue(oldId, out var oldEntry))
                SetNodeHighlight(oldEntry.node, false);
        }
        foreach (int id in desired)
        {
            if (!_highlightedIds.Contains(id) && _placed.TryGetValue(id, out var entry))
                SetNodeHighlight(entry.node, true);
        }
        _highlightedIds.Clear();
        foreach (int id in desired) _highlightedIds.Add(id);
    }

    private void ClearDismantleHighlights()
    {
        if (_highlightedIds.Count == 0) return;
        foreach (int id in _highlightedIds)
        {
            if (_placed.TryGetValue(id, out var entry)) SetNodeHighlight(entry.node, false);
        }
        _highlightedIds.Clear();
    }

    private void SetNodeHighlight(Node3D structureNode, bool on)
    {
        foreach (Node child in structureNode.GetChildren())
        {
            if (child is MeshInstance3D mesh) mesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
            else if (child is Node3D sub)
            {
                foreach (Node grand in sub.GetChildren())
                {
                    if (grand is MeshInstance3D gMesh) gMesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
                }
            }
        }
    }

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

    private void HideAllGhosts()
    {
        for (int i = 0; i < _ghostPool.Count; i++) _ghostPool[i].Visible = false;
        if (_prefabGhostRoot != null && IsInstanceValid(_prefabGhostRoot)) _prefabGhostRoot.Visible = false;
        _laserPreviewBeam.Visible = false;
        PylonLinkStatus = "";
        PylonOutOfRange = false;
    }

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
            PylonLinkStatus = "FIRST PYLON — PLACE NEAR STEAM TURBINE (35m)";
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
        var query = PhysicsRayQueryParameters3D.Create(from + dir * 1.45f, to - dir * 1.45f);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        bool blocked = false;
        if (hit.Count > 0)
        {
            if (!(hit["collider"].Obj is Node col && col.HasMeta("structure_id") && (int)col.GetMeta("structure_id") == nearest.StructureId))
            {
                blocked = true;
                to = (Vector3)hit["position"];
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
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = _guideLineMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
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

    private static float IntersectVerticalAnchorPlaneY(Vector3 rayOrigin, Vector3 rayDir, Vector3 anchorPos)
    {
        Vector3 toAnchor = anchorPos - rayOrigin;
        float horizDist = new Vector2(toAnchor.X, toAnchor.Z).Length();
        float rayHorizLen = new Vector2(rayDir.X, rayDir.Z).Length();
        if (rayHorizLen < 0.05f) return anchorPos.Y + 6.0f;
        return rayOrigin.Y + rayDir.Y * (horizDist / rayHorizLen);
    }

    private static (int ox, int oz) PickEdgeOffset(Vector3 localPos, Vector3 hitNormal)
    {
        if (Mathf.Abs(hitNormal.X) > 0.6f) return (hitNormal.X > 0 ? 1 : -1, 0);
        if (Mathf.Abs(hitNormal.Z) > 0.6f) return (0, hitNormal.Z > 0 ? 1 : -1);
        return Mathf.Abs(localPos.X) >= Mathf.Abs(localPos.Z)
            ? (localPos.X >= 0.0f ? 1 : -1, 0)
            : (0, localPos.Z >= 0.0f ? 1 : -1);
    }

    private static int PickEdgeYaw(Vector3 localPos)
    {
        if (Mathf.Abs(localPos.Z) >= Mathf.Abs(localPos.X)) return localPos.Z <= 0.0f ? 0 : 2;
        return localPos.X < 0.0f ? 1 : 3;
    }

    private static bool IsInlineAddonMatch(StructureType addon, StructureType target)
    {
        if (target == StructureType.Belt) return addon is StructureType.Splitter or StructureType.Merger;
        if (target == StructureType.FluidPipe) return addon is StructureType.PipeValve or StructureType.PipeJunction;
        return false;
    }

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

    private static (int fx, int fz) YawToGridStep(int yawSteps) => (((yawSteps % 4) + 4) % 4) switch
    {
        0 => (0, -1),
        1 => (-1, 0),
        2 => (0, 1),
        _ => (1, 0)
    };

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

    private static int DirToYawSteps(Vector3 dir)
    {
        if (Mathf.Abs(dir.Z) >= Mathf.Abs(dir.X)) return dir.Z <= 0.0f ? 0 : 2;
        return dir.X < 0.0f ? 1 : 3;
    }
}
