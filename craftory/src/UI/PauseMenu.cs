using Godot;

namespace Craftory.UI;

public partial class PauseMenu : CanvasLayer
{
    private Control _root = null!;
    private VBoxContainer _mainPanel = null!;
    private VBoxContainer _soundPanel = null!;
    private VBoxContainer _videoPanel = null!;
    private Label _volumeValueLabel = null!;
    private HSlider _volumeSlider = null!;
    private CheckBox _muteCheck = null!;

    private bool _isOpen;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Layer = 10;

        BuildUi();
        SetMenuOpen(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            if (!_isOpen)
            {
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

    private void SetMenuOpen(bool open)
    {
        _isOpen = open;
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

    private void ShowPanel(VBoxContainer panel)
    {
        _mainPanel.Visible = panel == _mainPanel;
        _soundPanel.Visible = panel == _soundPanel;
        _videoPanel.Visible = panel == _videoPanel;
    }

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

        var panelBox = new PanelContainer
        {
            Name = "MenuBox",
            CustomMinimumSize = new Vector2(320, 0)
        };
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.13f, 0.12f, 0.96f),
            BorderColor = new Color(0.35f, 0.40f, 0.36f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            ContentMarginTop = 24,
            ContentMarginBottom = 24,
            ContentMarginLeft = 24,
            ContentMarginRight = 24
        };
        panelBox.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panelBox);

        var stack = new VBoxContainer { Name = "PanelStack" };
        panelBox.AddChild(stack);

        BuildMainPanel(stack);
        BuildSoundPanel(stack);
        BuildVideoPanel(stack);
    }

    private void BuildMainPanel(VBoxContainer parent)
    {
        _mainPanel = new VBoxContainer { Name = "MainPanel" };
        _mainPanel.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_mainPanel);

        _mainPanel.AddChild(CreateHeader("CRAFTORY"));

        var resumeBtn = CreateButton("Resume");
        resumeBtn.Pressed += () => SetMenuOpen(false);
        _mainPanel.AddChild(resumeBtn);

        var soundBtn = CreateButton("Sound");
        soundBtn.Pressed += () => ShowPanel(_soundPanel);
        _mainPanel.AddChild(soundBtn);

        var videoBtn = CreateButton("Video");
        videoBtn.Pressed += () => ShowPanel(_videoPanel);
        _mainPanel.AddChild(videoBtn);

        var exitBtn = CreateButton("Exit");
        exitBtn.Pressed += () => GetTree().Quit();
        _mainPanel.AddChild(exitBtn);
    }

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

    private void BuildVideoPanel(VBoxContainer parent)
    {
        _videoPanel = new VBoxContainer { Name = "VideoPanel", Visible = false };
        _videoPanel.AddThemeConstantOverride("separation", 12);
        parent.AddChild(_videoPanel);

        _videoPanel.AddChild(CreateHeader("VIDEO"));

        var placeholder = new Label
        {
            Text = "Video controls not implemented yet.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _videoPanel.AddChild(placeholder);

        var backBtn = CreateButton("Back");
        backBtn.Pressed += () => ShowPanel(_mainPanel);
        _videoPanel.AddChild(backBtn);
    }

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

    private void OnMuteToggled(bool muted)
    {
        AudioServer.SetBusMute(0, muted);
    }

    private static Label CreateHeader(string title)
    {
        return new Label
        {
            Text = title,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private static Button CreateButton(string text)
    {
        return new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 38)
        };
    }
}
