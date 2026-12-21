using Craftory.Interaction;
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
    private ColorRect _oceanFogOverlay = null!;
    private ColorRect _damageFlash = null!;
    private Label _oceanWarningLabel = null!;
    private Label _promptLabel = null!;
    private Label _toastLabel = null!;
    private ProgressBar _healthBar = null!;
    private ProgressBar _staminaBar = null!;
    private ProgressBar _dismantleBar = null!;
    private PanelContainer[] _hotbarSlots = new PanelContainer[6];
    private ToolIconView[] _hotbarIcons = new ToolIconView[6];
    private StyleBoxFlat _slotNormalStyle = null!;
    private StyleBoxFlat _slotActiveStyle = null!;
    private float _toastTimer;
    private float _damageFlashTimer;

    public override void _Ready()
    {
        Layer = 4;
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
                RefreshHotbar();
            }
        }

        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
        {
            _buildController = GetNodeOrNull<BuildController>(BuildControllerPath);
            if (_buildController != null)
            {
                _buildController.StructureChanged += t => ShowToast($"Selected: {PlacedStructure.GetDisplayName(t)}");
                _buildController.BuildModeChanged += m => ShowToast($"Build Mode: {PlacedStructure.GetModeName(m)}");
                _buildController.ActionToast += ShowToast;
            }
        }
    }

    public override void _Process(double delta)
    {
        _crosshair.Visible = Input.MouseMode == Input.MouseModeEnum.Captured;

        if (_player != null)
        {
            _healthBar.MaxValue = _player.MaxHealth;
            _healthBar.Value = _player.Health;
            _staminaBar.MaxValue = _player.MaxStamina;
            _staminaBar.Value = _player.Stamina;

            float fog = _player.OceanFogIntensity;
            _oceanFogOverlay.Visible = fog > 0.01f;
            _oceanFogOverlay.Color = new Color(0.36f, 0.43f, 0.42f, fog * 0.78f);
            _oceanWarningLabel.Visible = fog > 0.35f;
        }

        if (_damageFlashTimer > 0.0f)
        {
            _damageFlashTimer -= (float)delta;
            _damageFlash.Visible = _damageFlashTimer > 0.0f;
            float a = Mathf.Clamp(_damageFlashTimer / 0.35f, 0.0f, 1.0f) * 0.38f;
            _damageFlash.Color = new Color(0.85f, 0.12f, 0.10f, a);
        }

        if (_crosshair.Visible && _buildController != null && _buildController.IsDismantleMode)
        {
            string filterText = _buildController.DismantleFilter.HasValue
                ? PlacedStructure.GetDisplayName(_buildController.DismantleFilter.Value)
                : "Off";
            string disKey = KeybindConfig.GetKeyName(GameAction.DismantleMode);
            string filterKey = KeybindConfig.GetKeyName(GameAction.DismantleFilter);
            int count = _buildController.DismantleTargetCount;
            _promptLabel.Text = $"DISMANTLE (Filter: {filterText})  |  Hold [LMB] Remove ({count})  [Ctrl] Multi  [{filterKey}] Filter  [{disKey}] Exit";
            _promptLabel.Visible = true;

            float prog = _buildController.DismantleProgress;
            _dismantleBar.Visible = prog > 0.001f;
            _dismantleBar.Value = prog * 100.0f;
        }
        else if (_crosshair.Visible && _player != null && _player.HoveredBeltLeverId > 0)
        {
            _dismantleBar.Visible = false;
            _promptLabel.Text = "[LMB] Reverse Belt Line";
            _promptLabel.Visible = true;
        }
        else if (_crosshair.Visible && _buildController != null && !_buildController.IsBuildModeActive && _buildController.GetHoveredSplinePipe() is SplinePipe pipe)
        {
            _dismantleBar.Visible = false;
            string fluidName = ItemCatalog.GetDisplayName(pipe.Fluid);
            _promptLabel.Text = $"Spline Pipe  |  Fluid: {fluidName}  |  Flow: {pipe.FlowRatePerMin:F0} m^3/min  |  Head Lift: {pipe.HeadLiftMeters:F1}m  |  Fill: {pipe.FillRatio * 100.0f:F0}%";
            _promptLabel.Visible = true;
        }
        else if (_crosshair.Visible && _buildController != null && !_buildController.IsBuildModeActive && _buildController.GetHoveredMachine() is FactoryMachine m)
        {
            _dismantleBar.Visible = false;
            string outText = m.OutputCount > 0 ? $"Out: {m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem)}" : "Out: 0";
            string extra = m.Kind == MachineKind.ManualBloomery
                ? $"  |  Fuel: {m.FuelCount}  Slag: {m.SlagCount}"
                : m.Kind == MachineKind.WaterBoiler
                    ? $"  |  Fuel: {m.FuelCount}  Press: {m.BoilerPressure * 100.0f:F0}%"
                    : "";
            _promptLabel.Text = $"{m.Kind} [{m.State}]  |  {outText}{extra}  |  [F] Interact";
            _promptLabel.Visible = true;
        }
        else if (_crosshair.Visible && _buildController != null && _buildController.IsBuildModeActive)
        {
            _dismantleBar.Visible = false;
            string piece = PlacedStructure.GetDisplayName(_buildController.SelectedType);
            string mode = PlacedStructure.GetModeName(_buildController.CurrentBuildMode);
            string wheelKey = KeybindConfig.GetKeyName(GameAction.BuildWheel);
            string modeKey = KeybindConfig.GetKeyName(GameAction.BuildMode);
            string rotKey = KeybindConfig.GetKeyName(GameAction.RotateBuild);
            string disKey = KeybindConfig.GetKeyName(GameAction.DismantleMode);
            string actionHint = _buildController.IsAnchoring ? "[LMB] Finish  [RMB] Cancel" : "[LMB] Place  [MMB] Copy";
            _promptLabel.Text = $"{piece} ({mode})  |  {actionHint}  [{wheelKey}] Wheel  [{modeKey}] Mode  [{rotKey}] Rotate  [{disKey}] Dismantle";
            _promptLabel.Visible = true;
        }
        else if (_player?.HoveredDeposit != null && _crosshair.Visible)
        {
            _dismantleBar.Visible = false;
            MineralDeposit d = _player.HoveredDeposit;
            string name = MineralDeposit.GetDisplayName(d.Ore);
            _promptLabel.Text = _player.EquippedTool == ToolType.Chisel
                ? $"[LMB] Mine {name}"
                : $"Equip Chisel [1] to mine {name}";
            _promptLabel.Visible = true;
        }
        else
        {
            _dismantleBar.Visible = false;
            _promptLabel.Visible = false;
        }

        if (_toastTimer > 0.0f)
        {
            _toastTimer -= (float)delta;
            _toastLabel.Visible = _toastTimer > 0.0f;
            float alpha = Mathf.Clamp(_toastTimer / 0.5f, 0.0f, 1.0f);
            _toastLabel.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void OnDepositMined(OreType ore, int gained, int total)
    {
        ShowToast($"+{gained} {MineralDeposit.GetDisplayName(ore)}  (Total: {total})");
    }

    private void OnEquipmentChanged(int slot, ToolType tool)
    {
        RefreshHotbar();
        string name = ToolInfo.GetDisplayName(tool);
        ShowToast(string.IsNullOrEmpty(name) ? "Equipped: Empty" : $"Equipped: {name}");
    }

    private void OnPlayerDamaged(float amount)
    {
        _damageFlashTimer = 0.35f;
        _damageFlash.Visible = true;
        ShowToast($"-{amount:F0} HP");
    }

    private void OnAttackDodged()
    {
        ShowToast("DODGED! (Roll I-Frames)");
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

        _damageFlash = new ColorRect
        {
            Name = "DamageFlash",
            Color = new Color(0.85f, 0.12f, 0.10f, 0.0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _damageFlash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_damageFlash);

        _oceanWarningLabel = new Label
        {
            Name = "OceanWarningLabel",
            Text = "DENSE OCEAN FOG — TURN BACK!",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _oceanWarningLabel.AnchorLeft = 0.05f;
        _oceanWarningLabel.AnchorRight = 0.95f;
        _oceanWarningLabel.AnchorTop = 0.0f;
        _oceanWarningLabel.AnchorBottom = 0.0f;
        _oceanWarningLabel.OffsetTop = 64;
        _oceanWarningLabel.OffsetBottom = 94;
        _oceanWarningLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.38f, 0.24f));
        root.AddChild(_oceanWarningLabel);

        BuildVitalsBars(root);
        BuildHotbar(root);

        var center = new CenterContainer { Name = "CrosshairCenter" };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        center.MouseFilter = Control.MouseFilterEnum.Ignore;
        root.AddChild(center);

        _crosshair = new ColorRect
        {
            Name = "Crosshair",
            CustomMinimumSize = new Vector2(4, 4),
            Color = new Color(0.92f, 0.96f, 0.90f, 0.85f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        center.AddChild(_crosshair);

        _dismantleBar = CreateBar(new Color(0.92f, 0.34f, 0.18f), 10);
        _dismantleBar.CustomMinimumSize = new Vector2(180, 10);
        _dismantleBar.SetAnchorsPreset(Control.LayoutPreset.Center);
        _dismantleBar.OffsetLeft = -90;
        _dismantleBar.OffsetRight = 90;
        _dismantleBar.OffsetTop = 20;
        _dismantleBar.OffsetBottom = 30;
        _dismantleBar.Visible = false;
        root.AddChild(_dismantleBar);

        _promptLabel = new Label
        {
            Name = "PromptLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _promptLabel.AnchorLeft = 0.08f;
        _promptLabel.AnchorRight = 0.92f;
        _promptLabel.AnchorTop = 1.0f;
        _promptLabel.AnchorBottom = 1.0f;
        _promptLabel.OffsetTop = -126;
        _promptLabel.OffsetBottom = -84;
        _promptLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.97f, 0.92f));
        _promptLabel.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.07f, 0.07f, 0.78f),
            BorderColor = new Color(0.28f, 0.36f, 0.34f, 0.72f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            AntiAliasing = true,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
            ContentMarginLeft = 12,
            ContentMarginRight = 12
        });
        root.AddChild(_promptLabel);

        _toastLabel = new Label
        {
            Name = "ToastLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _toastLabel.AnchorLeft = 0.05f;
        _toastLabel.AnchorRight = 0.95f;
        _toastLabel.AnchorTop = 1.0f;
        _toastLabel.AnchorBottom = 1.0f;
        _toastLabel.OffsetTop = -168;
        _toastLabel.OffsetBottom = -136;
        _toastLabel.AddThemeColorOverride("font_color", new Color(0.75f, 0.96f, 0.72f));
        root.AddChild(_toastLabel);
    }

    private void BuildVitalsBars(Control root)
    {
        var box = new VBoxContainer
        {
            Name = "VitalsBox",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        box.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        box.OffsetLeft = -115;
        box.OffsetRight = 115;
        box.OffsetTop = 14;
        box.OffsetBottom = 52;
        box.AddThemeConstantOverride("separation", 5);
        root.AddChild(box);

        _healthBar = CreateBar(new Color(0.72f, 0.22f, 0.20f), 14);
        _staminaBar = CreateBar(new Color(0.74f, 0.62f, 0.22f), 10);

        box.AddChild(_healthBar);
        box.AddChild(_staminaBar);
    }

    private void BuildHotbar(Control root)
    {
        _slotNormalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.10f, 0.09f, 0.80f),
            BorderColor = new Color(0.30f, 0.34f, 0.31f, 0.9f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
            ContentMarginLeft = 6,
            ContentMarginRight = 6
        };

        _slotActiveStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.20f, 0.15f, 0.92f),
            BorderColor = new Color(0.42f, 0.86f, 0.48f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
            ContentMarginLeft = 6,
            ContentMarginRight = 6
        };

        var row = new HBoxContainer
        {
            Name = "HotbarRow",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        row.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        row.OffsetLeft = -240;
        row.OffsetRight = 240;
        row.OffsetTop = -74;
        row.OffsetBottom = -16;
        row.AddThemeConstantOverride("separation", 6);
        root.AddChild(row);

        for (int i = 0; i < 6; i++)
        {
            var slot = new PanelContainer
            {
                CustomMinimumSize = new Vector2(58, 54),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            slot.AddThemeStyleboxOverride("panel", _slotNormalStyle);

            var icon = new ToolIconView
            {
                CustomMinimumSize = new Vector2(46, 46),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            slot.AddChild(icon);

            _hotbarSlots[i] = slot;
            _hotbarIcons[i] = icon;
            row.AddChild(slot);
        }
    }

    private static ProgressBar CreateBar(Color fillColor, float height)
    {
        var bar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(230, height),
            ShowPercentage = false,
            Value = 100,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        var bg = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.08f, 0.78f),
            BorderColor = new Color(0.32f, 0.36f, 0.33f, 0.9f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1
        };

        var fill = new StyleBoxFlat
        {
            BgColor = fillColor
        };

        bar.AddThemeStyleboxOverride("background", bg);
        bar.AddThemeStyleboxOverride("fill", fill);
        return bar;
    }
}
