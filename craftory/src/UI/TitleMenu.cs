using Craftory.Interaction;
using Godot;

namespace Craftory.UI;

public partial class TitleMenu : Control
{
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _settingsPanel = null!;
    private Button _continueBtn = null!;
    private Label _volLabel = null!;

    public override void _Ready()
    {
        UiMenuStack.Clear();
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GameSettings.ApplyAll(GetTree());
        BuildUi();
        ShowMain();
    }

    private void ShowMain()
    {
        _mainPanel.Visible = true;
        _settingsPanel.Visible = false;
        _continueBtn.Disabled = !SaveManager.HasSaveFile();
    }

    private void ShowSettings()
    {
        _mainPanel.Visible = false;
        _settingsPanel.Visible = true;
    }

    private void LaunchGame(bool loadExisting)
    {
        SaveManager.PendingLoadOnStart = loadExisting;
        GetTree().ChangeSceneToFile("res://scenes/Main.tscn");
    }

    private void BuildUi()
    {
        var bg = new ColorRect { Color = new Color(0.06f, 0.08f, 0.08f, 1.0f) };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var accentBand = new ColorRect { Color = new Color(0.11f, 0.16f, 0.14f, 0.55f) };
        accentBand.SetAnchorsPreset(LayoutPreset.TopWide);
        accentBand.OffsetBottom = 180;
        AddChild(accentBand);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(440, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.12f, 0.12f, 0.98f),
            BorderColor = new Color(0.38f, 0.52f, 0.44f, 1.0f),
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

        var stack = new VBoxContainer();
        panel.AddChild(stack);

        BuildMainPanel(stack);
        BuildSettingsPanel(stack);
    }

    private void BuildMainPanel(VBoxContainer parent)
    {
        _mainPanel = new VBoxContainer();
        _mainPanel.AddThemeConstantOverride("separation", 12);
        parent.AddChild(_mainPanel);

        var title = new Label
        {
            Text = "CRAFTORY",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.82f));
        _mainPanel.AddChild(title);

        var subtitle = new Label
        {
            Text = "Industrial Chemistry & Spline Automation",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeColorOverride("font_color", new Color(0.64f, 0.74f, 0.70f));
        _mainPanel.AddChild(subtitle);

        _mainPanel.AddChild(new HSeparator());

        _continueBtn = new Button { Text = "Continue", CustomMinimumSize = new Vector2(0, 42) };
        _continueBtn.Pressed += () => LaunchGame(loadExisting: true);
        _mainPanel.AddChild(_continueBtn);

        var newBtn = new Button { Text = "New Game", CustomMinimumSize = new Vector2(0, 42) };
        newBtn.Pressed += () => LaunchGame(loadExisting: false);
        _mainPanel.AddChild(newBtn);

        var settingsBtn = new Button { Text = "Settings", CustomMinimumSize = new Vector2(0, 38) };
        settingsBtn.Pressed += ShowSettings;
        _mainPanel.AddChild(settingsBtn);

        var quitBtn = new Button { Text = "Quit", CustomMinimumSize = new Vector2(0, 38) };
        quitBtn.Pressed += () => GetTree().Quit();
        _mainPanel.AddChild(quitBtn);
    }

    private void BuildSettingsPanel(VBoxContainer parent)
    {
        _settingsPanel = new VBoxContainer { Visible = false };
        _settingsPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_settingsPanel);

        var hdr = new Label { Text = "SETTINGS", HorizontalAlignment = HorizontalAlignment.Center };
        hdr.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.82f));
        _settingsPanel.AddChild(hdr);

        float curVol = Mathf.Clamp(Mathf.DbToLinear(AudioServer.GetBusVolumeDb(0)), 0.0f, 1.0f);
        _volLabel = new Label { Text = $"Master Volume: {Mathf.RoundToInt(curVol * 100)}%" };
        _settingsPanel.AddChild(_volLabel);

        var volSlider = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.02, Value = curVol };
        volSlider.ValueChanged += v =>
        {
            float lin = (float)v;
            _volLabel.Text = $"Master Volume: {Mathf.RoundToInt(lin * 100)}%";
            AudioServer.SetBusVolumeDb(0, lin <= 0.001f ? -80.0f : Mathf.LinearToDb(lin));
        };
        _settingsPanel.AddChild(volSlider);

        var aaRow = new HBoxContainer();
        aaRow.AddChild(new Label { Text = "Antialiasing", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var aaSelect = new OptionButton { CustomMinimumSize = new Vector2(145, 30) };
        aaSelect.AddItem("Off", (int)AntiAliasingMode.Off);
        aaSelect.AddItem("MSAA 2x", (int)AntiAliasingMode.Msaa2x);
        aaSelect.AddItem("MSAA 4x", (int)AntiAliasingMode.Msaa4x);
        aaSelect.AddItem("FXAA", (int)AntiAliasingMode.Fxaa);
        aaSelect.Selected = (int)GameSettings.AntiAliasing;
        aaSelect.ItemSelected += idx =>
        {
            GameSettings.AntiAliasing = (AntiAliasingMode)idx;
            GameSettings.ApplyAll(GetTree());
        };
        aaRow.AddChild(aaSelect);
        _settingsPanel.AddChild(aaRow);

        var pixelCheck = new CheckBox { Text = "Pixelated Retro Shader", ButtonPressed = GameSettings.PixelatedShaderEnabled };
        pixelCheck.Toggled += on => { GameSettings.PixelatedShaderEnabled = on; GameSettings.ApplyAll(GetTree()); };
        _settingsPanel.AddChild(pixelCheck);

        var blurCheck = new CheckBox { Text = "Distance Atmospheric Blur", ButtonPressed = GameSettings.DistanceBlurEnabled };
        blurCheck.Toggled += on => { GameSettings.DistanceBlurEnabled = on; GameSettings.ApplyAll(GetTree()); };
        _settingsPanel.AddChild(blurCheck);

        var xrayCheck = new CheckBox { Text = "Fluid Look-Through Cutaway", ButtonPressed = GameSettings.FluidXRayEnabled };
        xrayCheck.Toggled += on => { GameSettings.FluidXRayEnabled = on; GameSettings.ApplyAll(GetTree()); };
        _settingsPanel.AddChild(xrayCheck);

        var wheelCheck = new CheckBox { Text = "Toggle Build Wheel (off = Hold Q)", ButtonPressed = GameSettings.BuildWheelToggleMode };
        wheelCheck.Toggled += on => { GameSettings.BuildWheelToggleMode = on; };
        _settingsPanel.AddChild(wheelCheck);

        var backBtn = new Button { Text = "Back", CustomMinimumSize = new Vector2(0, 36) };
        backBtn.Pressed += ShowMain;
        _settingsPanel.AddChild(backBtn);
    }
}
