using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class EncyclopediaMenu : CanvasLayer
{
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }

    private SimulationRunner? _simRunner;
    private PlayerController? _player;
    private Control _root = null!;
    private Label _chapterTitle = null!;
    private VBoxContainer _contentList = null!;
    private readonly List<Button> _tabButtons = new();
    private readonly Dictionary<string, ImageTexture?> _svgCache = new();
    private bool _isOpen;
    private int _activeTab;

    private static readonly (string tab, string title)[] Chapters =
    {
        ("MILESTONES", "ERA MILESTONE HUB & PROGRESSION"),
        ("ERA 0 · STEAM", "ERA 0 — STEAM & MANUAL FOUNDATION (PLAINS)"),
        ("ERA 1 · ELECTRICAL", "ERA 1 — PRIMITIVE ELECTRICAL (ALPINE MOUNTAINS)"),
        ("ERA 2 · CHLOR-ALKALI", "ERA 2 — CHLOR-ALKALI & KROLL REFINING (SALT FLATS)"),
        ("ERA 3 · SMD & LASERS", "ERA 3 — HIGH-DENSITY SMD & PHOTONICS (VOLCANIC)"),
        ("ERA 4 · PORTALS", "ERA 4 — SPATIAL LOGISTICS & PORTALS (ENDGAME)"),
        ("POWER", "POWER GRID, PYLONS & OPTICAL LASER RELAYS"),
        ("MINERALS & SUIT", "MINERAL SCHEMATICS & SUIT TRAVERSAL UPGRADES")
    };

    private static readonly (int targetEra, string title, string reward, (ItemId item, int count)[] reqs)[] Milestones =
    {
        (1, "Era 1 — Primitive Electrical", "Unlocks: Smelter, Steam Turbine, Power Pylons, Electric Miner, Wall-Run & Grapple",
            new[] { (ItemId.SpongeTitanium, 20), (ItemId.SiliconWafer, 10) }),
        (2, "Era 2 — Chlor-Alkali & Kroll", "Unlocks: Chemical Reactor, Brine Electrolysis, Pure Titanium, Titanium Mag-Boots",
            new[] { (ItemId.ThroughHolePcb, 15), (ItemId.BrassIngot, 20) }),
        (3, "Era 3 — SMD & Photonic Power", "Unlocks: Laser Optic Miner, Optical Laser Relays (250m), SMD PCB, Prism Suit",
            new[] { (ItemId.TitaniumIngot, 25), (ItemId.FiberglassBoard, 15) }),
        (4, "Era 4 — Spatial Logistics", "Unlocks: Spatial Portal Gates (50 MW) & Personal Rift Gun",
            new[] { (ItemId.SmdPcb, 10), (ItemId.LiCoCell, 10) })
    };

    private static readonly (ItemId ore, string sym, string biome)[] MineralSchematics =
    {
        (ItemId.Ilmenite, "Ti", "Plains · Era 0"),
        (ItemId.Silicon, "Si", "Plains · Era 0"),
        (ItemId.Coal, "C", "Plains · Era 0"),
        (ItemId.Copper, "Cu", "Mountains · Era 1"),
        (ItemId.Sphalerite, "Zn", "Mountains · Era 1"),
        (ItemId.Galena, "Pb", "Mountains · Era 1"),
        (ItemId.Molybdenite, "Mo", "Mountains · Era 1"),
        (ItemId.Halite, "NaCl", "Salt Flats · Era 2"),
        (ItemId.Lithium, "Li", "Salt Flats · Era 2"),
        (ItemId.Trona, "NaCO", "Salt Flats · Era 2"),
        (ItemId.Cobalt, "Co", "Volcanic · Era 3"),
        (ItemId.Cassiterite, "Sn", "Volcanic · Era 3"),
        (ItemId.Tantalite, "Ta", "Volcanic · Era 3")
    };

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<PlayerController>(PlayerPath);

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
        if (open)
        {
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
            if (_activeTab == 0) SelectChapter(0);
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void SelectChapter(int index)
    {
        if (index < 0 || index >= Chapters.Length) return;
        _activeTab = index;
        _chapterTitle.Text = Chapters[index].title;

        for (int i = 0; i < _tabButtons.Count; i++)
        {
            IndustrialTheme.StyleIndustrialButton(_tabButtons[i], i == index ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);
            _tabButtons[i].AddThemeColorOverride("font_color", i == index ? IndustrialTheme.Brass : IndustrialTheme.SteelText);
        }

        foreach (Node child in _contentList.GetChildren())
        {
            child.QueueFree();
        }

        if (index == 0)
        {
            BuildMilestonesView();
        }
        else if (index >= 1 && index <= 5)
        {
            int era = index - 1;
            AddSvgTexture("legend", SvgFlowchartBuilder.BuildLegendSvgTexture);
            foreach (RecipeDef r in RecipeCatalog.All)
            {
                if (r.Era != era) continue;
                RecipeDef captured = r;
                AddSvgTexture($"recipe_{r.Id}", () => SvgFlowchartBuilder.BuildRecipeSvgTexture(captured));
            }
        }
        else if (index == 6)
        {
            AddSvgTexture("legend", SvgFlowchartBuilder.BuildLegendSvgTexture);
            AddSvgTexture("power_chain", SvgFlowchartBuilder.BuildPowerChainSvgTexture);
            AddInfoCard(
                "STEAM & PROXIMITY PYLONS (ERA 0–2)",
                "• WATER PUMP: Place on/within 5m of water. Manual crank [F] or pipe Steam for +14m lift.\n" +
                "• WATER TOWER: 1000 L gravity reservoir (+12m lift) feeding Boilers.\n" +
                "• WATER BOILER: Takes Coal (BeltIn) + Fresh Water (PipeIn), outputs Steam at Chimney (PipeOut).\n" +
                "• STEAM TURBINE: +40 MW from chimney Steam. POWER PYLON: 35m machine / 45m pylon auto-grid.");
            AddInfoCard(
                "OPTICAL LASER RELAYS & PORTAL GATES (ERA 3–4)",
                "• OPTICAL LASER RELAY: Transmits high MW across 250m+ ravines and ridges.\n" +
                "• SPATIAL PORTAL GATE: Draws 50 MW; paired gates teleport belt items instantaneously.");
        }
        else
        {
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            _contentList.AddChild(grid);

            for (int i = 0; i < MineralSchematics.Length; i++)
            {
                var (ore, sym, biome) = MineralSchematics[i];
                string key = $"min_{ore}";
                if (!_svgCache.TryGetValue(key, out ImageTexture? tex))
                {
                    tex = SvgFlowchartBuilder.BuildMineralCardSvgTexture(ore, sym, biome);
                    _svgCache[key] = tex;
                }
                if (tex != null)
                {
                    grid.AddChild(new TextureRect
                    {
                        Texture = tex,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                    });
                }
            }

            AddInfoCard(
                "SUIT & TRAVERSAL UPGRADES (ERA 0 → 4)",
                "• ERA 0: Double Jump, Slide/Roll, Steam Vent Boosters.\n" +
                "• ERA 1: Wall-Running (Mo-Lube + Brass) & Copper-Wire Grapple Hook.\n" +
                "• ERA 2: Titanium Mag-Boots (vertical metal wall-run + zero-friction belt surfing).\n" +
                "• ERA 3: Optical Prism Suit (zip-line along active power lasers + Refraction Blink).\n" +
                "• ERA 4: Personal Rift Gun (momentum-preserving paired portals).");
        }
    }

    private void BuildMilestonesView()
    {
        if (_simRunner == null || _player == null)
        {
            AddInfoCard("STATUS", "Simulation link not available.");
            return;
        }

        ProgressionState prog = _simRunner.World.Progression;
        var well = new CutCornerPanel
        {
            Chamfer = 7.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.Brass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 14,
            PaddingV = 12,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 8);
        well.AddContent(vb);

        vb.AddChild(IndustrialTheme.CreateHeaderLabel($"CURRENT ERA: ERA {prog.CurrentEra}", 16, IndustrialTheme.Brass));
        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        if (prog.CurrentEra >= 4)
        {
            vb.AddChild(IndustrialTheme.CreateMonoLabel("ALL ERAS COMPLETED — SPATIAL & PHOTONIC ENDGAME ACHIEVED.", 12, IndustrialTheme.SignalOk));
        }
        else
        {
            var ms = Milestones[prog.CurrentEra];
            vb.AddChild(IndustrialTheme.CreateHeaderLabel($"NEXT: {ms.title}", 14, IndustrialTheme.SteelText));

            bool canSubmit = true;
            for (int i = 0; i < ms.reqs.Length; i++)
            {
                var (item, need) = ms.reqs[i];
                int have = _player.GetItemCount(item);
                if (have < need) canSubmit = false;
                vb.AddChild(IndustrialTheme.CreateMonoLabel(
                    $"• {ItemCatalog.GetDisplayName(item).ToUpperInvariant()}: {have} / {need}",
                    12,
                    have >= need ? IndustrialTheme.SignalOk : IndustrialTheme.SignalSolid));
            }

            Label rew = IndustrialTheme.CreateMonoLabel(ms.reward, 11, IndustrialTheme.SignalFluid);
            rew.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            vb.AddChild(rew);

            var submitBtn = new Button
            {
                Text = "SUBMIT ITEMS & ADVANCE ERA",
                Disabled = !canSubmit,
                CustomMinimumSize = new Vector2(0, 36)
            };
            IndustrialTheme.StyleIndustrialButton(submitBtn, IndustrialTheme.SignalOk);
            submitBtn.Pressed += () =>
            {
                for (int i = 0; i < ms.reqs.Length; i++)
                {
                    if (_player.GetItemCount(ms.reqs[i].item) < ms.reqs[i].count) return;
                }
                for (int i = 0; i < ms.reqs.Length; i++)
                {
                    _player.TryConsumeItem(ms.reqs[i].item, ms.reqs[i].count);
                }
                prog.UnlockEra(ms.targetEra);
                SelectChapter(0);
            };
            vb.AddChild(submitBtn);
        }

        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        var sandboxCheck = new CheckBox
        {
            Text = "Sandbox Unlock All (Disable Era Gating)",
            ButtonPressed = prog.SandboxUnlockAll
        };
        sandboxCheck.Toggled += on => prog.SandboxUnlockAll = on;
        vb.AddChild(sandboxCheck);

        _contentList.AddChild(well);
    }

    private void AddSvgTexture(string key, System.Func<ImageTexture?> builder)
    {
        if (!_svgCache.TryGetValue(key, out ImageTexture? tex))
        {
            tex = builder();
            _svgCache[key] = tex;
        }
        if (tex == null) return;

        _contentList.AddChild(new TextureRect
        {
            Texture = tex,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        });
    }

    private void AddInfoCard(string heading, string body)
    {
        var well = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 10,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 6);
        well.AddContent(vb);

        vb.AddChild(IndustrialTheme.CreateHeaderLabel(heading, 13, IndustrialTheme.Brass));

        var b = IndustrialTheme.CreateMonoLabel(body, 11, IndustrialTheme.SteelText);
        b.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vb.AddChild(b);

        _contentList.AddChild(well);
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

        var book = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 20,
            PaddingV = 18,
            CustomMinimumSize = new Vector2(880, 560)
        };
        center.AddChild(book);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 18);
        book.AddContent(hbox);

        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(200, 0) };
        leftCol.AddThemeConstantOverride("separation", 6);
        hbox.AddChild(leftCol);

        var hdr = IndustrialTheme.CreateHeaderLabel("FIELD GUIDE [H]", 16, IndustrialTheme.Brass);
        hdr.HorizontalAlignment = HorizontalAlignment.Center;
        leftCol.AddChild(hdr);
        leftCol.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        _tabButtons.Clear();
        for (int i = 0; i < Chapters.Length; i++)
        {
            int captured = i;
            var btn = new Button { Text = Chapters[i].tab, CustomMinimumSize = new Vector2(0, 32) };
            IndustrialTheme.StyleIndustrialButton(btn);
            btn.Pressed += () => SelectChapter(captured);
            leftCol.AddChild(btn);
            _tabButtons.Add(btn);
        }

        leftCol.AddChild(IndustrialTheme.CreateBrassRule(1.0f));
        var closeBtn = new Button { Text = "CLOSE [H / ESC]", CustomMinimumSize = new Vector2(0, 34) };
        IndustrialTheme.StyleIndustrialButton(closeBtn, IndustrialTheme.AgedBrass);
        closeBtn.Pressed += () => SetOpen(false);
        leftCol.AddChild(closeBtn);

        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(rightCol);

        _chapterTitle = IndustrialTheme.CreateHeaderLabel("", 16, IndustrialTheme.SteelText);
        rightCol.AddChild(_chapterTitle);
        rightCol.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        rightCol.AddChild(scroll);

        _contentList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _contentList.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_contentList);
    }
}
