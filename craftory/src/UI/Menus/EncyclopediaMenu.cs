using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * EncyclopediaMenu
 * Modal Field Guide ([H], Layer 9) presenting Era milestone submission, an interactive
 * materials/recipes SVG flowchart browser, power grid diagrams, and mineral/suit schematics.
 * Respects ProgressionState era visibility unless SandboxUnlockAll is enabled.
 */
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
    private ItemId? _selectedMaterial;

    private static readonly (string tab, string title)[] Chapters =
    {
        ("MILESTONES", "ERA MILESTONE HUB & PROGRESSION"),
        ("MATERIALS", "MATERIALS, MACHINES & REACTION SCHEMATICS"),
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

    /*
     * Places the Field Guide on Layer 9, resolves SimulationRunner and PlayerController,
     * builds the chapter/scroll layout, initializes chapter 0, and starts closed.
     */
    public override void _Ready()
    {
        // Layer 9 sits above gameplay HUD and standard modals, below PauseMenu (Layer 10).
        Layer = 9;
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<PlayerController>(PlayerPath);

        BuildUi();
        SelectChapter(0);
        SetOpen(false);
    }

    /*
     * Toggles the Field Guide on the Encyclopedia keybind ([H]) when unpaused and no other modal
     * menu is open on UiMenuStack.
     */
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

    /*
     * Shows or hides the encyclopedia modal, registers/unregisters with UiMenuStack, and refreshes
     * progression-gated chapter tabs and active chapter content when opened.
     */
    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (open)
        {
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
            RefreshTabVisibility();
            SelectChapter(_activeTab);
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private int MaxVisibleEra => _simRunner == null || _simRunner.World.Progression.SandboxUnlockAll
        ? 4
        : _simRunner.World.Progression.CurrentEra;

    /*
     * Shows or hides Era-gated chapter tabs (indices 2..7) based on MaxVisibleEra and falls back
     * to the Milestones tab if the active tab becomes hidden.
     */
    private void RefreshTabVisibility()
    {
        int maxEra = MaxVisibleEra;
        for (int i = 0; i < _tabButtons.Count; i++)
        {
            bool visible = true;
            if (i >= 2 && i <= 6) visible = (i - 2) <= maxEra;
            else if (i == 7) visible = maxEra >= 1;
            _tabButtons[i].Visible = visible;
        }
        if (_activeTab < _tabButtons.Count && !_tabButtons[_activeTab].Visible) _activeTab = 0;
    }

    /*
     * Switches to the specified chapter index, highlights its tab button, clears previous content,
     * and populates the scroll body (Milestones, Materials browser, Era filter, Power, or Minerals).
     */
    private void SelectChapter(int index)
    {
        if (index < 0 || index >= Chapters.Length) return;
        RefreshTabVisibility();
        if (index < _tabButtons.Count && !_tabButtons[index].Visible) index = 0;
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
        else if (index == 1)
        {
            BuildMaterialsBrowserView(filterEra: null);
        }
        else if (index >= 2 && index <= 6)
        {
            BuildMaterialsBrowserView(filterEra: index - 2);
        }
        else if (index == 7)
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
                "• OPTICAL LASER RELAY: Transmits high MW across 250m+ ravines and ridges (requires clear LOS).\n" +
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
                "• ERA 1: Wall-Running (Mo-Lube + Brass) & Copper-Wire Grapple Hook (RMB).\n" +
                "• ERA 2: Titanium Mag-Boots (vertical metal wall-run + frictionless belt surfing).\n" +
                "• ERA 3: Optical Prism Suit (RMB zip-line on active laser beams + Double-Shift Blink).\n" +
                "• ERA 4: Personal Rift Gun (momentum-preserving paired Portal Gates).");
        }
    }

    /*
     * Collects all unlocked recipe items grouped by Era, renders the selected material's detail card,
     * and displays clickable 3-column item buttons filtered optionally to a single Era.
     */
    private void BuildMaterialsBrowserView(int? filterEra)
    {
        AddSvgTexture("legend", SvgFlowchartBuilder.BuildLegendSvgTexture);

        var itemsByEra = new Dictionary<int, List<ItemId>>();
        for (int e = 0; e <= 4; e++) itemsByEra[e] = new List<ItemId>();

        void AddItemToEra(int era, ItemId id)
        {
            if (id == ItemId.None) return;
            for (int e = 0; e <= 4; e++)
            {
                if (itemsByEra[e].Contains(id)) return;
            }
            itemsByEra[Mathf.Clamp(era, 0, 4)].Add(id);
        }

        int maxEra = MaxVisibleEra;
        for (int i = 0; i < RecipeCatalog.All.Count; i++)
        {
            RecipeDef r = RecipeCatalog.All[i];
            if (r.Era > maxEra) continue;
            for (int k = 0; k < r.Outputs.Length; k++) AddItemToEra(r.Era, r.Outputs[k].Item);
            for (int k = 0; k < r.Inputs.Length; k++) AddItemToEra(r.Era, r.Inputs[k].Item);
        }

        if (_selectedMaterial.HasValue)
        {
            bool validInFilter = !filterEra.HasValue || itemsByEra[filterEra.Value].Contains(_selectedMaterial.Value);
            if (!validInFilter) _selectedMaterial = null;
        }
        if (!_selectedMaterial.HasValue)
        {
            int seedEra = filterEra ?? 0;
            if (itemsByEra[seedEra].Count > 0) _selectedMaterial = itemsByEra[seedEra][0];
        }

        if (_selectedMaterial.HasValue)
        {
            BuildMaterialDetailCard(_selectedMaterial.Value);
        }

        int startEra = filterEra ?? 0;
        int endEra = filterEra ?? maxEra;
        for (int e = startEra; e <= endEra; e++)
        {
            List<ItemId> list = itemsByEra[e];
            if (list.Count == 0) continue;

            _contentList.AddChild(IndustrialTheme.CreateHeaderLabel($"ERA {e} MATERIALS & PRODUCTS — CLICK TO INSPECT SCHEMATIC", 12, IndustrialTheme.Brass));

            var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            _contentList.AddChild(grid);

            for (int i = 0; i < list.Count; i++)
            {
                ItemId item = list[i];
                bool selected = _selectedMaterial == item;
                var btn = new Button
                {
                    Text = ItemCatalog.GetDisplayName(item).ToUpperInvariant(),
                    Icon = GetItemThumb(item),
                    ExpandIcon = false,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 38),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                IndustrialTheme.StyleIndustrialButton(btn, selected ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);
                btn.AddThemeColorOverride("font_color", selected ? IndustrialTheme.Brass : IndustrialTheme.SteelText);
                btn.Pressed += () =>
                {
                    _selectedMaterial = item;
                    Craftory.Audio.IndustrialAudioManager.PlayUiClick();
                    SelectChapter(_activeTab);
                };
                grid.AddChild(btn);
            }
        }
    }

    /*
     * Renders a recessed detail card for the selected ItemId with its thumbnail, transport type,
     * raw source hint, cached SVG recipe/extraction flowcharts, and clickable "Used In" cross-links.
     */
    private void BuildMaterialDetailCard(ItemId item)
    {
        var well = new CutCornerPanel
        {
            Chamfer = 7.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.Brass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 10,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 8);
        well.AddContent(vb);

        var hdr = new HBoxContainer();
        hdr.AddThemeConstantOverride("separation", 10);
        hdr.AddChild(new TextureRect
        {
            Texture = GetItemThumb(item, 48),
            CustomMinimumSize = new Vector2(48, 48),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        });

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddChild(IndustrialTheme.CreateHeaderLabel(ItemCatalog.GetDisplayName(item).ToUpperInvariant(), 16, IndustrialTheme.Brass));
        string kindTag = ItemCatalog.IsFluid(item) ? "FLUID · TRANSPORT VIA PIPE" : "SOLID · TRANSPORT VIA CONVEYOR BELT";
        string oreSrc = GetRawSourceHint(item);
        titleCol.AddChild(IndustrialTheme.CreateMonoLabel(string.IsNullOrEmpty(oreSrc) ? kindTag : $"{kindTag}  |  {oreSrc}", 11, IndustrialTheme.MutedText));
        hdr.AddChild(titleCol);
        vb.AddChild(hdr);
        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        int maxEra = MaxVisibleEra;
        var madeIn = new List<RecipeDef>();
        var usedIn = new List<RecipeDef>();
        for (int i = 0; i < RecipeCatalog.All.Count; i++)
        {
            RecipeDef r = RecipeCatalog.All[i];
            if (r.Era > maxEra) continue;
            for (int k = 0; k < r.Outputs.Length; k++)
            {
                if (r.Outputs[k].Item == item) { madeIn.Add(r); break; }
            }
            for (int k = 0; k < r.Inputs.Length; k++)
            {
                if (r.Inputs[k].Item == item) { usedIn.Add(r); break; }
            }
        }

        vb.AddChild(IndustrialTheme.CreateHeaderLabel("PRODUCED BY (INPUTS → MACHINE → OUTPUTS)", 11, IndustrialTheme.SignalOk));
        if (madeIn.Count > 0)
        {
            for (int i = 0; i < madeIn.Count; i++)
            {
                RecipeDef rec = madeIn[i];
                string key = $"recipe_{rec.Id}";
                if (!_svgCache.TryGetValue(key, out ImageTexture? tex))
                {
                    tex = SvgFlowchartBuilder.BuildRecipeSvgTexture(rec);
                    _svgCache[key] = tex;
                }
                if (tex != null)
                {
                    vb.AddChild(new TextureRect
                    {
                        Texture = tex,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
                        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                    });
                }
            }
        }
        else
        {
            string extKey = $"extract_{item}";
            if (!_svgCache.TryGetValue(extKey, out ImageTexture? extTex))
            {
                bool isFluid = ItemCatalog.IsFluid(item);
                string src = isFluid ? "SHORELINE LAKE" : "MINERAL DEPOSIT";
                MachineKind mach = isFluid ? MachineKind.WaterPump : MachineKind.SteamMiner;
                extTex = SvgFlowchartBuilder.BuildExtractionSvgTexture(item, src, mach);
                _svgCache[extKey] = extTex;
            }
            if (extTex != null)
            {
                vb.AddChild(new TextureRect
                {
                    Texture = extTex,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                });
            }
        }

        if (usedIn.Count > 0)
        {
            vb.AddChild(IndustrialTheme.CreateHeaderLabel("USED AS INPUT IN:", 11, IndustrialTheme.SignalSolid));
            var useRow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            useRow.AddThemeConstantOverride("h_separation", 6);
            useRow.AddThemeConstantOverride("v_separation", 6);
            for (int i = 0; i < usedIn.Count; i++)
            {
                RecipeDef u = usedIn[i];
                ItemId targetOut = u.Outputs.Length > 0 ? u.Outputs[0].Item : ItemId.None;
                var uBtn = new Button
                {
                    Text = $"ERA {u.Era}: {u.Title.ToUpperInvariant()} ({MachineInspectorMenu.FormatMachineTitle(u.Machine)})",
                    CustomMinimumSize = new Vector2(0, 26)
                };
                IndustrialTheme.StyleIndustrialButton(uBtn, IndustrialTheme.AgedBrass);
                uBtn.Pressed += () =>
                {
                    if (targetOut != ItemId.None)
                    {
                        _selectedMaterial = targetOut;
                        _activeTab = 1;
                        Craftory.Audio.IndustrialAudioManager.PlayUiClick();
                        SelectChapter(1);
                    }
                };
                useRow.AddChild(uBtn);
            }
            vb.AddChild(useRow);
        }

        _contentList.AddChild(well);
    }

    /*
     * Returns a cached SVG thumbnail ImageTexture for the given ItemId at the requested pixel size.
     */
    private ImageTexture? GetItemThumb(ItemId item, int size = 28)
    {
        string key = $"thumb_{item}_{size}";
        if (!_svgCache.TryGetValue(key, out ImageTexture? tex))
        {
            tex = SvgFlowchartBuilder.BuildItemThumbnailSvgTexture(item, size);
            _svgCache[key] = tex;
        }
        return tex;
    }

    /*
     * Returns the raw deposit biome or shoreline pump source hint for naturally harvested items,
     * or an empty string for crafted intermediates.
     */
    private static string GetRawSourceHint(ItemId item)
    {
        for (int i = 0; i < MineralSchematics.Length; i++)
        {
            if (MineralSchematics[i].ore == item) return $"RAW DEPOSIT · {MineralSchematics[i].biome.ToUpperInvariant()}";
        }
        if (item == ItemId.FreshWater) return "SHORELINE WATER PUMP (PLAINS / MOUNTAINS)";
        if (item == ItemId.Brine) return "SHORELINE WATER PUMP (SALT FLATS)";
        return "";
    }

    /*
     * Builds the Era Milestone submission panel showing required items from PlayerController,
     * an Advance Era button that consumes items and mutates ProgressionState, and the Sandbox toggle.
     */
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

    /*
     * Fetches or generates a cached SVG ImageTexture via builder and appends it as a full-width
     * TextureRect in _contentList.
     */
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

    /*
     * Appends a recessed CutCornerPanel text card with a brass heading and word-wrapped monospace body.
     */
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

    /*
     * Constructs the modal backdrop, centered CutCornerPanel book frame, left chapter navigation column,
     * and right scrollable content viewport.
     */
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
