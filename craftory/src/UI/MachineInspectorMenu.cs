using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class MachineInspectorMenu : CanvasLayer
{
    [Export] public NodePath? BuildControllerPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }

    private BuildController? _builder;
    private PlayerController? _player;
    private FactoryMachine? _machine;

    private Control _root = null!;
    private Label _titleLabel = null!;
    private Label _stateLabel = null!;
    private Label _noteLabel = null!;
    private Label _detailsLabel = null!;
    private ProgressBar _progressBar = null!;
    private Label _progressCaption = null!;
    private ProgressBar _fluidBar = null!;
    private Label _fluidCaption = null!;

    private Button _pumpBtn = null!;
    private Button _coalBtn = null!;
    private Button _slagBtn = null!;
    private Button _collectBtn = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
        {
            _builder = GetNodeOrNull<BuildController>(BuildControllerPath);
            if (_builder != null) _builder.MachineInspectRequested += OpenForMachine;
        }
        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
        }

        BuildUi();
        SetOpen(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_isOpen || GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && (key.Keycode == Key.F || key.Keycode == Key.Escape))
        {
            SetOpen(false);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (_isOpen && _machine != null)
        {
            RefreshView();
        }
    }

    public void OpenForMachine(FactoryMachine machine)
    {
        _machine = machine;
        SetOpen(true);
        RefreshView();
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (!open) _machine = null;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void RefreshView()
    {
        if (_machine == null) return;
        FactoryMachine m = _machine;

        _titleLabel.Text = m.Kind.ToString().ToUpperInvariant();
        _stateLabel.Text = $"[{m.State.ToString().ToUpperInvariant()}]";
        _stateLabel.AddThemeColorOverride("font_color", m.State switch
        {
            MachineState.Working => new Color(0.42f, 0.94f, 0.56f),
            MachineState.Blocked => new Color(0.96f, 0.72f, 0.28f),
            MachineState.Starved => new Color(0.96f, 0.36f, 0.32f),
            _ => new Color(0.76f, 0.80f, 0.78f)
        });
        _noteLabel.Text = m.StatusNote;

        float barVal = m.Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine
            ? m.BoilerPressure * 100.0f
            : m.CraftProgressRatio * 100.0f;
        _progressBar.Value = barVal;
        _progressCaption.Text = m.Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine
            ? $"Steam Pressure: {Mathf.RoundToInt(barVal)}%"
            : $"Cycle Progress: {Mathf.RoundToInt(barVal)}%";

        bool showStorage = m.Kind is MachineKind.WaterTower or MachineKind.WaterPump;
        float fluidPct = showStorage ? m.FluidStorageLevel * 100.0f : m.FluidInputLevel * 100.0f;
        ItemId fluidId = showStorage ? m.StoredFluid : m.FluidInputItem;
        _fluidBar.Value = fluidPct;
        _fluidCaption.Text = showStorage
            ? $"Reservoir ({ItemCatalog.GetDisplayName(fluidId)}): {Mathf.RoundToInt(m.FluidStorageLevel * 200.0f)} / 200 L"
            : $"Fluid Input ({ItemCatalog.GetDisplayName(fluidId)}): {Mathf.RoundToInt(fluidPct)}%";

        string inStr = m.InputCount > 0 ? $"{m.InputCount}x {ItemCatalog.GetDisplayName(m.InputItem)}" : "Empty";
        string outStr = m.OutputCount > 0 ? $"{m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem)}" : "Empty";
        string pwrStr = m.PowerGenerationMw > 0.0f
            ? $"+{m.PowerGenerationMw:F0} MW"
            : m.PowerDrawMw > 0.0f
                ? $"{(m.IsPowered ? "Powered" : "Unpowered")} ({m.PowerDrawMw:F0} MW)"
                : "Mechanical / Steam";

        _detailsLabel.Text =
            $"Input Buffer: {inStr}\n" +
            $"Output Buffer: {outStr}\n" +
            $"Fuel (Coal): {m.FuelCount}   |   Slag: {m.SlagCount}\n" +
            $"Power: {pwrStr}";

        _pumpBtn.Visible = m.Kind == MachineKind.WaterPump;
        _pumpBtn.Disabled = m.FluidOutput == ItemId.None;
        _coalBtn.Visible = m.Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery;
        _slagBtn.Visible = m.Kind == MachineKind.ManualBloomery && m.SlagCount > 0;
        _collectBtn.Visible = m.OutputCount > 0;
    }

    private void BuildUi()
    {
        _root = new Control { Name = "MachineInspectorRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.56f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(460, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.11f, 0.11f, 0.96f),
            BorderColor = new Color(0.36f, 0.46f, 0.42f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            AntiAliasing = true,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
            ContentMarginLeft = 22,
            ContentMarginRight = 22
        });
        center.AddChild(panel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        panel.AddChild(vb);

        var headerRow = new HBoxContainer();
        _titleLabel = new Label { Text = "MACHINE", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _stateLabel = new Label { Text = "[IDLE]" };
        headerRow.AddChild(_titleLabel);
        headerRow.AddChild(_stateLabel);
        vb.AddChild(headerRow);

        _noteLabel = new Label { Text = "" };
        _noteLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.92f, 0.84f));
        vb.AddChild(_noteLabel);

        _progressCaption = new Label { Text = "Progress" };
        vb.AddChild(_progressCaption);
        _progressBar = new ProgressBar { MinValue = 0, MaxValue = 100, CustomMinimumSize = new Vector2(0, 20) };
        vb.AddChild(_progressBar);

        _fluidCaption = new Label { Text = "Fluid" };
        vb.AddChild(_fluidCaption);
        _fluidBar = new ProgressBar { MinValue = 0, MaxValue = 100, CustomMinimumSize = new Vector2(0, 20) };
        vb.AddChild(_fluidBar);

        _detailsLabel = new Label { Text = "" };
        _detailsLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.86f));
        vb.AddChild(_detailsLabel);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        vb.AddChild(actions);

        _pumpBtn = new Button { Text = "Manual Pump (+Water)", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _pumpBtn.Pressed += () => _machine?.TriggerManualPump();
        actions.AddChild(_pumpBtn);

        _coalBtn = new Button { Text = "Stoke Coal (+4)", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _coalBtn.Pressed += () => _machine?.AddFuel(4);
        actions.AddChild(_coalBtn);

        _slagBtn = new Button { Text = "Clear Slag", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _slagBtn.Pressed += () => _machine?.ClearSlag();
        actions.AddChild(_slagBtn);

        _collectBtn = new Button { Text = "Collect Output", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _collectBtn.Pressed += () =>
        {
            if (_machine == null || _player == null) return;
            int taken = _machine.CollectAllOutputs(out ItemId item);
            if (taken > 0)
            {
                OreType asOre = ItemCatalog.ToOre(item);
                if (asOre != OreType.None) _player.AddOreToInventory(asOre, taken);
            }
        };
        actions.AddChild(_collectBtn);

        var closeBtn = new Button { Text = "Close [F / Esc]", CustomMinimumSize = new Vector2(0, 34) };
        closeBtn.Pressed += () => SetOpen(false);
        vb.AddChild(closeBtn);
    }
}
