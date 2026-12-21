using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class EncyclopediaMenu : CanvasLayer
{
    private Control _root = null!;
    private Label _chapterTitle = null!;
    private VBoxContainer _contentList = null!;
    private readonly List<Button> _tabButtons = new();
    private readonly Dictionary<string, ImageTexture?> _svgCache = new();
    private bool _isOpen;
    private int _activeTab;

    private static readonly (string tab, string title)[] Chapters =
    {
        ("Era 0 · Steam", "ERA 0 — STEAM & MANUAL FOUNDATION (PLAINS)"),
        ("Era 1 · Electrical", "ERA 1 — PRIMITIVE ELECTRICAL (ALPINE MOUNTAINS)"),
        ("Era 2 · Chlor-Alkali", "ERA 2 — CHLOR-ALKALI & KROLL REFINING (SALT FLATS)"),
        ("Era 3 · SMD & Lasers", "ERA 3 — HIGH-DENSITY SMD & PHOTONICS (VOLCANIC)"),
        ("Era 4 · Portals", "ERA 4 — SPATIAL LOGISTICS & PORTALS (ENDGAME)"),
        ("Power", "POWER GRID, PYLONS & OPTICAL LASER RELAYS"),
        ("Suit & Biomes", "BIOME MINERALS & SUIT TRAVERSAL UPGRADES")
    };

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        BuildUi();
        SelectChapter(0);
        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.Encyclopedia))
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

    private void SelectChapter(int index)
    {
        if (index < 0 || index >= Chapters.Length) return;
        _activeTab = index;
        _chapterTitle.Text = Chapters[index].title;

        for (int i = 0; i < _tabButtons.Count; i++)
        {
            _tabButtons[i].Modulate = i == index ? new Color(0.75f, 1.0f, 0.80f) : Colors.White;
        }

        foreach (Node child in _contentList.GetChildren())
        {
            child.QueueFree();
        }

        if (index <= 4)
        {
            AddSvgTexture("legend", SvgFlowchartBuilder.BuildLegendSvgTexture);
            foreach (RecipeDef r in RecipeCatalog.All)
            {
                if (r.Era != index) continue;
                RecipeDef captured = r;
                AddSvgTexture($"recipe_{r.Id}", () => SvgFlowchartBuilder.BuildRecipeSvgTexture(captured));
            }
        }
        else if (index == 5)
        {
            AddSvgTexture("legend", SvgFlowchartBuilder.BuildLegendSvgTexture);
            AddSvgTexture("power_chain", SvgFlowchartBuilder.BuildPowerChainSvgTexture);
            AddInfoCard(
                "STEAM & PROXIMITY PYLONS (ERA 0–2)",
                "• Water Boiler: Place on shoreline, stoke with Coal, pipe Steam directly to Steam Miners or Steam Turbines.\n" +
                "• Steam Turbine: Converts piped Steam into +40 MW of grid power.\n" +
                "• Power Pylon: Automatically links machines within 35m and neighboring pylons within 45m (no manual wire dragging).");
            AddInfoCard(
                "OPTICAL LASER RELAYS & PORTAL GATES (ERA 3–4)",
                "• Optical Laser Relay: Transmits high MW across 250m+ ravines and the Rite-of-Passage Ridge.\n" +
                "• Spatial Portal Gate: Draws 50 MW; paired gates instantaneously teleport belt items between distant biomes.");
        }
        else
        {
            AddInfoCard(
                "RADIAL BIOMES & MINERALS",
                "• Spawn Basin (Plains, r < 175m): Ilmenite (Ti), Quartz Sand (Si), Coal, Fresh Water.\n" +
                "• Alpine Mountains: Copper, Sphalerite (Zn), Galena (Pb), Molybdenite (Mo).\n" +
                "• Salt Flats: Halite (Salt), Lithium, Trona (Soda Ash), direct Brine pools.\n" +
                "• Volcanic Crags: Cobalt, Cassiterite (Tin), Tantalite (Tantalum).");
            AddInfoCard(
                "SUIT & TRAVERSAL UPGRADES (ERA 0 → 4)",
                "• Era 0: Double Jump, Slide/Roll, Steam Vent Boosters.\n" +
                "• Era 1: Wall-Running (Mo-Lube + Brass) & Copper-Wire Grapple Hook.\n" +
                "• Era 2: Titanium Mag-Boots (vertical metal wall-run + zero-friction belt surfing).\n" +
                "• Era 3: Optical Prism Suit (zip-line along active power lasers + Refraction Blink).\n" +
                "• Era 4: Personal Rift Gun (momentum-preserving paired portals).");
        }
    }

    private void AddSvgTexture(string key, System.Func<ImageTexture?> builder)
    {
        if (!_svgCache.TryGetValue(key, out ImageTexture? tex))
        {
            tex = builder();
            _svgCache[key] = tex;
        }

        if (tex == null) return;

        var rect = new TextureRect
        {
            Texture = tex,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _contentList.AddChild(rect);
    }

    private void AddInfoCard(string heading, string body)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.10f, 0.10f, 0.94f),
            BorderColor = new Color(0.28f, 0.36f, 0.32f, 1.0f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            AntiAliasing = true,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
            ContentMarginLeft = 14,
            ContentMarginRight = 14
        });

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 6);
        panel.AddChild(vb);

        var h = new Label { Text = heading };
        h.AddThemeColorOverride("font_color", new Color(0.76f, 0.95f, 0.80f));
        vb.AddChild(h);

        var b = new Label
        {
            Text = body,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        b.AddThemeColorOverride("font_color", new Color(0.84f, 0.89f, 0.86f));
        vb.AddChild(b);

        _contentList.AddChild(panel);
    }

    private void BuildUi()
    {
        _root = new Control { Name = "EncyclopediaRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.68f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var book = new PanelContainer { CustomMinimumSize = new Vector2(860, 540) };
        book.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.11f, 0.11f, 0.96f),
            BorderColor = new Color(0.38f, 0.46f, 0.40f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            AntiAliasing = true,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            ContentMarginLeft = 18,
            ContentMarginRight = 18
        });
        center.AddChild(book);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 18);
        book.AddChild(hbox);

        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(195, 0) };
        leftCol.AddThemeConstantOverride("separation", 7);
        hbox.AddChild(leftCol);

        leftCol.AddChild(new Label
        {
            Text = "FIELD GUIDE [H]",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        _tabButtons.Clear();
        for (int i = 0; i < Chapters.Length; i++)
        {
            int captured = i;
            var btn = new Button
            {
                Text = Chapters[i].tab,
                CustomMinimumSize = new Vector2(0, 36)
            };
            btn.Pressed += () => SelectChapter(captured);
            leftCol.AddChild(btn);
            _tabButtons.Add(btn);
        }

        var closeBtn = new Button
        {
            Text = "Close [H]",
            CustomMinimumSize = new Vector2(0, 34)
        };
        closeBtn.Pressed += () => SetOpen(false);
        leftCol.AddChild(closeBtn);

        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 10);
        hbox.AddChild(rightCol);

        _chapterTitle = new Label { Text = "" };
        _chapterTitle.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.78f));
        rightCol.AddChild(_chapterTitle);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        rightCol.AddChild(scroll);

        _contentList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _contentList.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_contentList);
    }
}
