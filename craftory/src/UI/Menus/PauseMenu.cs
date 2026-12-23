using System;
using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * PauseMenu
 * Modal pause overlay (Layer 10, runs while SceneTree is paused) handling [Esc] dispatch,
 * save game, audio/video/sandbox options, interactive keybind rebinding, and title return.
 */
public partial class PauseMenu : CanvasLayer
{
    [Export] public NodePath? SaveManagerPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private SaveManager? _saveManager;
    private SimulationRunner? _simRunner;
    private Action? _returnToTitleCallback;
    private Label _saveFeedbackLabel = null!;
    private CheckBox _sandboxCheck = null!;

    private Control _root = null!;
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _soundPanel = null!;
    private VBoxContainer _videoPanel = null!;
    private VBoxContainer _controlsPanel = null!;
    private Label _volumeValueLabel = null!;
    private HSlider _volumeSlider = null!;
    private CheckBox _muteCheck = null!;

    private readonly Dictionary<GameAction, Button> _bindButtons = new();
    private GameAction? _listeningAction;
    private bool _isOpen;

    /*
     * Places the pause menu on Layer 10 with Always process mode, resolves SaveManager and
     * SimulationRunner, applies saved GameSettings, builds all sub-panels, and starts closed.
     */
    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        // Layer 10 sits above all gameplay HUD and modal menus (Layers 4-9), below debug console (110).
        Layer = 10;

        if (SaveManagerPath != null && !SaveManagerPath.IsEmpty)
            _saveManager = GetNodeOrNull<SaveManager>(SaveManagerPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        GameSettings.ApplyAll(GetTree());
        BuildUi();
        SetMenuOpen(false);
    }

    /*
     * Opens directly to the Video/Options sub-panel when invoked from a title screen, invoking
     * returnToTitle when the user presses Back.
     */
    public void OpenSettingsFromTitle(Action returnToTitle)
    {
        _returnToTitleCallback = returnToTitle;
        _isOpen = true;
        _root.Visible = true;
        ShowPanel(_videoPanel);
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /*
     * Captures the next key press during keybind rebinding, or routes [Esc] to close the topmost
     * UiMenuStack menu first before toggling PauseMenu / returning to its main sub-panel.
     */
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (_listeningAction.HasValue)
            {
                if (key.Keycode != Key.Escape)
                {
                    KeybindConfig.SetKey(_listeningAction.Value, key.Keycode);
                }
                _listeningAction = null;
                RefreshBindButtons();
                GetViewport().SetInputAsHandled();
                return;
            }

            if (key.Keycode == Key.Escape)
            {
                if (!_isOpen)
                {
                    // Close any open gameplay modal (Inventory, Map, Scanner, etc.) before pausing.
                    if (UiMenuStack.TryCloseTop())
                    {
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    SetMenuOpen(true);
                }
                else if (!_mainPanel.Visible)
                {
                    ShowPanel(_mainPanel);
                }
                else
                {
                    SetMenuOpen(false);
                }

                GetViewport().SetInputAsHandled();
            }
        }
    }

    /*
     * Opens or closes the pause menu, pausing/unpausing the SceneTree and toggling cursor capture.
     */
    private void SetMenuOpen(bool open)
    {
        _isOpen = open;
        _listeningAction = null;
        _root.Visible = open;
        GetTree().Paused = open;

        if (open)
        {
            ShowPanel(_mainPanel);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    /*
     * Activates one sub-panel (Main, Sound, Video, or Controls), cancels any active keybind capture,
     * and refreshes keybind button labels when entering Controls.
     */
    private void ShowPanel(VBoxContainer panel)
    {
        _listeningAction = null;
        _mainPanel.Visible = panel == _mainPanel;
        _soundPanel.Visible = panel == _soundPanel;
        _videoPanel.Visible = panel == _videoPanel;
        _controlsPanel.Visible = panel == _controlsPanel;

        if (panel == _controlsPanel)
        {
            RefreshBindButtons();
        }
    }

    /*
     * Constructs the full-screen dimmed backdrop, centered CutCornerPanel, and all four sub-panels.
     */
    private void BuildUi()
    {
        _root = new Control { Name = "PauseRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = new Color(0.05f, 0.07f, 0.06f, 0.65f)
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer { Name = "Center" };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panelBox = new CutCornerPanel
        {
            Name = "MenuBox",
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 24,
            PaddingV = 22,
            CustomMinimumSize = new Vector2(440, 0)
        };
        center.AddChild(panelBox);

        var stack = new VBoxContainer { Name = "PanelStack" };
        panelBox.AddContent(stack);

        BuildMainPanel(stack);
        BuildSoundPanel(stack);
        BuildVideoPanel(stack);
        BuildControlsPanel(stack);
    }

    /*
     * Builds the primary pause menu panel (Resume, Save Game, Controls, Sound, Video, Return to Title, Exit).
     */
    private void BuildMainPanel(VBoxContainer parent)
    {
        _mainPanel = new VBoxContainer { Name = "MainPanel" };
        _mainPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_mainPanel);

        _mainPanel.AddChild(CreateHeader("CRAFTORY"));

        var resumeBtn = CreateButton("Resume");
        resumeBtn.Pressed += () => SetMenuOpen(false);
        _mainPanel.AddChild(resumeBtn);

        var saveBtn = CreateButton("Save Game");
        saveBtn.Pressed += () =>
        {
            bool ok = _saveManager != null && _saveManager.SaveGame();
            _saveFeedbackLabel.Text = ok ? "Saved to craftory_save.json" : "Save unavailable";
        };
        _mainPanel.AddChild(saveBtn);

        _saveFeedbackLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _saveFeedbackLabel.AddThemeColorOverride("font_color", new Color(0.56f, 0.94f, 0.64f));
        _mainPanel.AddChild(_saveFeedbackLabel);

        var controlsBtn = CreateButton("Controls");
        controlsBtn.Pressed += () => ShowPanel(_controlsPanel);
        _mainPanel.AddChild(controlsBtn);

        var soundBtn = CreateButton("Sound");
        soundBtn.Pressed += () => ShowPanel(_soundPanel);
        _mainPanel.AddChild(soundBtn);

        var videoBtn = CreateButton("Video");
        videoBtn.Pressed += () => ShowPanel(_videoPanel);
        _mainPanel.AddChild(videoBtn);

        var titleBtn = CreateButton("Return to Title");
        titleBtn.Pressed += () =>
        {
            SetMenuOpen(false);
            UiMenuStack.Clear();
            GetTree().ChangeSceneToFile("res://scenes/TitleScreen.tscn");
        };
        _mainPanel.AddChild(titleBtn);

        var exitBtn = CreateButton("Exit");
        exitBtn.Pressed += () => GetTree().Quit();
        _mainPanel.AddChild(exitBtn);
    }

    /*
     * Builds the scrollable list of rebindable GameActions from KeybindConfig.AllActions.
     */
    private void BuildControlsPanel(VBoxContainer parent)
    {
        _controlsPanel = new VBoxContainer { Name = "ControlsPanel", Visible = false };
        _controlsPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_controlsPanel);

        _controlsPanel.AddChild(CreateHeader("CONTROLS (Click to Rebind)"));

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(360, 320)
        };
        _controlsPanel.AddChild(scroll);

        var list = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(list);

        foreach (GameAction action in KeybindConfig.AllActions)
        {
            var row = new HBoxContainer();
            var label = new Label
            {
                Text = KeybindConfig.GetActionLabel(action),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };

            GameAction captured = action;
            var btn = new Button
            {
                Text = KeybindConfig.GetKeyName(captured),
                CustomMinimumSize = new Vector2(115, 30)
            };
            btn.Pressed += () => StartRebind(captured);

            _bindButtons[captured] = btn;
            row.AddChild(label);
            row.AddChild(btn);
            list.AddChild(row);
        }

        var backBtn = CreateButton("Back");
        backBtn.Pressed += () => ShowPanel(_mainPanel);
        _controlsPanel.AddChild(backBtn);
    }

    /*
     * Enters key-listening mode for the chosen GameAction and marks its button as awaiting input.
     */
    private void StartRebind(GameAction action)
    {
        _listeningAction = action;
        RefreshBindButtons();
        if (_bindButtons.TryGetValue(action, out var btn))
        {
            btn.Text = "Press key...";
        }
    }

    /*
     * Synchronizes every keybind button's text with the current bindings in KeybindConfig.
     */
    private void RefreshBindButtons()
    {
        foreach (var kvp in _bindButtons)
        {
            kvp.Value.Text = KeybindConfig.GetKeyName(kvp.Key);
        }
    }

    /*
     * Builds the Sound sub-panel with master volume slider and mute toggle bound to AudioServer bus 0.
     */
    private void BuildSoundPanel(VBoxContainer parent)
    {
        _soundPanel = new VBoxContainer { Name = "SoundPanel", Visible = false };
        _soundPanel.AddThemeConstantOverride("separation", 12);
        parent.AddChild(_soundPanel);

        _soundPanel.AddChild(CreateHeader("SOUND"));

        float currentLinear = Mathf.DbToLinear(AudioServer.GetBusVolumeDb(0));
        currentLinear = Mathf.Clamp(currentLinear, 0.0f, 1.0f);

        _volumeValueLabel = new Label
        {
            Text = $"Master Volume: {Mathf.RoundToInt(currentLinear * 100)}%"
        };
        _soundPanel.AddChild(_volumeValueLabel);

        _volumeSlider = new HSlider
        {
            MinValue = 0.0,
            MaxValue = 1.0,
            Step = 0.02,
            Value = currentLinear
        };
        _volumeSlider.ValueChanged += OnVolumeChanged;
        _soundPanel.AddChild(_volumeSlider);

        _muteCheck = new CheckBox
        {
            Text = "Mute Master Audio",
            ButtonPressed = AudioServer.IsBusMute(0)
        };
        _muteCheck.Toggled += OnMuteToggled;
        _soundPanel.AddChild(_muteCheck);

        var backBtn = CreateButton("Back");
        backBtn.Pressed += () => ShowPanel(_mainPanel);
        _soundPanel.AddChild(backBtn);
    }

    /*
     * Builds the Video & Options sub-panel (AA, shaders, fluid cutaway, build-wheel mode, sandbox toggle)
     * mutating GameSettings and SimulationRunner progression state.
     */
    private void BuildVideoPanel(VBoxContainer parent)
    {
        _videoPanel = new VBoxContainer { Name = "VideoPanel", Visible = false };
        _videoPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_videoPanel);

        _videoPanel.AddChild(CreateHeader("VIDEO & OPTIONS"));

        var aaRow = new HBoxContainer();
        aaRow.AddChild(new Label
        {
            Text = "Antialiasing",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        });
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
        _videoPanel.AddChild(aaRow);

        var pixelCheck = new CheckBox
        {
            Text = "Pixelated Retro Shader",
            ButtonPressed = GameSettings.PixelatedShaderEnabled
        };
        pixelCheck.Toggled += on =>
        {
            GameSettings.PixelatedShaderEnabled = on;
            GameSettings.ApplyAll(GetTree());
        };
        _videoPanel.AddChild(pixelCheck);

        var blurCheck = new CheckBox
        {
            Text = "Distance Atmospheric Blur",
            ButtonPressed = GameSettings.DistanceBlurEnabled
        };
        blurCheck.Toggled += on =>
        {
            GameSettings.DistanceBlurEnabled = on;
            GameSettings.ApplyAll(GetTree());
        };
        _videoPanel.AddChild(blurCheck);

        var xrayCheck = new CheckBox
        {
            Text = "Fluid Look-Through Cutaway",
            ButtonPressed = GameSettings.FluidXRayEnabled
        };
        xrayCheck.Toggled += on =>
        {
            GameSettings.FluidXRayEnabled = on;
            GameSettings.ApplyAll(GetTree());
        };
        _videoPanel.AddChild(xrayCheck);

        var wheelToggleCheck = new CheckBox
        {
            Text = "Toggle Build Wheel (off = Hold E)",
            ButtonPressed = GameSettings.BuildWheelToggleMode
        };
        wheelToggleCheck.Toggled += on =>
        {
            GameSettings.BuildWheelToggleMode = on;
        };
        _videoPanel.AddChild(wheelToggleCheck);

        _sandboxCheck = new CheckBox
        {
            Text = "Sandbox Unlock All (Disable Era Gating)",
            ButtonPressed = _simRunner?.World.Progression.SandboxUnlockAll ?? true
        };
        _sandboxCheck.Toggled += on =>
        {
            if (_simRunner != null) _simRunner.World.Progression.SandboxUnlockAll = on;
        };
        _videoPanel.AddChild(_sandboxCheck);

        var backBtn = CreateButton("Back");
        backBtn.Pressed += () =>
        {
            if (_returnToTitleCallback != null)
            {
                Action cb = _returnToTitleCallback;
                _returnToTitleCallback = null;
                _isOpen = false;
                _root.Visible = false;
                cb();
            }
            else
            {
                ShowPanel(_mainPanel);
            }
        };
        _videoPanel.AddChild(backBtn);
    }

    /*
     * Updates the master volume label and converts linear [0..1] slider value to dB on AudioServer bus 0.
     */
    private void OnVolumeChanged(double value)
    {
        float linear = (float)value;
        _volumeValueLabel.Text = $"Master Volume: {Mathf.RoundToInt(linear * 100)}%";

        if (linear <= 0.001f)
        {
            AudioServer.SetBusVolumeDb(0, -80.0f);
        }
        else
        {
            AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(linear));
        }
    }

    /*
     * Toggles mute state on AudioServer master bus 0.
     */
    private void OnMuteToggled(bool muted)
    {
        AudioServer.SetBusMute(0, muted);
    }

    /*
     * Creates a centered brass header label styled with IndustrialTheme.
     */
    private static Label CreateHeader(string title)
    {
        Label lbl = IndustrialTheme.CreateHeaderLabel(title, 18, IndustrialTheme.Brass);
        lbl.HorizontalAlignment = HorizontalAlignment.Center;
        return lbl;
    }

    /*
     * Creates an uppercase industrial-styled button for pause menu navigation.
     */
    private static Button CreateButton(string text)
    {
        var btn = new Button
        {
            Text = text.ToUpperInvariant(),
            CustomMinimumSize = new Vector2(0, 36)
        };
        IndustrialTheme.StyleIndustrialButton(btn);
        return btn;
    }
}
