using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class InteractionHud : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }

    private PlayerController? _player;
    private ColorRect _crosshair = null!;
    private Label _promptLabel = null!;
    private Label _toastLabel = null!;
    private ProgressBar _healthBar = null!;
    private ProgressBar _staminaBar = null!;
    private float _toastTimer;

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
        }

        if (_player?.HoveredDeposit != null && _crosshair.Visible)
        {
            MineralDeposit d = _player.HoveredDeposit;
            string name = MineralDeposit.GetDisplayName(d.Ore);
            _promptLabel.Text = $"[LMB] Mine {name}";
            _promptLabel.Visible = true;
        }
        else
        {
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
        _toastLabel.Text = $"+{gained} {MineralDeposit.GetDisplayName(ore)}  (Total: {total})";
        _toastLabel.Visible = true;
        _toastLabel.Modulate = Colors.White;
        _toastTimer = 2.2f;
    }

    private void BuildUi()
    {
        var root = new Control { Name = "HudRoot" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(root);

        BuildVitalsBars(root);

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

        _promptLabel = new Label
        {
            Name = "PromptLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _promptLabel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _promptLabel.OffsetTop = -92;
        _promptLabel.OffsetBottom = -62;
        _promptLabel.OffsetLeft = -240;
        _promptLabel.OffsetRight = 240;
        _promptLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.96f, 0.88f));
        root.AddChild(_promptLabel);

        _toastLabel = new Label
        {
            Name = "ToastLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _toastLabel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _toastLabel.OffsetTop = -126;
        _toastLabel.OffsetBottom = -96;
        _toastLabel.OffsetLeft = -260;
        _toastLabel.OffsetRight = 260;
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
