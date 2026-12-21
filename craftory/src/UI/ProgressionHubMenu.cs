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

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.M)
            {
                SetOpen(!_isOpen);
                GetViewport().SetInputAsHandled();
            }
            else if (_isOpen && key.Keycode == Key.Escape)
            {
                SetOpen(false);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        if (open) RefreshView();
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

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.11f, 0.11f, 0.96f),
            BorderColor = new Color(0.38f, 0.50f, 0.44f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            AntiAliasing = true,
            ContentMarginTop = 22,
            ContentMarginBottom = 22,
            ContentMarginLeft = 24,
            ContentMarginRight = 24
        });
        center.AddChild(panel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        panel.AddChild(vb);

        var hdr = new Label { Text = "ERA MILESTONE HUB [M]", HorizontalAlignment = HorizontalAlignment.Center };
        hdr.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.80f));
        vb.AddChild(hdr);

        _eraLabel = new Label { Text = "CURRENT ERA: ERA 0", HorizontalAlignment = HorizontalAlignment.Center };
        vb.AddChild(_eraLabel);

        vb.AddChild(new HSeparator());

        _nextTitleLabel = new Label { Text = "" };
        _nextTitleLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.86f, 0.58f));
        vb.AddChild(_nextTitleLabel);

        _reqList = new VBoxContainer();
        _reqList.AddThemeConstantOverride("separation", 4);
        vb.AddChild(_reqList);

        _rewardLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _rewardLabel.AddThemeColorOverride("font_color", new Color(0.74f, 0.86f, 0.92f));
        vb.AddChild(_rewardLabel);

        _submitBtn = new Button { Text = "Submit Items & Advance Era", CustomMinimumSize = new Vector2(0, 38) };
        _submitBtn.Pressed += OnSubmitPressed;
        vb.AddChild(_submitBtn);

        vb.AddChild(new HSeparator());

        _sandboxCheck = new CheckBox { Text = "Sandbox Unlock All (Disable Era Gating)" };
        _sandboxCheck.Toggled += on =>
        {
            if (_simRunner != null) _simRunner.World.Progression.SandboxUnlockAll = on;
        };
        vb.AddChild(_sandboxCheck);

        var closeBtn = new Button { Text = "Close [M]", CustomMinimumSize = new Vector2(0, 34) };
        closeBtn.Pressed += () => SetOpen(false);
        vb.AddChild(closeBtn);
    }
}
