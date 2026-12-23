using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * MineralScannerMenu
 * Modal overlay ([V]) letting the player pick an ore deposit grouped by biome to highlight
 * in WorldTerrainView, or clear the active scanner highlight.
 */
public partial class MineralScannerMenu : CanvasLayer
{
    [Export] public NodePath? TerrainPath { get; set; }

    private WorldTerrainView? _terrain;
    private Control _root = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    /*
     * Sets CanvasLayer order above HUD, resolves WorldTerrainView, builds the biome/ore grid,
     * and starts closed.
     */
    public override void _Ready()
    {
        // Layer 8 sits above gameplay HUD (Layer 4/5) and below pause/loading overlays.
        Layer = 8;

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }

        BuildUi();
        SetOpen(false);
    }

    /*
     * Toggles the scanner overlay on the Scanner keybind when unpaused and no other modal menu
     * is currently open on UiMenuStack.
     */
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

    /*
     * Shows or hides the scanner root and syncs modal state / mouse visibility with UiMenuStack.
     */
    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (open) UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        else UiMenuStack.RegisterClosed(this);
    }

    /*
     * Applies the chosen OreType highlight to WorldTerrainView and closes the scanner menu.
     */
    private void SelectMineral(OreType ore)
    {
        _terrain?.HighlightMineral(ore);
        SetOpen(false);
    }

    /*
     * Constructs the backdrop, centered CutCornerPanel, four biome ore columns, and clear button.
     */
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

        var panel = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 22,
            PaddingV = 18,
            CustomMinimumSize = new Vector2(720, 0)
        };
        center.AddChild(panel);

        var mainVbox = new VBoxContainer();
        mainVbox.AddThemeConstantOverride("separation", 12);
        panel.AddContent(mainVbox);

        var hdr = IndustrialTheme.CreateHeaderLabel("MINERAL SCANNER [V]", 18, IndustrialTheme.Brass);
        hdr.HorizontalAlignment = HorizontalAlignment.Center;
        mainVbox.AddChild(hdr);
        mainVbox.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        mainVbox.AddChild(columns);

        (string title, TerrainBiome biome)[] groups =
        {
            ("PLAINS", TerrainBiome.Plains),
            ("MOUNTAINS", TerrainBiome.Mountains),
            ("SALT FLATS", TerrainBiome.SaltFlats),
            ("VOLCANIC", TerrainBiome.Volcanic)
        };

        foreach (var (title, biome) in groups)
        {
            var col = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            col.AddThemeConstantOverride("separation", 6);
            columns.AddChild(col);

            var colHdr = IndustrialTheme.CreateHeaderLabel(title, 13, IndustrialTheme.MutedText);
            colHdr.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(colHdr);

            foreach (OreType ore in MineralDeposit.GetBiomeMinerals(biome))
            {
                OreType captured = ore;
                var btn = new Button
                {
                    Text = MineralDeposit.GetDisplayName(captured).ToUpperInvariant(),
                    CustomMinimumSize = new Vector2(0, 34)
                };
                IndustrialTheme.StyleIndustrialButton(btn);
                btn.Pressed += () => SelectMineral(captured);
                col.AddChild(btn);
            }
        }

        mainVbox.AddChild(IndustrialTheme.CreateBrassRule(1.0f));
        var clearBtn = new Button
        {
            Text = "CLEAR SCANNER HIGHLIGHT",
            CustomMinimumSize = new Vector2(0, 34)
        };
        IndustrialTheme.StyleIndustrialButton(clearBtn, IndustrialTheme.SignalWarn);
        clearBtn.Pressed += () => SelectMineral(OreType.None);
        mainVbox.AddChild(clearBtn);
    }
}
