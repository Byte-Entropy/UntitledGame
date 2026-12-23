using Craftory.Interaction;
using Godot;

namespace Craftory.UI;

/*
 * TitleMenu
 * Standalone title screen Control hosting the main launch menu (Continue, New Campaign,
 * New Sandbox), system settings sub-panel, and credits/licenses sub-panel.
 */
public partial class TitleMenu : Control
{
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _settingsPanel = null!;
    private VBoxContainer _creditsPanel = null!;
    private Button _continueBtn = null!;
    private Label _volLabel = null!;

    /*
     * Resets UiMenuStack and pause state, exposes the cursor, applies saved GameSettings,
     * builds the panel hierarchy, and displays the main menu.
     */
    public override void _Ready()
    {
        UiMenuStack.Clear();
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GameSettings.ApplyAll(GetTree());
        BuildUi();
        ShowMain();
    }

    /*
     * Switches to the main menu panel and enables/disables Continue based on save-file presence.
     */
    private void ShowMain()
    {
        _mainPanel.Visible = true;
        _settingsPanel.Visible = false;
        _creditsPanel.Visible = false;
        _continueBtn.Disabled = !SaveManager.HasSaveFile();
    }

    /*
     * Switches the visible sub-panel to system settings.
     */
    private void ShowSettings()
    {
        _mainPanel.Visible = false;
        _settingsPanel.Visible = true;
        _creditsPanel.Visible = false;
    }

    /*
     * Switches the visible sub-panel to credits and third-party asset licenses.
     */
    private void ShowCredits()
    {
        _mainPanel.Visible = false;
        _settingsPanel.Visible = false;
        _creditsPanel.Visible = true;
    }

    /*
     * Configures SaveManager startup flags (load existing vs. new campaign/sandbox) and transitions
     * to Main.tscn.
     */
    private void LaunchGame(bool loadExisting, bool? sandboxMode = null)
    {
        SaveManager.PendingLoadOnStart = loadExisting;
        SaveManager.PendingSandboxMode = sandboxMode;
        GetTree().ChangeSceneToFile("res://scenes/Main.tscn");
    }

    /*
     * Builds the full-screen gunmetal backdrop, centered CutCornerPanel frame, and all three sub-panels.
     */
    private void BuildUi()
    {
        var bg = new ColorRect { Color = IndustrialTheme.GunmetalDark };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var accentBand = new ColorRect { Color = new Color(IndustrialTheme.GunmetalBase, 0.72f) };
        accentBand.SetAnchorsPreset(LayoutPreset.TopWide);
        accentBand.OffsetBottom = 180;
        AddChild(accentBand);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new CutCornerPanel
        {
            Chamfer = 14.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 30,
            PaddingV = 26,
            CustomMinimumSize = new Vector2(460, 0)
        };
        center.AddChild(panel);

        var stack = new VBoxContainer();
        panel.AddContent(stack);

        BuildMainPanel(stack);
        BuildSettingsPanel(stack);
        BuildCreditsPanel(stack);
    }

    /*
     * Builds the primary title screen buttons (Continue, New Campaign, New Sandbox, Settings,
     * Credits, Quit) inside the main VBoxContainer.
     */
    private void BuildMainPanel(VBoxContainer parent)
    {
        _mainPanel = new VBoxContainer();
        _mainPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_mainPanel);

        var title = IndustrialTheme.CreateHeaderLabel("CRAFTORY", 34, IndustrialTheme.Brass);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _mainPanel.AddChild(title);

        var subtitle = IndustrialTheme.CreateMonoLabel("INDUSTRIAL CHEMISTRY & SPLINE AUTOMATION", 11, IndustrialTheme.MutedText);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        _mainPanel.AddChild(subtitle);

        _mainPanel.AddChild(IndustrialTheme.CreateBrassRule(1.5f));

        _continueBtn = new Button { Text = "CONTINUE", CustomMinimumSize = new Vector2(0, 42) };
        IndustrialTheme.StyleIndustrialButton(_continueBtn, IndustrialTheme.SignalOk);
        _continueBtn.Pressed += () => LaunchGame(loadExisting: true);
        _mainPanel.AddChild(_continueBtn);

        var campaignBtn = new Button { Text = "NEW CAMPAIGN (ERA 0)", CustomMinimumSize = new Vector2(0, 42) };
        IndustrialTheme.StyleIndustrialButton(campaignBtn, IndustrialTheme.Brass);
        campaignBtn.Pressed += () => LaunchGame(loadExisting: false, sandboxMode: false);
        _mainPanel.AddChild(campaignBtn);

        var sandboxBtn = new Button { Text = "NEW SANDBOX (ALL UNLOCKED)", CustomMinimumSize = new Vector2(0, 38) };
        IndustrialTheme.StyleIndustrialButton(sandboxBtn, IndustrialTheme.SignalFluid);
        sandboxBtn.Pressed += () => LaunchGame(loadExisting: false, sandboxMode: true);
        _mainPanel.AddChild(sandboxBtn);

        var settingsBtn = new Button { Text = "SETTINGS", CustomMinimumSize = new Vector2(0, 38) };
        IndustrialTheme.StyleIndustrialButton(settingsBtn);
        settingsBtn.Pressed += ShowSettings;
        _mainPanel.AddChild(settingsBtn);

        var creditsBtn = new Button { Text = "CREDITS & LICENSES", CustomMinimumSize = new Vector2(0, 36) };
        IndustrialTheme.StyleIndustrialButton(creditsBtn, IndustrialTheme.AgedBrass);
        creditsBtn.Pressed += ShowCredits;
        _mainPanel.AddChild(creditsBtn);

        var quitBtn = new Button { Text = "QUIT", CustomMinimumSize = new Vector2(0, 38) };
        IndustrialTheme.StyleIndustrialButton(quitBtn, IndustrialTheme.SignalWarn);
        quitBtn.Pressed += () => GetTree().Quit();
        _mainPanel.AddChild(quitBtn);
    }

    /*
     * Builds the audio, antialiasing, visual shader, and build-wheel settings controls, binding
     * each widget directly to AudioServer or GameSettings.
     */
    private void BuildSettingsPanel(VBoxContainer parent)
    {
        _settingsPanel = new VBoxContainer { Visible = false };
        _settingsPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_settingsPanel);

        var hdr = IndustrialTheme.CreateHeaderLabel("SYSTEM SETTINGS", 18, IndustrialTheme.Brass);
        hdr.HorizontalAlignment = HorizontalAlignment.Center;
        _settingsPanel.AddChild(hdr);
        _settingsPanel.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        float curVol = Mathf.Clamp(Mathf.DbToLinear(AudioServer.GetBusVolumeDb(0)), 0.0f, 1.0f);
        _volLabel = IndustrialTheme.CreateMonoLabel($"MASTER VOLUME: {Mathf.RoundToInt(curVol * 100)}%", 12, IndustrialTheme.SteelText);
        _settingsPanel.AddChild(_volLabel);

        var volSlider = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.02, Value = curVol };
        volSlider.ValueChanged += v =>
        {
            float lin = (float)v;
            _volLabel.Text = $"MASTER VOLUME: {Mathf.RoundToInt(lin * 100)}%";
            AudioServer.SetBusVolumeDb(0, lin <= 0.001f ? -80.0f : Mathf.LinearToDb(lin));
        };
        _settingsPanel.AddChild(volSlider);

        var aaRow = new HBoxContainer();
        Label aaLbl = IndustrialTheme.CreateHeaderLabel("ANTIALIASING", 13, IndustrialTheme.SteelText);
        aaLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        aaRow.AddChild(aaLbl);
        var aaSelect = new OptionButton { CustomMinimumSize = new Vector2(145, 30) };
        IndustrialTheme.StyleIndustrialButton(aaSelect);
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

        var wheelCheck = new CheckBox { Text = "Toggle Build Wheel (off = Hold E)", ButtonPressed = GameSettings.BuildWheelToggleMode };
        wheelCheck.Toggled += on => { GameSettings.BuildWheelToggleMode = on; };
        _settingsPanel.AddChild(wheelCheck);

        var backBtn = new Button { Text = "BACK", CustomMinimumSize = new Vector2(0, 36) };
        IndustrialTheme.StyleIndustrialButton(backBtn);
        backBtn.Pressed += ShowMain;
        _settingsPanel.AddChild(backBtn);
    }

    /*
     * Builds the credits and third-party license attribution sub-panel.
     */
    private void BuildCreditsPanel(VBoxContainer parent)
    {
        _creditsPanel = new VBoxContainer { Visible = false };
        _creditsPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_creditsPanel);

        var hdr = IndustrialTheme.CreateHeaderLabel("CREDITS & THIRD-PARTY ASSETS", 18, IndustrialTheme.Brass);
        hdr.HorizontalAlignment = HorizontalAlignment.Center;
        _creditsPanel.AddChild(hdr);
        _creditsPanel.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        Label body = IndustrialTheme.CreateMonoLabel(
            "ENGINE:\n  Godot Engine 4 (.NET / C#)\n\n" +
            "EXTERNAL ASSET PACKS (COMMERCIAL / CC0):\n" +
            "  • Ovani Sound — Sound FX Starter Pack Vol. 1\n" +
            "  • EmacE Art — Stylized Water Shader\n" +
            "  • Quaternius — Ultimate Animated Animal Pack (CC0)",
            12,
            IndustrialTheme.SteelText);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _creditsPanel.AddChild(body);

        var backBtn = new Button { Text = "BACK", CustomMinimumSize = new Vector2(0, 36) };
        IndustrialTheme.StyleIndustrialButton(backBtn);
        backBtn.Pressed += ShowMain;
        _creditsPanel.AddChild(backBtn);
    }
}
