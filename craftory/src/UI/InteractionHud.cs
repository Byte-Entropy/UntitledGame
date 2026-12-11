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

        if (_player?.HoveredDeposit != null && _crosshair.Visible)
        {
            MineralDeposit d = _player.HoveredDeposit;
            string name = MineralDeposit.GetDisplayName(d.Ore);
            _promptLabel.Text = d.Remaining > 0
                ? $"[LMB] Mine {name} ({d.Remaining} left)"
                : $"{name} (Depleted)";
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
}
