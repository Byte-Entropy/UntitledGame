using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class InventoryMenu : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }

    private PlayerController? _player;
    private Control _root = null!;
    private Node3D _previewPivot = null!;
    private VBoxContainer _inventoryList = null!;
    private Label _equippedLabel = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 7;

        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
            if (_player != null)
            {
                _player.DepositMined += (_, _, _) => RefreshInventoryList();
                _player.EquipmentChanged += OnEquipmentChanged;
            }
        }

        BuildUi();
        SetOpen(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.Inventory))
        {
            SetOpen(!_isOpen);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (_isOpen && _previewPivot != null)
        {
            _previewPivot.RotateY(0.85f * (float)delta);
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;

        if (open)
        {
            RebuildPreviewModel();
            RefreshInventoryList();
        }
    }

    private void OnEquipmentChanged(int slot, ToolType tool)
    {
        if (_isOpen)
        {
            RebuildPreviewModel();
            RefreshInventoryList();
        }
    }

    private void RebuildPreviewModel()
    {
        if (_previewPivot == null || _player == null) return;

        foreach (Node child in _previewPivot.GetChildren())
        {
            child.QueueFree();
        }

        Node3D model = PlayerModelFactory.BuildPlayerModel(_player.EquippedTool, _player.CharacterMaterial);
        _previewPivot.AddChild(model);

        string toolName = ToolInfo.GetDisplayName(_player.EquippedTool);
        _equippedLabel.Text = string.IsNullOrEmpty(toolName)
            ? "Equipped: None"
            : $"Equipped: {toolName}";
    }

    private void RefreshInventoryList()
    {
        if (_inventoryList == null || _player == null) return;

        foreach (Node child in _inventoryList.GetChildren())
        {
            child.QueueFree();
        }

        _inventoryList.AddChild(CreateItemRow("Chisel (Tool)", "1"));
        _inventoryList.AddChild(CreateItemRow("Mallet (Tool)", "1"));

        bool hasOres = false;
        foreach (var kvp in _player.Inventory)
        {
            if (kvp.Value <= 0) continue;
            hasOres = true;
            _inventoryList.AddChild(CreateItemRow(MineralDeposit.GetDisplayName(kvp.Key), kvp.Value.ToString()));
        }

        if (!hasOres)
        {
            var empty = new Label
            {
                Text = "No minerals mined yet.",
                Modulate = new Color(0.7f, 0.74f, 0.7f)
            };
            _inventoryList.AddChild(empty);
        }
    }

    private static Control CreateItemRow(string name, string count)
    {
        var row = new HBoxContainer();
        var nameLbl = new Label
        {
            Text = name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        var countLbl = new Label
        {
            Text = $"x{count}",
            HorizontalAlignment = HorizontalAlignment.Right
        };
        row.AddChild(nameLbl);
        row.AddChild(countLbl);
        return row;
    }

    private void BuildUi()
    {
        _root = new Control { Name = "InventoryRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect
        {
            Color = new Color(0.04f, 0.05f, 0.05f, 0.62f)
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(720, 440)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.12f, 0.11f, 0.95f),
            BorderColor = new Color(0.35f, 0.42f, 0.36f, 0.95f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            ContentMarginLeft = 18,
            ContentMarginRight = 18
        };
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 20);
        panel.AddChild(hbox);

        BuildCharacterPreviewColumn(hbox);
        BuildInventoryColumn(hbox);
    }

    private void BuildCharacterPreviewColumn(HBoxContainer parent)
    {
        var col = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(320, 400)
        };
        col.AddThemeConstantOverride("separation", 8);
        parent.AddChild(col);

        col.AddChild(new Label
        {
            Text = "CHARACTER",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var viewportContainer = new SubViewportContainer
        {
            Stretch = true,
            CustomMinimumSize = new Vector2(320, 340),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        col.AddChild(viewportContainer);

        var viewport = new SubViewport
        {
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Size = new Vector2I(320, 340)
        };
        viewportContainer.AddChild(viewport);

        var env = new WorldEnvironment
        {
            Environment = new Environment
            {
                BackgroundMode = Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.10f, 0.09f, 1.0f),
                AmbientLightSource = Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.68f, 0.72f, 0.70f),
                AmbientLightEnergy = 0.65f
            }
        };
        viewport.AddChild(env);

        var light = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-35.0f, 35.0f, 0.0f),
            LightEnergy = 1.25f
        };
        viewport.AddChild(light);

        var cam = new Camera3D
        {
            Position = new Vector3(0.0f, 1.05f, 3.1f),
            Fov = 42.0f,
            Current = true
        };
        viewport.AddChild(cam);

        _previewPivot = new Node3D { Name = "PreviewPivot" };
        viewport.AddChild(_previewPivot);

        _equippedLabel = new Label
        {
            Text = "Equipped: Chisel",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        col.AddChild(_equippedLabel);
    }

    private void BuildInventoryColumn(HBoxContainer parent)
    {
        var col = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        col.AddThemeConstantOverride("separation", 10);
        parent.AddChild(col);

        col.AddChild(new Label
        {
            Text = "INVENTORY",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        col.AddChild(scroll);

        _inventoryList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _inventoryList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_inventoryList);
    }
}
