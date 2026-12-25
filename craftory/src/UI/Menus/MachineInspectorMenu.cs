using System.Collections.Generic;
using System.Text;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * [F] Machine & Spline Pipe inspector menu: displays live 20 TPS machine state, input/output/fluid gauges,
 * recipe selector, overclock tuning, manual coal/water/crank controls, power grid totals, and pipe flushing.
 */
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
    private CutCornerPanel _statusTagPlate = null!;
    private Label _stateLabel = null!;
    private Label _noteLabel = null!;
    private Label _detailsLabel = null!;

    private Control _progressBlock = null!;
    private Label _progressCaption = null!;
    private Label _progressPctLabel = null!;
    private AnalogBarGauge _progressGauge = null!;

    private Label _fluidCaption = null!;
    private Label _fluidPctLabel = null!;
    private AnalogBarGauge _fluidGauge = null!;

    private CutCornerPanel _recipeWell = null!;
    private OptionButton _recipeSelect = null!;
    private List<RecipeDef> _availableRecipes = new();

    private CutCornerPanel _clockWell = null!;
    private Label _clockInfoLabel = null!;

    private Button _pumpBtn = null!;
    private Button _coalBtn = null!;
    private Button _loadInputBtn = null!;
    private Button _slagBtn = null!;
    private Button _collectBtn = null!;
    private Button _flushPipeBtn = null!;
    private Button _valveToggleBtn = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    /*
     * Places the inspector on Layer 9, subscribes to BuildController inspect signals, resolves
     * PlayerController, builds the modal UI, and starts closed.
     */
    public override void _Ready()
    {
        // Layer 9 sits above HUD and standard modals (Layers 4-8) and below PauseMenu (Layer 10).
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

    /*
     * Closes the inspector when [F] is pressed while open and unpaused.
     */
    public override void _Input(InputEvent @event)
    {
        if (!_isOpen || GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.F)
        {
            SetOpen(false);
            GetViewport().SetInputAsHandled();
        }
    }

    /*
     * Polls the inspected FactoryMachine or SplinePipe every frame while open to keep gauges,
     * buffers, power grid totals, and action buttons live.
     */
    public override void _Process(double delta)
    {
        if (_isOpen)
        {
            if (_machine != null) RefreshMachineView();
            else if (_pipe != null) RefreshPipeView();
        }
    }

    /*
     * Binds the inspector to a FactoryMachine, populates its recipe dropdown, opens the modal,
     * and performs an immediate UI refresh.
     */
    public void OpenForMachine(FactoryMachine machine)
    {
        _pipe = null;
        _machine = machine;
        PopulateRecipes();
        SetOpen(true);
        RefreshMachineView();
    }

    /*
     * Binds the inspector to a SplinePipe, opens the modal, and displays live fluid fill/flow stats.
     */
    public void OpenForPipe(SplinePipe pipe)
    {
        _machine = null;
        _pipe = pipe;
        SetOpen(true);
        RefreshPipeView();
    }

    /*
     * Shows or hides the inspector modal, clears active targets on close, and syncs with UiMenuStack.
     */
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

    /*
     * Populates the recipe OptionButton from RecipeCatalog for the inspected machine's MachineKind
     * and selects its currently active recipe.
     */
    private void PopulateRecipes()
    {
        _recipeSelect.Clear();
        _availableRecipes.Clear();
        if (_machine == null || !_machine.SupportsRecipeSelection)
        {
            _recipeWell.Visible = false;
            return;
        }

        _availableRecipes = RecipeCatalog.GetForMachine(_machine.Kind);
        _recipeWell.Visible = _availableRecipes.Count > 0;
        int activeIdx = 0;
        for (int i = 0; i < _availableRecipes.Count; i++)
        {
            _recipeSelect.AddItem($"ERA {_availableRecipes[i].Era} Â· {_availableRecipes[i].Title.ToUpperInvariant()}", i);
            if (_availableRecipes[i].Id == _machine.SelectedRecipeId) activeIdx = i;
        }
        if (_availableRecipes.Count > 0) _recipeSelect.Selected = activeIdx;
    }

    /*
     * Updates the top-right status badge text, label color, and CutCornerPanel border color.
     */
    private void SetStatusTag(string text, Color col)
    {
        _stateLabel.Text = text;
        _stateLabel.AddThemeColorOverride("font_color", col);
        _statusTagPlate.BorderColor = col;
        _statusTagPlate.QueueRedraw();
    }

    /*
     * Refreshes all labels, fill gauge, and flush button visibility for an inspected SplinePipe.
     */
    private void RefreshPipeView()
    {
        if (_pipe == null) return;
        _titleLabel.Text = "SPLINE FLUID PIPE";
        SetStatusTag(_pipe.FillRatio > 0.01f ? "FLOWING" : "EMPTY",
            _pipe.FillRatio > 0.01f ? IndustrialTheme.SignalFluid : IndustrialTheme.MutedText);
        _noteLabel.Text = $"MEDIUM: {ItemCatalog.GetDisplayName(_pipe.Fluid).ToUpperInvariant()}";

        _recipeWell.Visible = false;
        _clockWell.Visible = false;
        _progressBlock.Visible = false;

        _fluidCaption.Text = "PIPE FILL LEVEL";
        _fluidPctLabel.Text = $"{Mathf.RoundToInt(_pipe.FillRatio * 100.0f),3}%";
        _fluidGauge.SetValue(_pipe.FillRatio, IndustrialTheme.SignalFluid);

        _detailsLabel.Text =
            $"FLOW RATE  : {_pipe.FlowRatePerMin,5:F0} mÂ³/min\n" +
            $"HEAD LIFT  : {_pipe.HeadLiftMeters,5:F1} m\n" +
            $"SPAN LENGTH: {_pipe.Spline.TotalLength,5:F1} m";

        _pumpBtn.Visible = false;
        _coalBtn.Visible = false;
        _loadInputBtn.Visible = false;
        _slagBtn.Visible = false;
        _collectBtn.Visible = false;
        _valveToggleBtn.Visible = false;
        _flushPipeBtn.Visible = true;
    }

    /*
     * Refreshes status badge, progress/pressure/grid-load gauge, fluid gauge, overclock readout,
     * material balance table, power grid telemetry, and context-sensitive action buttons for _machine.
     */
    private void RefreshMachineView()
    {
        if (_machine == null) return;
        FactoryMachine m = _machine;

        _progressBlock.Visible = true;
        _flushPipeBtn.Visible = false;

        _titleLabel.Text = FormatMachineTitle(m.Kind);
        bool unpowered = m.PowerDrawMw > 0.0f && !m.IsPowered;
        if (unpowered)
        {
            SetStatusTag("UNPOWERED", IndustrialTheme.SignalWarn);
        }
        else
        {
            Color col = m.State switch
            {
                MachineState.Working => IndustrialTheme.SignalOk,
                MachineState.Blocked => IndustrialTheme.SignalSolid,
                MachineState.Starved => IndustrialTheme.SignalWarn,
                _ => IndustrialTheme.MutedText
            };
            SetStatusTag(m.State.ToString().ToUpperInvariant(), col);
        }
        _noteLabel.Text = m.StatusNote.ToUpperInvariant();

        float bar01 = m.Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine
            ? m.BoilerPressure
            : m.CraftProgressRatio;
        _progressCaption.Text = m.Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine
            ? "STEAM PRESSURE"
            : "CYCLE PROGRESS";
        _progressPctLabel.Text = $"{Mathf.RoundToInt(bar01 * 100.0f),3}%";
        _progressGauge.SetValue(bar01, m.Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine ? IndustrialTheme.SignalFluid : IndustrialTheme.SignalSolid);

        SimulationRunner? sim = GetNodeOrNull<SimulationRunner>("../SimulationRunner");
        if (sim != null && m.Kind is MachineKind.PowerPylon or MachineKind.LaserRelay)
        {
            PowerNetwork pwr = sim.World.Power;
            float load01 = pwr.TotalGeneratedMw > 0.01f
                ? Mathf.Clamp(pwr.TotalDemandMw / pwr.TotalGeneratedMw, 0.0f, 1.0f)
                : (pwr.TotalDemandMw > 0.01f ? 1.0f : 0.0f);
            _progressCaption.Text = "POWER GRID LOAD";
            _progressPctLabel.Text = $"{Mathf.RoundToInt(load01 * 100.0f),3}%";
            _progressGauge.SetValue(load01, load01 > 0.95f ? IndustrialTheme.SignalWarn : IndustrialTheme.SignalOk);
        }

        bool showStorage = m.Kind is MachineKind.WaterTower or MachineKind.WaterPump;
        float fluid01 = showStorage ? m.FluidStorageLevel : m.FluidInputLevel;
        ItemId fluidId = showStorage ? m.StoredFluid : m.FluidInputItem;
        string fName = ItemCatalog.GetDisplayName(fluidId).ToUpperInvariant();

        if (m.Kind == MachineKind.WaterTower)
        {
            _fluidCaption.Text = $"RESERVOIR [{fName}]";
            _fluidPctLabel.Text = $"{Mathf.RoundToInt(fluid01 * 1000.0f),4}/1000 L";
        }
        else if (m.Kind == MachineKind.WaterPump)
        {
            _fluidCaption.Text = $"PUMP CHAMBER [{fName}]";
            _fluidPctLabel.Text = $"{Mathf.RoundToInt(fluid01 * 100.0f),3}%";
        }
        else
        {
            _fluidCaption.Text = $"FLUID INPUT [{fName}]";
            _fluidPctLabel.Text = $"{Mathf.RoundToInt(fluid01 * 100.0f),3}%";
        }
        _fluidGauge.SetValue(fluid01, IndustrialTheme.SignalFluid);

        _clockWell.Visible = m.SupportsClockTuning;
        if (m.SupportsClockTuning)
        {
            int pct = Mathf.RoundToInt(m.ClockScale * 100.0f);
            float inMult = m.OverclockInputMultiplier;
            _clockInfoLabel.Text = m.ClockScale > 1.001f
                ? $"CLOCK: {pct,3}%   IN COST: {inMult:F2}x (OVERCLOCK)"
                : $"CLOCK: {pct,3}%   IN COST: 1.00x (OPTIMAL)";
            _clockInfoLabel.AddThemeColorOverride("font_color", m.ClockScale > 1.001f ? IndustrialTheme.SignalSolid : IndustrialTheme.Brass);
        }

        float cyclesPerMin = 1200.0f / Mathf.Max(2, m.EffectiveDurationTicks);
        var sb = new StringBuilder();

        if (m.IsMiner)
        {
            string oreName = ItemCatalog.GetDisplayName(m.ExtractionSource).ToUpperInvariant();
            sb.AppendLine($"[OUT] {oreName} : {cyclesPerMin,5:F1}/min   (BUF: {m.OutputCount,2}/{FactoryMachine.MaxBuffer})");
        }
        else if (m.Kind == MachineKind.WaterPump)
        {
            string fOut = ItemCatalog.GetDisplayName(m.FluidOutput).ToUpperInvariant();
            sb.AppendLine($"[OUT] {fOut} : {60.0f * m.ClockScale,5:F0} mÂ³/min   (+14m LIFT)");
        }
        else if (m.SupportsRecipeSelection && m.GetActiveRecipe() is RecipeDef rec)
        {
            sb.AppendLine("[IN]  MATERIAL BALANCE (HAVE / NEED / DELTA):");
            for (int i = 0; i < rec.Inputs.Length; i++)
            {
                RecipeIngredient ing = rec.Inputs[i];
                string iName = ItemCatalog.GetDisplayName(ing.Item).ToUpperInvariant();
                if (m.Kind == MachineKind.ManualBloomery && ing.Item == ItemId.Coal)
                {
                    int delta = m.FuelCount - 1;
                    string dStr = delta >= 0 ? $"+{delta}" : $"{delta}";
                    sb.AppendLine($"  â€¢ {iName,-14} IN:{m.FuelCount,2}  NEED: 1  Î”:{dStr,3}  ({cyclesPerMin:F1}/m)");
                }
                else if (ItemCatalog.IsFluid(ing.Item))
                {
                    int havePct = m.FluidInputItem == ing.Item ? Mathf.RoundToInt(m.FluidInputLevel * 100.0f) : 0;
                    int needPct = Mathf.RoundToInt(12.0f * m.OverclockInputMultiplier);
                    int delta = havePct - needPct;
                    string dStr = delta >= 0 ? $"+{delta}%" : $"{delta}%";
                    sb.AppendLine($"  â€¢ {iName,-14} IN:{havePct,2}% NEED:{needPct,2}% Î”:{dStr,4}");
                }
                else
                {
                    int have = m.GetInputBufferCount(ing.Item);
                    int need = m.GetScaledIngredientCount(ing.Count);
                    int delta = have - need;
                    string dStr = delta >= 0 ? $"+{delta}" : $"{delta}";
                    sb.AppendLine($"  â€¢ {iName,-14} IN:{have,2}  NEED:{need,2}  Î”:{dStr,3}  ({need * cyclesPerMin:F1}/m)");
                }
            }
            string outStr = m.OutputCount > 0 ? $"{m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem).ToUpperInvariant()}" : "EMPTY";
            string outRate = rec.Outputs.Length > 0 ? $"{rec.Outputs[0].Count * cyclesPerMin:F1}/m" : "";
            sb.AppendLine($"[OUT] {outStr}  ({outRate})");
            if (m.Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor)
            {
                sb.AppendLine($"[SLAG] {m.SlagCount,2}/6  (SIDE BELT OUT OR [F] CLEAR)");
            }
        }
        else
        {
            string outStr = m.OutputCount > 0 ? $"{m.OutputCount}x {ItemCatalog.GetDisplayName(m.OutputItem).ToUpperInvariant()}" : "EMPTY";
            sb.AppendLine($"[OUT] {outStr}   |   FUEL: {m.FuelCount,2} COAL");
        }

        string pwrStr = m.PowerGenerationMw > 0.0f
            ? $"+{m.PowerGenerationMw:F0} MW"
            : m.PowerDrawMw > 0.0f
                ? $"{(m.IsPowered ? "ENERGIZED" : "NO POWER")} ({m.EffectivePowerDrawMw:F1} MW)"
                : "STEAM / MECHANICAL";
        sb.Append($"POWER : {pwrStr}");

        if (sim != null && m.Kind is MachineKind.SteamTurbine or MachineKind.PowerPylon or MachineKind.LaserRelay)
        {
            PowerNetwork pwr = sim.World.Power;
            float loadPct = pwr.TotalGeneratedMw > 0.01f ? (pwr.TotalDemandMw / pwr.TotalGeneratedMw) * 100.0f : (pwr.TotalDemandMw > 0.01f ? 999.0f : 0.0f);
            string gridState = pwr.SatisfactionRatio >= 0.99f ? "STABLE" : (pwr.SatisfactionRatio > 0.25f ? "STRAINED" : "BROWNOUT");
            sb.Append($"\nGRID  : GEN {pwr.TotalGeneratedMw:F0} MW  |  DEMAND {pwr.TotalDemandMw:F1} MW  |  LOAD {Mathf.Min(loadPct, 999f):F0}% ({gridState})");
        }
        _detailsLabel.Text = sb.ToString();

        int playerCoal = _player?.GetItemCount(ItemId.Coal) ?? 0;

        _pumpBtn.Visible = m.Kind == MachineKind.WaterPump;
        _pumpBtn.Disabled = m.FluidOutput == ItemId.None;

        _coalBtn.Visible = m.Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery;
        _coalBtn.Text = $"STOKE COAL (HAVE {playerCoal})";
        _coalBtn.Disabled = playerCoal <= 0;

        _loadInputBtn.Visible = m.SupportsRecipeSelection;
        _loadInputBtn.Disabled = !CanLoadAnyIngredientFromPlayer(m);

        _slagBtn.Visible = m.Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor && m.SlagCount > 0;
        _collectBtn.Visible = m.OutputCount > 0;
        _valveToggleBtn.Visible = m.Kind == MachineKind.PipeValve;
        if (m.Kind == MachineKind.PipeValve)
        {
            _valveToggleBtn.Text = m.ValveOpen ? "CLOSE VALVE" : "OPEN VALVE";
        }
    }

    /*
     * Returns true if PlayerController holds at least one solid ingredient required by the machine's
     * active recipe.
     */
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

    /*
     * Transfers up to 4 units of each solid recipe ingredient from PlayerController into _machine's
     * input buffers.
     */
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

    /*
     * Builds the modal backdrop, centered CutCornerPanel, header/status plate, recipe & clock wells,
     * progress and fluid AnalogBarGauges, telemetry readout well, and manual interaction buttons.
     */
    private void BuildUi()
    {
        _root = new Control { Name = "MachineInspectorRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.62f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var outerPlate = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 22,
            PaddingV = 18,
            CustomMinimumSize = new Vector2(540, 0)
        };
        center.AddChild(outerPlate);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        outerPlate.AddContent(vb);

        var headerRow = new HBoxContainer();
        _titleLabel = IndustrialTheme.CreateHeaderLabel("MACHINE", 19, IndustrialTheme.SteelText);
        _titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headerRow.AddChild(_titleLabel);

        _statusTagPlate = new CutCornerPanel
        {
            Chamfer = 5.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.MutedText,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 3
        };
        _stateLabel = IndustrialTheme.CreateHeaderLabel("IDLE", 13, IndustrialTheme.MutedText);
        _statusTagPlate.AddContent(_stateLabel);
        headerRow.AddChild(_statusTagPlate);
        vb.AddChild(headerRow);

        _noteLabel = IndustrialTheme.CreateMonoLabel("", 12, IndustrialTheme.Brass);
        vb.AddChild(_noteLabel);
        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        _recipeWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 7,
            Visible = false
        };
        var recipeRow = new HBoxContainer();
        recipeRow.AddThemeConstantOverride("separation", 10);
        recipeRow.AddChild(IndustrialTheme.CreateHeaderLabel("RECIPE", 12, IndustrialTheme.MutedText));
        _recipeSelect = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        IndustrialTheme.StyleIndustrialButton(_recipeSelect);
        _recipeSelect.ItemSelected += idx =>
        {
            int i = (int)idx;
            if (_machine != null && i >= 0 && i < _availableRecipes.Count)
            {
                _machine.SetRecipe(_availableRecipes[i].Id);
            }
        };
        recipeRow.AddChild(_recipeSelect);
        _recipeWell.AddContent(recipeRow);
        vb.AddChild(_recipeWell);

        _clockWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 10,
            PaddingV = 7,
            Visible = false
        };
        var clockCol = new VBoxContainer();
        clockCol.AddThemeConstantOverride("separation", 6);
        _clockInfoLabel = IndustrialTheme.CreateMonoLabel("CLOCK: 100%   IN COST: 1.00x", 12, IndustrialTheme.Brass);
        clockCol.AddChild(_clockInfoLabel);

        var clockBtns = new HBoxContainer();
        clockBtns.AddThemeConstantOverride("separation", 6);
        void AddClockBtn(string txt, float deltaOrReset, bool isReset = false)
        {
            var b = CreateActionBtn(txt, isReset ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);
            b.CustomMinimumSize = new Vector2(0, 26);
            b.Pressed += () =>
            {
                if (_machine == null) return;
                _machine.SetClockScale(isReset ? 1.0f : _machine.ClockScale + deltaOrReset);
                Craftory.Audio.IndustrialAudioManager.PlayUiClick();
            };
            clockBtns.AddChild(b);
        }
        AddClockBtn("-25%", -0.25f);
        AddClockBtn("-5%", -0.05f);
        AddClockBtn("100%", 1.0f, isReset: true);
        AddClockBtn("+5%", 0.05f);
        AddClockBtn("+25%", 0.25f);
        clockCol.AddChild(clockBtns);
        _clockWell.AddContent(clockCol);
        vb.AddChild(_clockWell);

        var gaugeWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 10
        };
        var gaugeCol = new VBoxContainer();
        gaugeCol.AddThemeConstantOverride("separation", 8);
        gaugeWell.AddContent(gaugeCol);

        _progressBlock = new VBoxContainer();
        var progHdr = new HBoxContainer();
        _progressCaption = IndustrialTheme.CreateHeaderLabel("CYCLE PROGRESS", 12, IndustrialTheme.MutedText);
        _progressCaption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _progressPctLabel = IndustrialTheme.CreateMonoLabel("  0%", 12, IndustrialTheme.SteelText);
        progHdr.AddChild(_progressCaption);
        progHdr.AddChild(_progressPctLabel);
        _progressGauge = new AnalogBarGauge { CustomMinimumSize = new Vector2(0, 16), Segments = 12 };
        _progressBlock.AddChild(progHdr);
        _progressBlock.AddChild(_progressGauge);
        gaugeCol.AddChild(_progressBlock);

        var fluidHdr = new HBoxContainer();
        _fluidCaption = IndustrialTheme.CreateHeaderLabel("FLUID INPUT", 12, IndustrialTheme.MutedText);
        _fluidCaption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _fluidPctLabel = IndustrialTheme.CreateMonoLabel("  0%", 12, IndustrialTheme.SignalFluid);
        fluidHdr.AddChild(_fluidCaption);
        fluidHdr.AddChild(_fluidPctLabel);
        _fluidGauge = new AnalogBarGauge { CustomMinimumSize = new Vector2(0, 16), Segments = 12 };
        gaugeCol.AddChild(fluidHdr);
        gaugeCol.AddChild(_fluidGauge);
        vb.AddChild(gaugeWell);

        var dataWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 9
        };
        _detailsLabel = IndustrialTheme.CreateMonoLabel("", 12, IndustrialTheme.SteelText);
        _detailsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        dataWell.AddContent(_detailsLabel);
        vb.AddChild(dataWell);

        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        vb.AddChild(actions);

        _pumpBtn = CreateActionBtn("MANUAL PUMP (+WATER)", IndustrialTheme.SignalFluid);
        _pumpBtn.Pressed += () => _machine?.TriggerManualPump();
        actions.AddChild(_pumpBtn);

        _coalBtn = CreateActionBtn("STOKE COAL", IndustrialTheme.SignalSolid);
        _coalBtn.Pressed += () =>
        {
            if (_machine == null || _player == null) return;
            int take = Mathf.Min(4, _player.GetItemCount(ItemId.Coal));
            if (take > 0 && _player.TryConsumeItem(ItemId.Coal, take)) _machine.AddFuel(take);
        };
        actions.AddChild(_coalBtn);

        _loadInputBtn = CreateActionBtn("LOAD INPUTS", IndustrialTheme.Brass);
        _loadInputBtn.Pressed += LoadIngredientsFromPlayer;
        actions.AddChild(_loadInputBtn);

        _slagBtn = CreateActionBtn("CLEAR SLAG", IndustrialTheme.SignalWarn);
        _slagBtn.Pressed += () => _machine?.ClearSlag();
        actions.AddChild(_slagBtn);

        _collectBtn = CreateActionBtn("COLLECT OUTPUT", IndustrialTheme.SignalOk);
        _collectBtn.Pressed += () =>
        {
            if (_machine == null || _player == null) return;
            int taken = _machine.CollectAllOutputs(out ItemId item);
            if (taken > 0) _player.AddItem(item, taken);
        };
        actions.AddChild(_collectBtn);

        _valveToggleBtn = CreateActionBtn("CLOSE VALVE", IndustrialTheme.SignalFluid);
        _valveToggleBtn.Pressed += () =>
        {
            if (_machine == null) return;
            _machine.ValveOpen = !_machine.ValveOpen;
            Craftory.Audio.IndustrialAudioManager.PlayUiClick();
        };
        actions.AddChild(_valveToggleBtn);

        _flushPipeBtn = CreateActionBtn("FLUSH PIPE", IndustrialTheme.SignalWarn);
        _flushPipeBtn.Visible = false;
        _flushPipeBtn.Pressed += () => _pipe?.Flush();
        actions.AddChild(_flushPipeBtn);

        var closeBtn = CreateActionBtn("CLOSE [F / ESC]", IndustrialTheme.AgedBrass);
        closeBtn.Pressed += () => SetOpen(false);
        vb.AddChild(closeBtn);
    }

    /*
     * Creates an industrial-styled expanding action button with the specified accent color.
     */
    private static Button CreateActionBtn(string text, Color accent)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 34),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        IndustrialTheme.StyleIndustrialButton(btn, accent);
        return btn;
    }

    /*
     * Returns the uppercase HUD/inspector display title for a given MachineKind.
     */
    public static string FormatMachineTitle(MachineKind kind) => kind switch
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
