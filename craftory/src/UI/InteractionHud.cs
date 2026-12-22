using System.Text;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class InteractionHud : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? BuildControllerPath { get; set; }

    private PlayerController? _player;
    private BuildController? _buildController;
    private ColorRect _crosshair = null!;
    private ColorRect _damageFlash = null!;
    private ColorRect _oceanFogOverlay = null!;
    private Label _oceanWarningLabel = null!;
    private Label _toastLabel = null!;
    private AnalogBarGauge _healthGauge = null!;
    private AnalogBarGauge _staminaGauge = null!;
    private CutCornerPanel _hazardPlate = null!;
    private TextureRect _hazardIcon = null!;
    private AnalogBarGauge _hazardGauge = null!;
    private Label _hazardPctLabel = null!;

    private CenterContainer _bottomStripHost = null!;
    private CutCornerPanel _instrumentPlate = null!;
    private HBoxContainer _instrumentRow = null!;
    private AnalogBarGauge _dismantleGauge = null!;

    private HBoxContainer _pipeReadoutRow = null!;
    private TextureRect _pipeFluidIcon = null!;
    private ColorRect _pipeFluidSwatch = null!;
    private Label _pipeFluidLabel = null!;
    private Label _pipeFlowLabel = null!;
    private Label _pipeLiftLabel = null!;
    private AnalogBarGauge _pipeFillGauge = null!;
    private Label _pipeFillPctLabel = null!;

    private HBoxContainer _genericPromptRow = null!;
    private string _lastPromptSignature = "";

    private readonly PanelContainer[] _hotbarSlots = new PanelContainer[6];
    private readonly ToolIconView[] _hotbarIcons = new ToolIconView[6];
    private StyleBoxFlat _slotNormalStyle = null!;
    private StyleBoxFlat _slotActiveStyle = null!;
    private float _toastTimer;
    private float _damageFlashTimer;

    public override void _Ready()
    {
        Layer = 5;
        BuildUi();

        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
            if (_player != null)
            {
                _player.DepositMined += OnDepositMined;
                _player.EquipmentChanged += OnEquipmentChanged;
                _player.PlayerDamaged += OnPlayerDamaged;
                _player.AttackDodged += OnAttackDodged;
                _player.PlayerRespawned += () => ShowToast("RESPAWNED AT SPAWN BASIN");
                RefreshHotbar();
            }
        }

        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
        {
            _buildController = GetNodeOrNull<BuildController>(BuildControllerPath);
            if (_buildController != null)
            {
                _buildController.StructureChanged += t => ShowToast($"SELECTED: {PlacedStructure.GetDisplayName(t).ToUpperInvariant()}");
                _buildController.BuildModeChanged += m => ShowToast($"MODE: {PlacedStructure.GetModeName(m).ToUpperInvariant()}");
                _buildController.ActionToast += ShowToast;
            }
        }
    }

    public override void _Process(double delta)
    {
        _crosshair.Visible = Input.MouseMode == Input.MouseModeEnum.Captured;

        if (_player != null)
        {
            _healthGauge.SetValue(_player.MaxHealth > 0.0f ? _player.Health / _player.MaxHealth : 0.0f, IndustrialTheme.SignalWarn);
            _staminaGauge.SetValue(_player.MaxStamina > 0.0f ? _player.Stamina / _player.MaxStamina : 0.0f, IndustrialTheme.Brass);

            float fog = _player.OceanFogIntensity;
            _oceanFogOverlay.Visible = fog > 0.01f;
            _oceanFogOverlay.Color = new Color(0.36f, 0.43f, 0.42f, fog * 0.78f);
            _oceanWarningLabel.Visible = fog > 0.35f;

            UpdateBiomeHazardHud();
        }

        if (_damageFlashTimer > 0.0f)
        {
            _damageFlashTimer -= (float)delta;
            _damageFlash.Visible = _damageFlashTimer > 0.0f;
            float a = Mathf.Clamp(_damageFlashTimer / 0.35f, 0.0f, 1.0f) * 0.38f;
            _damageFlash.Color = new Color(0.72f, 0.16f, 0.14f, a);
        }

        UpdateBottomInstrumentStrip();

        if (_toastTimer > 0.0f)
        {
            _toastTimer -= (float)delta;
            _toastLabel.Visible = _toastTimer > 0.0f;
            float alpha = Mathf.Clamp(_toastTimer / 0.5f, 0.0f, 1.0f);
            _toastLabel.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void UpdateBottomInstrumentStrip()
    {
        if (!_crosshair.Visible)
        {
            _bottomStripHost.Visible = false;
            _dismantleGauge.Visible = false;
            return;
        }

        if (_buildController != null && _buildController.IsDismantleMode)
        {
            string filterText = _buildController.DismantleFilter.HasValue
                ? PlacedStructure.GetDisplayName(_buildController.DismantleFilter.Value).ToUpperInvariant()
                : "ALL";
            string disKey = KeybindConfig.GetKeyName(GameAction.DismantleMode);
            string filterKey = KeybindConfig.GetKeyName(GameAction.DismantleFilter);
            int count = _buildController.DismantleTargetCount;

            ShowGenericPrompt(
                $"DIS_{filterText}_{count}",
                "DISMANTLE", IndustrialTheme.SignalWarn,
                $"FILTER: {filterText} ({count})",
                ("LMB", "HOLD REMOVE"), ("CTRL", "MULTI"), (filterKey, "FILTER"), (disKey, "EXIT"));

            float prog = _buildController.DismantleProgress;
            _dismantleGauge.Visible = prog > 0.001f;
            _dismantleGauge.SetValue(prog, IndustrialTheme.SignalWarn);
            return;
        }

        _dismantleGauge.Visible = false;

        if (_player != null && _player.HoveredBeltLeverId > 0)
        {
            ShowGenericPrompt("LEVER", "BELT LEVER", IndustrialTheme.SignalSolid, "", ("LMB", "REVERSE LINE"));
            return;
        }

        if (_buildController != null && !_buildController.IsBuildModeActive && _buildController.IsLookingAtCompanionDog())
        {
            FactoryVisualManager? fv = GetNodeOrNull<FactoryVisualManager>("../FactoryVisualManager");
            if (fv?.Dog != null)
            {
                string hint = fv.Dog.GetInteractHint();
                ShowGenericPrompt($"DOG_{hint}", fv.Dog.PetName, IndustrialTheme.Brass, hint, ("F", "INTERACT"));
                return;
            }
        }

        if (_buildController != null && !_buildController.IsBuildModeActive && _buildController.GetHoveredSplinePipe() is SplinePipe pipe)
        {
            ShowPipeInstrument(pipe);
            return;
        }

        if (_buildController != null && !_buildController.IsBuildModeActive && _buildController.GetHoveredSplineBelt() is SplineBelt belt)
        {
            int cnt = belt.Items.Count;
            ShowGenericPrompt($"BELT_{belt.StructureId}_{cnt}", "BELT", IndustrialTheme.SignalSolid,
                $"SPLINE CONVEYOR · {cnt} ITEM{(cnt == 1 ? "" : "S")}", ("F", "CLEAR BELT"));
            return;
        }

        if (_buildController != null && !_buildController.IsBuildModeActive && _buildController.GetHoveredMachine() is FactoryMachine m)
        {
            bool unpowered = m.PowerDrawMw > 0.0f && !m.IsPowered;
            string tag = unpowered ? "UNPOWERED" : m.State.ToString().ToUpperInvariant();
            Color tagCol = unpowered ? IndustrialTheme.SignalWarn
                : m.State == MachineState.Working ? IndustrialTheme.SignalOk
                : m.State == MachineState.Blocked ? IndustrialTheme.SignalSolid
                : m.State == MachineState.Starved ? IndustrialTheme.SignalWarn
                : IndustrialTheme.MutedText;

            string title = MachineInspectorMenu.FormatMachineTitle(m.Kind);
            string stat = m.OutputCount > 0 ? $"OUT {m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem).ToUpperInvariant()}" : m.StatusNote.ToUpperInvariant();
            ShowGenericPrompt($"M_{m.StructureId}_{tag}_{stat}", tag, tagCol, $"{title} · {stat}", ("F", "INSPECT"));
            return;
        }

        if (_buildController != null && _buildController.IsBuildModeActive)
        {
            string piece = PlacedStructure.GetDisplayName(_buildController.SelectedType).ToUpperInvariant();
            string mode = (_buildController.SelectedType == StructureType.Stairs && _buildController.CurrentBuildMode == BuildMode.Horizontal)
                ? "DIAGONAL"
                : PlacedStructure.GetModeName(_buildController.CurrentBuildMode).ToUpperInvariant();
            string wheelKey = KeybindConfig.GetKeyName(GameAction.BuildWheel);
            string modeKey = KeybindConfig.GetKeyName(GameAction.BuildMode);
            string disKey = KeybindConfig.GetKeyName(GameAction.DismantleMode);
            string buildKey = KeybindConfig.GetKeyName(GameAction.ToggleBuild);

            if (_buildController.IsAnchoring)
            {
                ShowGenericPrompt($"BA_{piece}_{mode}", "BUILD", IndustrialTheme.Brass, $"{piece} [{mode}]",
                    ("LMB", "FINISH"), ("RMB", "CANCEL"), (wheelKey, "WHEEL"));
            }
            else
            {
                string costStr = _buildController.GetSelectedCostPreview(out bool canAfford);
                string extra = !string.IsNullOrEmpty(_buildController.PylonLinkStatus)
                    ? $" · {_buildController.PylonLinkStatus}"
                    : "";
                if (!string.IsNullOrEmpty(costStr)) extra += $" · {costStr}";
                bool warn = _buildController.PylonOutOfRange || !canAfford;
                Color badgeCol = warn ? IndustrialTheme.SignalWarn : IndustrialTheme.Brass;
                string badgeTxt = !canAfford ? "NO MATS" : (_buildController.PylonOutOfRange ? "NO LINK" : "BUILD");
                ShowGenericPrompt($"B_{piece}_{mode}_{extra}_{canAfford}", badgeTxt, badgeCol, $"{piece} [{mode}]{extra}",
                    ("LMB", "PLACE"), ("SCROLL", "ROT"), ("MMB", "COPY"), (wheelKey, "WHEEL"), (modeKey, "MODE"), (disKey, "DEL"), (buildKey, "EXIT"));
            }
            return;
        }

        if (_player?.HoveredDeposit != null)
        {
            MineralDeposit d = _player.HoveredDeposit;
            string name = MineralDeposit.GetDisplayName(d.Ore).ToUpperInvariant();
            string buildKey = KeybindConfig.GetKeyName(GameAction.ToggleBuild);
            ShowGenericPrompt($"DEP_{d.Ore}", "DEPOSIT", IndustrialTheme.SignalOk, name, ("LMB", "MINE"), (buildKey, "BUILD"));
            return;
        }

        _bottomStripHost.Visible = false;
    }

    private void ShowPipeInstrument(SplinePipe pipe)
    {
        _bottomStripHost.Visible = true;
        _pipeReadoutRow.Visible = true;
        _genericPromptRow.Visible = false;

        var (r, g, b) = pipe.Fluid == ItemId.None ? (0.48f, 0.54f, 0.55f) : ItemCatalog.GetColorRgb(pipe.Fluid);
        Color fluidCol = new(r, g, b);

        _pipeFluidSwatch.Color = fluidCol;
        _pipeFluidIcon.Texture = IndustrialTheme.GetSvgIcon("pipe_fluid", fluidCol);
        _pipeFluidLabel.Text = pipe.Fluid == ItemId.None ? "EMPTY" : ItemCatalog.GetDisplayName(pipe.Fluid).ToUpperInvariant();
        _pipeFlowLabel.Text = $"{pipe.FlowRatePerMin,3:F0} m³/m";
        _pipeLiftLabel.Text = $"{pipe.HeadLiftMeters,4:F1}m";
        _pipeFillGauge.SetValue(pipe.FillRatio, pipe.Fluid == ItemId.None ? IndustrialTheme.MutedText : fluidCol);
        _pipeFillPctLabel.Text = $"{Mathf.RoundToInt(pipe.FillRatio * 100.0f),3}%";
    }

    private void ShowGenericPrompt(string sig, string badge, Color badgeCol, string info, params (string key, string action)[] keys)
    {
        _bottomStripHost.Visible = true;
        _pipeReadoutRow.Visible = false;
        _genericPromptRow.Visible = true;

        if (_lastPromptSignature == sig) return;
        _lastPromptSignature = sig;

        foreach (Node child in _genericPromptRow.GetChildren()) child.QueueFree();

        var tagPlate = new CutCornerPanel
        {
            Chamfer = 4.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = badgeCol,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 8,
            PaddingV = 2,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Label tagLbl = IndustrialTheme.CreateHeaderLabel(badge, 12, badgeCol);
        tagLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
        tagPlate.AddContent(tagLbl);
        _genericPromptRow.AddChild(tagPlate);

        if (!string.IsNullOrEmpty(info))
        {
            Label infoLbl = IndustrialTheme.CreateMonoLabel(info, 12, IndustrialTheme.SteelText);
            infoLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            _genericPromptRow.AddChild(infoLbl);
        }

        for (int i = 0; i < keys.Length; i++)
        {
            _genericPromptRow.AddChild(IndustrialTheme.CreateKeycap(keys[i].key, keys[i].action));
        }
    }

    private void OnDepositMined(OreType ore, int gained, int total)
    {
        ShowToast($"+{gained} {MineralDeposit.GetDisplayName(ore).ToUpperInvariant()}  (TOTAL: {total})");
    }

    private void OnEquipmentChanged(int slot, ToolType tool)
    {
        RefreshHotbar();
        string name = ToolInfo.GetDisplayName(tool);
        ShowToast(string.IsNullOrEmpty(name) ? "HANDS: EMPTY" : $"EQUIPPED: {name.ToUpperInvariant()}");
    }

    private void OnPlayerDamaged(float amount)
    {
        _damageFlashTimer = 0.35f;
        _damageFlash.Visible = true;
        ShowToast($"-{amount:F0} HP");
    }

    private void OnAttackDodged()
    {
        ShowToast("EVADED (I-FRAMES)");
    }

    public void ShowToast(string text)
    {
        _toastLabel.Text = text;
        _toastLabel.Visible = true;
        _toastLabel.Modulate = Colors.White;
        _toastTimer = 2.0f;
    }

    private void RefreshHotbar()
    {
        if (_player == null) return;

        for (int i = 0; i < _hotbarSlots.Length; i++)
        {
            bool active = i == _player.SelectedSlot;
            _hotbarSlots[i].AddThemeStyleboxOverride("panel", active ? _slotActiveStyle : _slotNormalStyle);

            ToolType tool = i < _player.Hotbar.Count ? _player.Hotbar[i] : ToolType.None;
            _hotbarIcons[i].Tool = tool;
        }
    }

    private void BuildUi()
    {
        var root = new Control { Name = "HudRoot" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(root);

        _oceanFogOverlay = new ColorRect
        {
            Name = "OceanFogOverlay",
            Color = new Color(0.36f, 0.43f, 0.42f, 0.0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _oceanFogOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_oceanFogOverlay);

        _oceanWarningLabel = IndustrialTheme.CreateHeaderLabel("DEEP WATER FOG — RETURN TO LAND", 16, IndustrialTheme.SignalWarn);
        _oceanWarningLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _oceanWarningLabel.Visible = false;
        _oceanWarningLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _oceanWarningLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _oceanWarningLabel.OffsetLeft = -220;
        _oceanWarningLabel.OffsetRight = 220;
        _oceanWarningLabel.OffsetTop = 104;
        _oceanWarningLabel.OffsetBottom = 132;
        root.AddChild(_oceanWarningLabel);

        _damageFlash = new ColorRect
        {
            Name = "DamageFlash",
            Color = new Color(0.72f, 0.16f, 0.14f, 0.0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _damageFlash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_damageFlash);

        _crosshair = new ColorRect
        {
            Name = "Crosshair",
            Color = IndustrialTheme.SteelText,
            CustomMinimumSize = new Vector2(4, 4),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _crosshair.SetAnchorsPreset(Control.LayoutPreset.Center);
        _crosshair.OffsetLeft = -2;
        _crosshair.OffsetTop = -2;
        _crosshair.OffsetRight = 2;
        _crosshair.OffsetBottom = 2;
        root.AddChild(_crosshair);

        BuildVitalsBars(root);
        BuildHotbar(root);
        BuildBottomInstrumentStrip(root);

        _dismantleGauge = new AnalogBarGauge
        {
            Visible = false,
            Segments = 12,
            CustomMinimumSize = new Vector2(260, 14)
        };
        _dismantleGauge.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _dismantleGauge.OffsetLeft = -130;
        _dismantleGauge.OffsetRight = 130;
        _dismantleGauge.OffsetTop = -146;
        _dismantleGauge.OffsetBottom = -132;
        root.AddChild(_dismantleGauge);

        _toastLabel = IndustrialTheme.CreateMonoLabel("", 13, IndustrialTheme.Brass);
        _toastLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _toastLabel.Visible = false;
        _toastLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _toastLabel.AnchorLeft = 0.05f;
        _toastLabel.AnchorRight = 0.95f;
        _toastLabel.AnchorTop = 1.0f;
        _toastLabel.AnchorBottom = 1.0f;
        _toastLabel.OffsetTop = -176;
        _toastLabel.OffsetBottom = -150;
        root.AddChild(_toastLabel);
    }

    private void BuildBottomInstrumentStrip(Control root)
    {
        _bottomStripHost = new CenterContainer
        {
            Name = "BottomInstrumentHost",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _bottomStripHost.AnchorLeft = 0.02f;
        _bottomStripHost.AnchorRight = 0.98f;
        _bottomStripHost.AnchorTop = 1.0f;
        _bottomStripHost.AnchorBottom = 1.0f;
        _bottomStripHost.OffsetTop = -128;
        _bottomStripHost.OffsetBottom = -82;
        root.AddChild(_bottomStripHost);

        _instrumentPlate = new CutCornerPanel
        {
            Chamfer = 9.0f,
            FillColor = new Color(IndustrialTheme.GunmetalBase, 0.94f),
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            PaddingH = 16,
            PaddingV = 7,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _bottomStripHost.AddChild(_instrumentPlate);

        _instrumentRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _instrumentPlate.AddContent(_instrumentRow);

        _pipeReadoutRow = new HBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _pipeReadoutRow.AddThemeConstantOverride("separation", 14);
        _instrumentRow.AddChild(_pipeReadoutRow);

        var fluidChip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        fluidChip.AddThemeConstantOverride("separation", 6);
        _pipeFluidIcon = new TextureRect
        {
            Texture = IndustrialTheme.GetSvgIcon("pipe_fluid", IndustrialTheme.SignalFluid),
            CustomMinimumSize = new Vector2(20, 20),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _pipeFluidSwatch = new ColorRect { CustomMinimumSize = new Vector2(8, 16), Color = IndustrialTheme.SignalFluid, MouseFilter = Control.MouseFilterEnum.Ignore };
        _pipeFluidLabel = IndustrialTheme.CreateHeaderLabel("EMPTY", 13, IndustrialTheme.SteelText);
        fluidChip.AddChild(_pipeFluidIcon);
        fluidChip.AddChild(_pipeFluidSwatch);
        fluidChip.AddChild(_pipeFluidLabel);
        _pipeReadoutRow.AddChild(fluidChip);

        var flowChip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        flowChip.AddThemeConstantOverride("separation", 5);
        flowChip.AddChild(new TextureRect
        {
            Texture = IndustrialTheme.GetSvgIcon("flow_arrow", IndustrialTheme.SignalFluid),
            CustomMinimumSize = new Vector2(20, 20),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _pipeFlowLabel = IndustrialTheme.CreateMonoLabel("  0 m³/m", 13, IndustrialTheme.SteelText);
        flowChip.AddChild(_pipeFlowLabel);
        _pipeReadoutRow.AddChild(flowChip);

        var liftChip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        liftChip.AddThemeConstantOverride("separation", 5);
        liftChip.AddChild(new TextureRect
        {
            Texture = IndustrialTheme.GetSvgIcon("head_lift", IndustrialTheme.SignalFluid),
            CustomMinimumSize = new Vector2(20, 20),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _pipeLiftLabel = IndustrialTheme.CreateMonoLabel(" 0.0m", 13, IndustrialTheme.SteelText);
        liftChip.AddChild(_pipeLiftLabel);
        _pipeReadoutRow.AddChild(liftChip);

        var fillChip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        fillChip.AddThemeConstantOverride("separation", 6);
        fillChip.AddChild(new TextureRect
        {
            Texture = IndustrialTheme.GetSvgIcon("tank_gauge", IndustrialTheme.SignalFluid),
            CustomMinimumSize = new Vector2(20, 20),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _pipeFillGauge = new AnalogBarGauge { CustomMinimumSize = new Vector2(78, 14), Segments = 8 };
        _pipeFillPctLabel = IndustrialTheme.CreateMonoLabel("  0%", 13, IndustrialTheme.Brass);
        fillChip.AddChild(_pipeFillGauge);
        fillChip.AddChild(_pipeFillPctLabel);
        _pipeReadoutRow.AddChild(fillChip);

        _pipeReadoutRow.AddChild(IndustrialTheme.CreateKeycap("F", "FLUSH"));

        _genericPromptRow = new HBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _genericPromptRow.AddThemeConstantOverride("separation", 12);
        _instrumentRow.AddChild(_genericPromptRow);
    }

    private void BuildVitalsBars(Control root)
    {
        var plate = new CutCornerPanel
        {
            Name = "VitalsPlate",
            Chamfer = 7.0f,
            FillColor = new Color(IndustrialTheme.GunmetalBase, 0.92f),
            BorderColor = IndustrialTheme.AgedBrass,
            ShowRivets = true,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 6,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        plate.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        plate.OffsetLeft = -138;
        plate.OffsetRight = 138;
        plate.OffsetTop = 10;
        plate.OffsetBottom = 52;
        root.AddChild(plate);

        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        plate.AddContent(box);

        var hpRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hpRow.AddThemeConstantOverride("separation", 6);
        Label hpLbl = IndustrialTheme.CreateMonoLabel("HP", 11, IndustrialTheme.SignalWarn);
        hpLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
        _healthGauge = new AnalogBarGauge
        {
            Value01 = 1.0f,
            FillColor = IndustrialTheme.SignalWarn,
            Segments = 10,
            CustomMinimumSize = new Vector2(220, 12),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        hpRow.AddChild(hpLbl);
        hpRow.AddChild(_healthGauge);
        box.AddChild(hpRow);

        var stRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stRow.AddThemeConstantOverride("separation", 6);
        Label stLbl = IndustrialTheme.CreateMonoLabel("ST", 11, IndustrialTheme.Brass);
        stLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
        _staminaGauge = new AnalogBarGauge
        {
            Value01 = 1.0f,
            FillColor = IndustrialTheme.Brass,
            Segments = 10,
            CustomMinimumSize = new Vector2(220, 9),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        stRow.AddChild(stLbl);
        stRow.AddChild(_staminaGauge);
        box.AddChild(stRow);

        _hazardPlate = new CutCornerPanel
        {
            Name = "BiomeHazardPlate",
            Chamfer = 6.0f,
            FillColor = new Color(IndustrialTheme.GunmetalBase, 0.92f),
            BorderColor = IndustrialTheme.SignalWarn,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 8,
            PaddingV = 5,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hazardPlate.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _hazardPlate.OffsetLeft = 152;
        _hazardPlate.OffsetRight = 320;
        _hazardPlate.OffsetTop = 10;
        _hazardPlate.OffsetBottom = 56;
        root.AddChild(_hazardPlate);

        var hzRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hzRow.AddThemeConstantOverride("separation", 6);
        _hazardPlate.AddContent(hzRow);

        _hazardIcon = new TextureRect
        {
            CustomMinimumSize = new Vector2(20, 20),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hzRow.AddChild(_hazardIcon);

        _hazardGauge = new AnalogBarGauge
        {
            Value01 = 0.0f,
            FillColor = IndustrialTheme.SignalWarn,
            Segments = 6,
            CustomMinimumSize = new Vector2(86, 12),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        hzRow.AddChild(_hazardGauge);

        _hazardPctLabel = IndustrialTheme.CreateMonoLabel("0%", 11, IndustrialTheme.SteelText);
        _hazardPctLabel.CustomMinimumSize = new Vector2(32, 0);
        _hazardPctLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _hazardPctLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        hzRow.AddChild(_hazardPctLabel);
    }

    private void UpdateBiomeHazardHud()
    {
        if (_player == null) return;

        float exp = _player.BiomeHazardExposure;
        TerrainBiome b = _player.ActiveBiomeHazard;
        bool show = exp > 0.01f && b != TerrainBiome.Plains;
        _hazardPlate.Visible = show;
        if (!show) return;

        (string iconId, Color col) = b switch
        {
            TerrainBiome.Volcanic => ("hazard_heat", IndustrialTheme.SignalWarn),
            TerrainBiome.Mountains => ("hazard_cold", IndustrialTheme.SignalFluid),
            TerrainBiome.SaltFlats => ("hazard_glare", IndustrialTheme.Brass),
            _ => ("hazard_heat", IndustrialTheme.SignalWarn)
        };

        _hazardPlate.BorderColor = exp >= 0.85f ? IndustrialTheme.SignalWarn : col;
        _hazardIcon.Texture = IndustrialTheme.GetSvgIcon(iconId, col);
        _hazardGauge.SetValue(exp, exp >= 0.85f ? IndustrialTheme.SignalWarn : col);
        _hazardPctLabel.Text = $"{Mathf.RoundToInt(exp * 100.0f)}%";
    }

    private void BuildHotbar(Control root)
    {
        _slotNormalStyle = IndustrialTheme.CreateButtonStyle(IndustrialTheme.RecessedWell, IndustrialTheme.AgedBrass, 1);
        _slotActiveStyle = IndustrialTheme.CreateButtonStyle(IndustrialTheme.GunmetalRaised, IndustrialTheme.Brass, 2);

        var plate = new CutCornerPanel
        {
            Name = "HotbarPlate",
            Chamfer = 8.0f,
            FillColor = new Color(IndustrialTheme.GunmetalBase, 0.92f),
            BorderColor = IndustrialTheme.AgedBrass,
            ShowRivets = true,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 6,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        plate.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        plate.OffsetLeft = -194;
        plate.OffsetRight = 194;
        plate.OffsetTop = -74;
        plate.OffsetBottom = -12;
        root.AddChild(plate);

        var bar = new HBoxContainer
        {
            Name = "Hotbar",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        bar.AddThemeConstantOverride("separation", 6);
        plate.AddContent(bar);

        for (int i = 0; i < _hotbarSlots.Length; i++)
        {
            var slot = new PanelContainer
            {
                CustomMinimumSize = new Vector2(54, 48),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            slot.AddThemeStyleboxOverride("panel", _slotNormalStyle);

            var icon = new ToolIconView
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            slot.AddChild(icon);

            bar.AddChild(slot);
            _hotbarSlots[i] = slot;
            _hotbarIcons[i] = icon;
        }
    }
}
