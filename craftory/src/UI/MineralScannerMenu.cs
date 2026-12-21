using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class MineralScannerMenu : CanvasLayer
{
    [Export] public NodePath? TerrainPath { get; set; }

    private WorldTerrainView? _terrain;
    private Control _root = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 8;

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }

        BuildUi();
        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.Scanner))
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
        if (open) UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        else UiMenuStack.RegisterClosed(this);
    }

    private void SelectMineral(OreType ore)
    {
        _terrain?.HighlightMineral(ore);
        SetOpen(false);
    }

    private void BuildUi()
    {
        _root = new Control { Name = "ScannerRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect
        {
            Color = new Color(0.04f, 0.06f, 0.05f, 0.55f)
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(680, 0)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.12f, 0.11f, 0.95f),
            BorderColor = new Color(0.24f, 0.65f, 0.34f, 0.95f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
            ContentMarginLeft = 20,
            ContentMarginRight = 20
        };
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        var mainVbox = new VBoxContainer();
        mainVbox.AddThemeConstantOverride("separation", 14);
        panel.AddChild(mainVbox);

        mainVbox.AddChild(new Label
        {
            Text = "MINERAL SCANNER [V]",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        mainVbox.AddChild(columns);

        (string title, TerrainBiome biome)[] groups =
        {
            ("Plains", TerrainBiome.Plains),
            ("Mountains", TerrainBiome.Mountains),
            ("Salt Flats", TerrainBiome.SaltFlats),
            ("Volcanic", TerrainBiome.Volcanic)
        };

        foreach (var (title, biome) in groups)
        {
            var col = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            col.AddThemeConstantOverride("separation", 6);
            columns.AddChild(col);

            col.AddChild(new Label
            {
                Text = title,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            foreach (OreType ore in MineralDeposit.GetBiomeMinerals(biome))
            {
                OreType captured = ore;
                var btn = new Button
                {
                    Text = MineralDeposit.GetDisplayName(captured),
                    CustomMinimumSize = new Vector2(0, 34)
                };
                btn.Pressed += () => SelectMineral(captured);
                col.AddChild(btn);
            }
        }

        var clearBtn = new Button
        {
            Text = "Clear Scanner Highlight",
            CustomMinimumSize = new Vector2(0, 34)
        };
        clearBtn.Pressed += () => SelectMineral(OreType.None);
        mainVbox.AddChild(clearBtn);
    }
}
