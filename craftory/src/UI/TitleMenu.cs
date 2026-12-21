using Craftory.Interaction;
using Godot;

namespace Craftory.UI;

public partial class TitleMenu : CanvasLayer
{
    [Export] public NodePath? SaveManagerPath { get; set; }
    [Export] public NodePath? PauseMenuPath { get; set; }

    private SaveManager? _saveManager;
    private PauseMenu? _pauseMenu;
    private Control _root = null!;
    private Button _continueBtn = null!;
    private bool _isOpen = true;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Layer = 15;

        if (SaveManagerPath != null && !SaveManagerPath.IsEmpty)
            _saveManager = GetNodeOrNull<SaveManager>(SaveManagerPath);
        if (PauseMenuPath != null && !PauseMenuPath.IsEmpty)
            _pauseMenu = GetNodeOrNull<PauseMenu>(PauseMenuPath);

        BuildUi();
        ShowTitle();
    }

    public void ShowTitle()
    {
        _isOpen = true;
        _root.Visible = true;
        _continueBtn.Disabled = !SaveManager.HasSaveFile();
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void CloseAndPlay()
    {
        _isOpen = false;
        _root.Visible = false;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void BuildUi()
    {
        _root = new Control { Name = "TitleRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.04f, 0.06f, 0.06f, 0.72f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(400, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.11f, 0.96f),
            BorderColor = new Color(0.38f, 0.50f, 0.44f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12,
            AntiAliasing = true,
            ContentMarginTop = 28,
            ContentMarginBottom = 28,
            ContentMarginLeft = 28,
            ContentMarginRight = 28
        });
        center.AddChild(panel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 12);
        panel.AddChild(vb);

        var title = new Label
        {
            Text = "CRAFTORY",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.82f));
        vb.AddChild(title);

        var subtitle = new Label
        {
            Text = "Industrial Chemistry & Spline Automation",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeColorOverride("font_color", new Color(0.64f, 0.74f, 0.70f));
        vb.AddChild(subtitle);

        vb.AddChild(new HSeparator());

        _continueBtn = new Button { Text = "Continue", CustomMinimumSize = new Vector2(0, 40) };
        _continueBtn.Pressed += () =>
        {
            if (_saveManager != null && _saveManager.LoadGame())
            {
                CloseAndPlay();
            }
        };
        vb.AddChild(_continueBtn);

        var newBtn = new Button { Text = "New Game", CustomMinimumSize = new Vector2(0, 40) };
        newBtn.Pressed += () =>
        {
            _saveManager?.StartNewGame();
            CloseAndPlay();
        };
        vb.AddChild(newBtn);

        var settingsBtn = new Button { Text = "Settings", CustomMinimumSize = new Vector2(0, 38) };
        settingsBtn.Pressed += () =>
        {
            _root.Visible = false;
            _pauseMenu?.OpenSettingsFromTitle(() => ShowTitle());
        };
        vb.AddChild(settingsBtn);

        var quitBtn = new Button { Text = "Quit", CustomMinimumSize = new Vector2(0, 38) };
        quitBtn.Pressed += () => GetTree().Quit();
        vb.AddChild(quitBtn);
    }
}
