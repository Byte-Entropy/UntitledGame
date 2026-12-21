using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class ProgressionHubMenu : CanvasLayer
{
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }

    private SimulationRunner? _simRunner;
    private PlayerController? _player;

    private Control _root = null!;
    private Label _eraLabel = null!;
    private Label _nextTitleLabel = null!;
    private VBoxContainer _reqList = null!;
    private Label _rewardLabel = null!;
    private Button _submitBtn = null!;
    private CheckBox _sandboxCheck = null!;
    private bool _isOpen;

    private static readonly (int targetEra, string title, string reward, (ItemId item, int count)[] reqs)[] Milestones =
    {
        (1, "Era 1 — Primitive Electrical", "Unlocks: Smelter, Steam Turbine, Power Pylons, Electric Miner, Wall-Run & Grapple",
            new[] { (ItemId.SpongeTitanium, 20), (ItemId.SiliconWafer, 10) }),
        (2, "Era 2 — Chlor-Alkali & Kroll", "Unlocks: Chemical Reactor, Brine Electrolysis, Pure Titanium, Titanium Mag-Boots",
            new[] { (ItemId.ThroughHolePcb, 15), (ItemId.BrassIngot, 20) }),
        (3, "Era 3 — SMD & Photonic Power", "Unlocks: Laser Optic Miner, Optical Laser Relays (250m), SMD PCB, Prism Suit",
            new[] { (ItemId.TitaniumIngot, 25), (ItemId.FiberglassBoard, 15) }),
        (4, "Era 4 — Spatial Logistics", "Unlocks: Spatial Portal Gates (50 MW) & Personal Rift Gun",
            new[] { (ItemId.SmdPcb, 10), (ItemId.LiCoCell, 10) })
    };

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<PlayerController>(PlayerPath);

        BuildUi();
        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.M)
        {
            if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;
            SetOpen(!_isOpen);
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (open)
        {
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
            RefreshView();
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void RefreshView()
    {
        if (_simRunner == null || _player == null) return;
        ProgressionState prog = _simRunner.World.Progression;

        _eraLabel.Text = $"CURRENT ERA: ERA {prog.CurrentEra}";
        _sandboxCheck.SetPressedNoSignal(prog.SandboxUnlockAll);

        foreach (Node child in _reqList.GetChildren()) child.QueueFree();

        if (prog.CurrentEra >= 4)
        {
            _nextTitleLabel.Text = "ALL ERAS COMPLETED!";
            _rewardLabel.Text = "Spatial & Photonic Endgame Achieved.";
            _submitBtn.Visible = false;
            return;
        }

        var ms = Milestones[prog.CurrentEra];
        _nextTitleLabel.Text = $"NEXT MILESTONE: {ms.title}";
        _rewardLabel.Text = ms.reward;
        _submitBtn.Visible = true;

        bool canSubmit = true;
        for (int i = 0; i < ms.reqs.Length; i++)
        {
            var (item, need) = ms.reqs[i];
            int have = _player.GetItemCount(item);
            if (have < need) canSubmit = false;

            var row = new Label
            {
                Text = $"• {ItemCatalog.GetDisplayName(item)}: {have} / {need}"
            };
            row.AddThemeColorOverride("font_color", have >= need
                ? new Color(0.46f, 0.94f, 0.58f)
                : new Color(0.92f, 0.78f, 0.62f));
            _reqList.AddChild(row);
        }

        _submitBtn.Disabled = !canSubmit;
    }

    private void OnSubmitPressed()
    {
        if (_simRunner == null || _player == null) return;
        ProgressionState prog = _simRunner.World.Progression;
        if (prog.CurrentEra >= 4) return;

        var ms = Milestones[prog.CurrentEra];
        for (int i = 0; i < ms.reqs.Length; i++)
        {
            if (_player.GetItemCount(ms.reqs[i].item) < ms.reqs[i].count) return;
        }

        for (int i = 0; i < ms.reqs.Length; i++)
        {
            _player.TryConsumeItem(ms.reqs[i].item, ms.reqs[i].count);
        }

        prog.UnlockEra(ms.targetEra);
        RefreshView();
    }

    private void BuildUi()
    {
        _root = new Control { Name = "ProgressionHubRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.62f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 24,
            PaddingV = 20,
            CustomMinimumSize = new Vector2(540, 0)
        };
        center.AddChild(panel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        panel.AddContent(vb);

        var hdr = IndustrialTheme.CreateHeaderLabel("ERA MILESTONE HUB [M]", 18, IndustrialTheme.Brass);
        hdr.HorizontalAlignment = HorizontalAlignment.Center;
        vb.AddChild(hdr);

        _eraLabel = IndustrialTheme.CreateMonoLabel("CURRENT ERA: ERA 0", 13, IndustrialTheme.SteelText);
        _eraLabel.HorizontalAlignment = HorizontalAlignment.Center;
        vb.AddChild(_eraLabel);

        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        _nextTitleLabel = IndustrialTheme.CreateHeaderLabel("", 14, IndustrialTheme.Brass);
        vb.AddChild(_nextTitleLabel);

        _reqList = new VBoxContainer();
        _reqList.AddThemeConstantOverride("separation", 4);
        vb.AddChild(_reqList);

        _rewardLabel = IndustrialTheme.CreateMonoLabel("", 11, IndustrialTheme.SignalFluid);
        _rewardLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vb.AddChild(_rewardLabel);

        _submitBtn = new Button { Text = "SUBMIT ITEMS & ADVANCE ERA", CustomMinimumSize = new Vector2(0, 38) };
        IndustrialTheme.StyleIndustrialButton(_submitBtn, IndustrialTheme.SignalOk);
        _submitBtn.Pressed += OnSubmitPressed;
        vb.AddChild(_submitBtn);

        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        _sandboxCheck = new CheckBox { Text = "Sandbox Unlock All (Disable Era Gating)" };
        _sandboxCheck.Toggled += on =>
        {
            if (_simRunner != null) _simRunner.World.Progression.SandboxUnlockAll = on;
        };
        vb.AddChild(_sandboxCheck);

        var closeBtn = new Button { Text = "CLOSE [M / ESC]", CustomMinimumSize = new Vector2(0, 34) };
        IndustrialTheme.StyleIndustrialButton(closeBtn);
        closeBtn.Pressed += () => SetOpen(false);
        vb.AddChild(closeBtn);
    }
}
