using System.Collections.Generic;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * WorldMapMenu
 * Modal fog-of-war survey map ([M], Layer 9) that incrementally discovers terrain chunks around
 * the player, caches 6x6 biome/elevation color tiles per chunk, and renders an interactive
 * pan/zoom map of terrain, mineral deposits, factory machines, spawn, and player heading.
 */
public partial class WorldMapMenu : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private const int DiscoveryRadiusChunks = 2;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;

    private Control _root = null!;
    private MapCanvas _mapCanvas = null!;
    private Label _footerLabel = null!;
    private bool _isOpen;

    private int _lastPlayerCx = int.MinValue;
    private int _lastPlayerCz = int.MinValue;
    private readonly Dictionary<(int cx, int cz), Color[,]> _discoveredChunkTiles = new();

    public bool IsOpen => _isOpen;

    /*
     * Serializes all discovered chunk coordinates as "cx,cz" strings for SaveManager persistence.
     */
    public List<string> ExportDiscoveredChunks()
    {
        var list = new List<string>(_discoveredChunkTiles.Count);
        foreach (var key in _discoveredChunkTiles.Keys)
        {
            list.Add($"{key.cx},{key.cz}");
        }
        return list;
    }

    /*
     * Restores previously discovered chunk coordinates from a save file and re-bakes their 6x6
     * biome/water map tiles from InfiniteWorldGenerator.
     */
    public void ImportDiscoveredChunks(List<string>? chunks)
    {
        _discoveredChunkTiles.Clear();
        _lastPlayerCx = int.MinValue;
        _lastPlayerCz = int.MinValue;
        if (chunks == null || _terrain?.Generator == null) return;

        float chunkSpan = _terrain.ChunkSize * _terrain.TileSize;
        for (int i = 0; i < chunks.Count; i++)
        {
            string[] parts = chunks[i].Split(',');
            if (parts.Length == 2 && int.TryParse(parts[0], out int cx) && int.TryParse(parts[1], out int cz))
            {
                BakeSingleChunkTile(cx, cz, chunkSpan);
            }
        }
        _mapCanvas?.QueueRedraw();
    }

    /*
     * Samples a 6x6 biome and water-level grid for chunk (cx, cz) and caches it in _discoveredChunkTiles.
     */
    private void BakeSingleChunkTile(int cx, int cz, float chunkSpan)
    {
        if (_terrain?.Generator == null) return;
        var key = (cx, cz);
        if (_discoveredChunkTiles.ContainsKey(key)) return;

        InfiniteWorldGenerator gen = _terrain.Generator;
        const int res = 6;
        var grid = new Color[res, res];
        float baseX = cx * chunkSpan;
        float baseZ = cz * chunkSpan;
        float step = chunkSpan / res;

        for (int gz = 0; gz < res; gz++)
        {
            for (int gx = 0; gx < res; gx++)
            {
                float wx = baseX + (gx + 0.5f) * step;
                float wz = baseZ + (gz + 0.5f) * step;
                float h = gen.SampleHeight(wx, wz);
                if (h < gen.WaterLevel)
                {
                    grid[gx, gz] = new Color(0.18f, 0.44f, 0.48f);
                }
                else
                {
                    TerrainBiome b = gen.SampleBiome(wx, wz).Biome;
                    grid[gx, gz] = b switch
                    {
                        TerrainBiome.Plains => new Color(0.28f, 0.44f, 0.28f),
                        TerrainBiome.Mountains => new Color(0.46f, 0.48f, 0.52f),
                        TerrainBiome.SaltFlats => new Color(0.68f, 0.64f, 0.52f),
                        _ => new Color(0.42f, 0.24f, 0.20f)
                    };
                }
            }
        }
        _discoveredChunkTiles[key] = grid;
    }

    /*
     * Places the map on Layer 9, resolves player/terrain/simulation nodes, builds the modal UI,
     * and starts closed.
     */
    public override void _Ready()
    {
        // Layer 9 sits above HUD and standard modals (Layer 8) and below PauseMenu (Layer 10).
        Layer = 9;
        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty) _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        BuildUi();
        SetOpen(false);
    }

    /*
     * Toggles the world map on [M] when unpaused and no other modal menu is open on UiMenuStack.
     */
    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.M)
        {
            if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;
            SetOpen(!_isOpen);
            GetViewport().SetInputAsHandled();
        }
    }

    /*
     * Tracks the player's current chunk to trigger fog-of-war discovery when crossing chunk borders,
     * and while open refreshes player telemetry and queues a MapCanvas redraw each frame.
     */
    public override void _Process(double delta)
    {
        if (_player == null || _terrain?.Generator == null) return;

        float chunkSpan = _terrain.ChunkSize * _terrain.TileSize;
        int pcx = Mathf.FloorToInt(_player.GlobalPosition.X / chunkSpan);
        int pcz = Mathf.FloorToInt(_player.GlobalPosition.Z / chunkSpan);

        if (pcx != _lastPlayerCx || pcz != _lastPlayerCz)
        {
            _lastPlayerCx = pcx;
            _lastPlayerCz = pcz;
            DiscoverAround(pcx, pcz, chunkSpan);
        }

        if (_isOpen)
        {
            _mapCanvas.PlayerPos = _player.GlobalPosition;
            _mapCanvas.PlayerYaw = _player.Rotation.Y;
            _mapCanvas.ChunkSpan = chunkSpan;
            _mapCanvas.QueueRedraw();
            _footerLabel.Text =
                $"POS: {_player.GlobalPosition.X,6:F1}, {_player.GlobalPosition.Z,6:F1}   |   " +
                $"CHUNK: ({pcx}, {pcz})   |   DISCOVERED: {_discoveredChunkTiles.Count}   |   " +
                $"BIOME: {_player.CurrentBiome.ToString().ToUpperInvariant()}";
        }
    }

    /*
     * Reveals and bakes height-shaded 6x6 biome tiles for all undiscovered chunks within
     * DiscoveryRadiusChunks of (centerCx, centerCz).
     */
    private void DiscoverAround(int centerCx, int centerCz, float chunkSpan)
    {
        if (_terrain?.Generator == null) return;
        InfiniteWorldGenerator gen = _terrain.Generator;
        const int res = 6;

        for (int dz = -DiscoveryRadiusChunks; dz <= DiscoveryRadiusChunks; dz++)
        {
            for (int dx = -DiscoveryRadiusChunks; dx <= DiscoveryRadiusChunks; dx++)
            {
                if (dx * dx + dz * dz > DiscoveryRadiusChunks * DiscoveryRadiusChunks + 1) continue;
                var key = (centerCx + dx, centerCz + dz);
                if (_discoveredChunkTiles.ContainsKey(key)) continue;

                var grid = new Color[res, res];
                float baseX = key.Item1 * chunkSpan;
                float baseZ = key.Item2 * chunkSpan;
                float step = chunkSpan / res;

                for (int gz = 0; gz < res; gz++)
                {
                    for (int gx = 0; gx < res; gx++)
                    {
                        float wx = baseX + (gx + 0.5f) * step;
                        float wz = baseZ + (gz + 0.5f) * step;
                        float h = gen.SampleHeight(wx, wz);
                        if (h < gen.WaterLevel)
                        {
                            grid[gx, gz] = new Color(0.18f, 0.44f, 0.48f);
                        }
                        else
                        {
                            TerrainBiome b = gen.SampleBiome(wx, wz).Biome;
                            float shade = Mathf.Clamp(0.84f + h * 0.015f, 0.72f, 1.18f);
                            Color baseCol = b switch
                            {
                                TerrainBiome.Mountains => new Color(0.40f, 0.43f, 0.45f),
                                TerrainBiome.SaltFlats => new Color(0.68f, 0.65f, 0.54f),
                                TerrainBiome.Volcanic => new Color(0.32f, 0.24f, 0.22f),
                                _ => new Color(0.30f, 0.44f, 0.26f)
                            };
                            grid[gx, gz] = baseCol * shade;
                        }
                    }
                }
                _discoveredChunkTiles[key] = grid;
            }
        }
    }

    /*
     * Shows or hides the map modal, recenters on the player when opened, and syncs with UiMenuStack.
     */
    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        if (open)
        {
            if (_player != null) _mapCanvas.CenterOn(_player.GlobalPosition);
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    /*
     * Builds the dimmed backdrop, CutCornerPanel frame, header controls (Center Player / Close),
     * recessed MapCanvas well, and telemetry footer label.
     */
    private void BuildUi()
    {
        _root = new Control { Name = "WorldMapRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.70f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var plate = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 20,
            PaddingV = 16,
            CustomMinimumSize = new Vector2(860, 580)
        };
        center.AddChild(plate);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 8);
        plate.AddContent(vb);

        var hdrRow = new HBoxContainer();
        Label title = IndustrialTheme.CreateHeaderLabel("WORLD SURVEY MAP [M]  ·  2-CHUNK RECON RADIUS", 17, IndustrialTheme.Brass);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        hdrRow.AddChild(title);

        var recenterBtn = new Button { Text = "CENTER PLAYER", CustomMinimumSize = new Vector2(130, 30) };
        IndustrialTheme.StyleIndustrialButton(recenterBtn, IndustrialTheme.SignalFluid);
        recenterBtn.Pressed += () => { if (_player != null) _mapCanvas.CenterOn(_player.GlobalPosition); };
        hdrRow.AddChild(recenterBtn);

        var closeBtn = new Button { Text = "CLOSE [M]", CustomMinimumSize = new Vector2(100, 30) };
        IndustrialTheme.StyleIndustrialButton(closeBtn);
        closeBtn.Pressed += () => SetOpen(false);
        hdrRow.AddChild(closeBtn);
        vb.AddChild(hdrRow);

        vb.AddChild(IndustrialTheme.CreateBrassRule(1.0f));

        var mapWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            IsRecessed = true,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 4,
            PaddingV = 4,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        vb.AddChild(mapWell);

        _mapCanvas = new MapCanvas
        {
            DiscoveredChunks = _discoveredChunkTiles,
            Terrain = _terrain,
            SimRunner = _simRunner,
            ClipContents = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        mapWell.AddContent(_mapCanvas);

        _footerLabel = IndustrialTheme.CreateMonoLabel("DRAG TO PAN  |  SCROLL TO ZOOM", 11, IndustrialTheme.SteelText);
        vb.AddChild(_footerLabel);
    }

    /*
     * MapCanvas
     * Custom-drawn pan/zoom viewport rendering discovered terrain chunks, spawn diamond,
     * mineral deposits (highlighting scanned ore), factory machines, and the player heading arrow.
     */
    private partial class MapCanvas : Control
    {
        public Dictionary<(int cx, int cz), Color[,]> DiscoveredChunks = null!;
        public WorldTerrainView? Terrain;
        public SimulationRunner? SimRunner;
        public Vector3 PlayerPos;
        public float PlayerYaw;
        public float ChunkSpan = 80.0f;

        private Vector2 _camWorldXZ = Vector2.Zero;
        private float _pixelsPerMeter = 0.85f;
        private bool _dragging;

        /*
         * Centers the map camera on the given world XZ position and queues a redraw.
         */
        public void CenterOn(Vector3 worldPos)
        {
            _camWorldXZ = new Vector2(worldPos.X, worldPos.Z);
            QueueRedraw();
        }

        /*
         * Handles left-mouse drag panning and scroll-wheel zooming clamped to [0.25..3.0] px/m.
         */
        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    _dragging = mb.Pressed;
                    AcceptEvent();
                }
                else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp)
                {
                    _pixelsPerMeter = Mathf.Clamp(_pixelsPerMeter * 1.18f, 0.25f, 3.0f);
                    QueueRedraw();
                    AcceptEvent();
                }
                else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown)
                {
                    _pixelsPerMeter = Mathf.Clamp(_pixelsPerMeter / 1.18f, 0.25f, 3.0f);
                    QueueRedraw();
                    AcceptEvent();
                }
            }
            else if (@event is InputEventMouseMotion mm && _dragging)
            {
                _camWorldXZ -= mm.Relative / _pixelsPerMeter;
                QueueRedraw();
                AcceptEvent();
            }
        }

        /*
         * Draws visible discovered chunk tiles, grid lines, spawn beacon, discovered mineral deposits,
         * factory machine squares, and the directional player triangle.
         */
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), IndustrialTheme.GunmetalDark, true);
            Vector2 mid = Size * 0.5f;

            Vector2 WorldToScreen(float wx, float wz) => mid + (new Vector2(wx, wz) - _camWorldXZ) * _pixelsPerMeter;

            float chunkPx = ChunkSpan * _pixelsPerMeter;
            foreach (var kvp in DiscoveredChunks)
            {
                Color[,] grid = kvp.Value;
                int res = grid.GetLength(0);
                float baseX = kvp.Key.cx * ChunkSpan;
                float baseZ = kvp.Key.cz * ChunkSpan;
                Vector2 topLeft = WorldToScreen(baseX, baseZ);

                if (topLeft.X + chunkPx < 0 || topLeft.X > Size.X || topLeft.Y + chunkPx < 0 || topLeft.Y > Size.Y)
                    continue;

                float cellPx = chunkPx / res;
                for (int gz = 0; gz < res; gz++)
                {
                    for (int gx = 0; gx < res; gx++)
                    {
                        DrawRect(new Rect2(topLeft.X + gx * cellPx, topLeft.Y + gz * cellPx, cellPx + 0.6f, cellPx + 0.6f), grid[gx, gz], true);
                    }
                }
                DrawRect(new Rect2(topLeft, new Vector2(chunkPx, chunkPx)), new Color(IndustrialTheme.AgedBrass, 0.22f), false, 1.0f);
            }

            Vector2 spawnPt = WorldToScreen(0.0f, 0.0f);
            Vector2[] sd =
            {
                spawnPt + new Vector2(0, -6), spawnPt + new Vector2(6, 0),
                spawnPt + new Vector2(0, 6), spawnPt + new Vector2(-6, 0)
            };
            DrawColoredPolygon(sd, IndustrialTheme.SignalOk);

            if (Terrain != null)
            {
                OreType scanned = Terrain.ActiveHighlightedOre;
                foreach (MineralDeposit d in Terrain.GetLoadedDeposits())
                {
                    int dcx = Mathf.FloorToInt(d.WorldX / ChunkSpan);
                    int dcz = Mathf.FloorToInt(d.WorldZ / ChunkSpan);
                    if (!DiscoveredChunks.ContainsKey((dcx, dcz))) continue;

                    Vector2 pt = WorldToScreen(d.WorldX, d.WorldZ);
                    bool isScan = scanned != OreType.None && d.Ore == scanned;
                    var (r, g, b) = ItemCatalog.GetColorRgb(ItemCatalog.FromOre(d.Ore));
                    DrawCircle(pt, isScan ? 5.0f : 3.0f, isScan ? IndustrialTheme.SignalOk : new Color(r, g, b));
                    if (isScan) DrawArc(pt, 8.0f, 0.0f, Mathf.Tau, 16, IndustrialTheme.Brass, 1.5f, true);
                }
            }

            if (SimRunner != null)
            {
                foreach (FactoryMachine m in SimRunner.World.Machines.Values)
                {
                    Vector2 pt = WorldToScreen(m.WorldX, m.WorldZ);
                    Color col = m.State == MachineState.Working ? IndustrialTheme.SignalFluid : IndustrialTheme.SignalSolid;
                    DrawRect(new Rect2(pt - new Vector2(3, 3), new Vector2(6, 6)), col, true);
                }
            }

            Vector2 pPt = WorldToScreen(PlayerPos.X, PlayerPos.Z);
            Vector2 fwd = new(-Mathf.Sin(PlayerYaw), -Mathf.Cos(PlayerYaw));
            Vector2 right = new(-fwd.Y, fwd.X);
            Vector2[] pTri =
            {
                pPt + fwd * 8.0f,
                pPt - fwd * 5.0f + right * 5.5f,
                pPt - fwd * 5.0f - right * 5.5f
            };
            DrawColoredPolygon(pTri, IndustrialTheme.Brass);
        }
    }
}
