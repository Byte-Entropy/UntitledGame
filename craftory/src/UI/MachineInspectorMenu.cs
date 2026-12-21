using System.Collections.Generic;
using System.Text;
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
    private SplinePipe? _pipe;

    private Control _root = null!;
    private Label _titleLabel = null!;
    private Label _stateLabel = null!;
    private Label _noteLabel = null!;
    private Label _detailsLabel = null!;
    private ProgressBar _progressBar = null!;
    private Label _progressCaption = null!;
    private ProgressBar _fluidBar = null!;
    private Label _fluidCaption = null!;

    private HBoxContainer _recipeRow = null!;
    private OptionButton _recipeSelect = null!;
    private List<RecipeDef> _availableRecipes = new();

    private Button _pumpBtn = null!;
    private Button _coalBtn = null!;
    private Button _loadInputBtn = null!;
    private Button _slagBtn = null!;
    private Button _collectBtn = null!;
    private Button _flushPipeBtn = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
        {
            _builder = GetNodeOrNull<BuildController>(BuildControllerPath);
            if (_builder != null)
            {
                _builder.MachineInspectRequested += OpenForMachine;
                _builder.PipeInspectRequested += OpenForPipe;
            }
        }
        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
        }

        BuildUi();
        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (!_isOpen || GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.F)
        {
            SetOpen(false);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (_isOpen)
        {
            if (_machine != null) RefreshMachineView();
            else if (_pipe != null) RefreshPipeView();
        }
    }

    public void OpenForMachine(FactoryMachine machine)
    {
        _pipe = null;
        _machine = machine;
        PopulateRecipes();
        SetOpen(true);
        RefreshMachineView();
    }

    public void OpenForPipe(SplinePipe pipe)
    {
        _machine = null;
        _pipe = pipe;
        SetOpen(true);
        RefreshPipeView();
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (open)
        {
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        }
        else
        {
            _machine = null;
            _pipe = null;
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void PopulateRecipes()
    {
        _recipeSelect.Clear();
        _availableRecipes.Clear();
        if (_machine == null || !_machine.SupportsRecipeSelection)
        {
            _recipeRow.Visible = false;
            return;
        }

        _availableRecipes = RecipeCatalog.GetForMachine(_machine.Kind);
        _recipeRow.Visible = _availableRecipes.Count > 0;
        int activeIdx = 0;
        for (int i = 0; i < _availableRecipes.Count; i++)
        {
            _recipeSelect.AddItem($"Era {_availableRecipes[i].Era}: {_availableRecipes[i].Title}", i);
            if (_availableRecipes[i].Id == _machine.SelectedRecipeId) activeIdx = i;
        }
        if (_availableRecipes.Count > 0) _recipeSelect.Selected = activeIdx;
    }

    private void RefreshPipeView()
    {
        if (_pipe == null) return;
        _titleLabel.Text = "SPLINE FLUID PIPE";
        _stateLabel.Text = _pipe.FillRatio > 0.01f ? "[FLOWING]" : "[EMPTY]";
        _stateLabel.AddThemeColorOverride("font_color", _pipe.FillRatio > 0.01f ? new Color(0.36f, 0.90f, 0.98f) : new Color(0.74f, 0.78f, 0.76f));
        _noteLabel.Text = $"Fluid: {ItemCatalog.GetDisplayName(_pipe.Fluid)}";

        _recipeRow.Visible = false;
        _progressCaption.Visible = false;
        _progressBar.Visible = false;
        _fluidCaption.Visible = true;
        _fluidBar.Visible = true;

        _fluidBar.Value = _pipe.FillRatio * 100.0f;
        _fluidCaption.Text = $"Pipe Fill: {Mathf.RoundToInt(_pipe.FillRatio * 100.0f)}%";
        _detailsLabel.Text =
            $"Flow Rate: {_pipe.FlowRatePerMin:F0} m^3/min\n" +
            $"Head Lift: {_pipe.HeadLiftMeters:F1} m\n" +
            $"Length: {_pipe.Spline.TotalLength:F1} m";

        _pumpBtn.Visible = false;
        _coalBtn.Visible = false;
        _loadInputBtn.Visible = false;
        _slagBtn.Visible = false;
        _collectBtn.Visible = false;
        _flushPipeBtn.Visible = true;
    }

    private void RefreshMachineView()
    {
        if (_machine == null) return;
        FactoryMachine m = _machine;

        _progressCaption.Visible = true;
        _progressBar.Visible = true;
        _fluidCaption.Visible = true;
        _fluidBar.Visible = true;
        _flushPipeBtn.Visible = false;

        _titleLabel.Text = FormatMachineTitle(m.Kind);
        bool unpowered = m.PowerDrawMw > 0.0f && !m.IsPowered;
        if (unpowered)
        {
            _stateLabel.Text = "[UNPOWERED]";
            _stateLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.44f, 1.0f));
        }
        else
        {
            _stateLabel.Text = $"[{m.State.ToString().ToUpperInvariant()}]";
            _stateLabel.AddThemeColorOverride("font_color", m.State switch
            {
                MachineState.Working => new Color(0.42f, 0.94f, 0.56f),
                MachineState.Blocked => new Color(0.96f, 0.72f, 0.28f),
                MachineState.Starved => new Color(0.96f, 0.36f, 0.32f),
                _ => new Color(0.76f, 0.80f, 0.78f)
            });
        }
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

        var inSb = new StringBuilder();
        foreach (var kvp in m.InputBuffers)
        {
            if (kvp.Value <= 0) continue;
            if (inSb.Length > 0) inSb.Append(", ");
            inSb.Append($"{kvp.Value}x {ItemCatalog.GetDisplayName(kvp.Key)}");
        }
        string inStr = inSb.Length > 0 ? inSb.ToString() : "Empty";
        string outStr = m.OutputCount > 0 ? $"{m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem)}" : "Empty";
        string pwrStr = m.PowerGenerationMw > 0.0f
            ? $"+{m.PowerGenerationMw:F0} MW"
            : m.PowerDrawMw > 0.0f
                ? $"{(m.IsPowered ? "Powered" : "Unpowered")} ({m.PowerDrawMw:F0} MW)"
                : "Mechanical / Steam";

        _detailsLabel.Text =
            $"Input Buffers: {inStr}\n" +
            $"Output Buffer: {outStr}\n" +
            $"Fuel (Coal): {m.FuelCount}   |   Slag: {m.SlagCount}\n" +
            $"Power: {pwrStr}";

        int playerCoal = _player?.GetItemCount(ItemId.Coal) ?? 0;

        _pumpBtn.Visible = m.Kind == MachineKind.WaterPump;
        _pumpBtn.Disabled = m.FluidOutput == ItemId.None;

        _coalBtn.Visible = m.Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery;
        _coalBtn.Text = $"Stoke Coal (Have: {playerCoal})";
        _coalBtn.Disabled = playerCoal <= 0;

        _loadInputBtn.Visible = m.SupportsRecipeSelection;
        _loadInputBtn.Disabled = !CanLoadAnyIngredientFromPlayer(m);

        _slagBtn.Visible = m.Kind == MachineKind.ManualBloomery && m.SlagCount > 0;
        _collectBtn.Visible = m.OutputCount > 0;
    }

    private bool CanLoadAnyIngredientFromPlayer(FactoryMachine m)
    {
        if (_player == null) return false;
        RecipeDef? r = m.GetActiveRecipe();
        if (r == null) return false;
        for (int i = 0; i < r.Inputs.Length; i++)
        {
            ItemId id = r.Inputs[i].Item;
            if (!ItemCatalog.IsFluid(id) && _player.GetItemCount(id) > 0) return true;
        }
        return false;
    }

    private void LoadIngredientsFromPlayer()
    {
        if (_machine == null || _player == null) return;
        RecipeDef? r = _machine.GetActiveRecipe();
        if (r == null) return;

        for (int i = 0; i < r.Inputs.Length; i++)
        {
            ItemId id = r.Inputs[i].Item;
            if (ItemCatalog.IsFluid(id)) continue;
            int transfer = Mathf.Min(4, _player.GetItemCount(id));
            for (int k = 0; k < transfer; k++)
            {
                if (_machine.TryInsertItem(id)) _player.TryConsumeItem(id, 1);
                else break;
            }
        }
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

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(500, 0) };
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

        _recipeRow = new HBoxContainer { Visible = false };
        _recipeRow.AddChild(new Label { Text = "Recipe:", CustomMinimumSize = new Vector2(68, 0) });
        _recipeSelect = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _recipeSelect.ItemSelected += idx =>
        {
            int i = (int)idx;
            if (_machine != null && i >= 0 && i < _availableRecipes.Count)
            {
                _machine.SetRecipe(_availableRecipes[i].Id);
            }
        };
        _recipeRow.AddChild(_recipeSelect);
        vb.AddChild(_recipeRow);

        _progressCaption = new Label { Text = "Progress" };
        vb.AddChild(_progressCaption);
        _progressBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 18) };
        vb.AddChild(_progressBar);

        _fluidCaption = new Label { Text = "Fluid" };
        vb.AddChild(_fluidCaption);
        _fluidBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 18) };
        vb.AddChild(_fluidBar);

        _detailsLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _detailsLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.86f));
        vb.AddChild(_detailsLabel);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        vb.AddChild(actions);

        _pumpBtn = new Button { Text = "Manual Pump (+Water)", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _pumpBtn.Pressed += () => _machine?.TriggerManualPump();
        actions.AddChild(_pumpBtn);

        _coalBtn = new Button { Text = "Stoke Coal", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _coalBtn.Pressed += () =>
        {
            if (_machine == null || _player == null) return;
            int take = Mathf.Min(4, _player.GetItemCount(ItemId.Coal));
            if (take > 0 && _player.TryConsumeItem(ItemId.Coal, take))
            {
                _machine.AddFuel(take);
            }
        };
        actions.AddChild(_coalBtn);

        _loadInputBtn = new Button { Text = "Load Inputs", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _loadInputBtn.Pressed += LoadIngredientsFromPlayer;
        actions.AddChild(_loadInputBtn);

        _slagBtn = new Button { Text = "Clear Slag", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _slagBtn.Pressed += () => _machine?.ClearSlag();
        actions.AddChild(_slagBtn);

        _collectBtn = new Button { Text = "Collect Output", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _collectBtn.Pressed += () =>
        {
            if (_machine == null || _player == null) return;
            int taken = _machine.CollectAllOutputs(out ItemId item);
            if (taken > 0) _player.AddItem(item, taken);
        };
        actions.AddChild(_collectBtn);

        _flushPipeBtn = new Button { Text = "Flush Pipe", CustomMinimumSize = new Vector2(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
        _flushPipeBtn.Pressed += () => _pipe?.Flush();
        actions.AddChild(_flushPipeBtn);

        var closeBtn = new Button { Text = "Close [F / Esc]", CustomMinimumSize = new Vector2(0, 34) };
        closeBtn.Pressed += () => SetOpen(false);
        vb.AddChild(closeBtn);
    }

    private static string FormatMachineTitle(MachineKind kind) => kind switch
    {
        MachineKind.ManualBloomery => "MANUAL BLOOMERY",
        MachineKind.WaterBoiler => "WATER BOILER",
        MachineKind.SteamMiner => "STEAM MINER",
        MachineKind.ElectricMiner => "ELECTRIC MINER",
        MachineKind.LaserOpticMiner => "LASER OPTIC MINER",
        MachineKind.Smelter => "SMELTER",
        MachineKind.ChemicalReactor => "CHEMICAL REACTOR",
        MachineKind.PcbAssembler => "PCB ASSEMBLER",
        MachineKind.SteamTurbine => "STEAM TURBINE",
        MachineKind.PowerPylon => "POWER PYLON",
        MachineKind.LaserRelay => "OPTICAL LASER RELAY",
        MachineKind.PortalGate => "SPATIAL PORTAL GATE",
        MachineKind.WaterPump => "WATER PUMP",
        MachineKind.WaterTower => "WATER TOWER",
        _ => kind.ToString().ToUpperInvariant()
    };
}
