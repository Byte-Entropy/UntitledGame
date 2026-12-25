using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * CompassRadarHud
 * Gameplay HUD overlay (Layer 4) rendering a top-center heading compass tape and a top-right
 * rotating circular radar showing mineral deposits, factory machines, and spawn beacon.
 * Splits static chrome (RadarBackdropCanvas) from dynamic blips (RadarCanvas) to minimize redraws.
 */
public partial class CompassRadarHud : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private const float RadarRadius = 56.0f;
    private const float RadarRangeMeters = 180.0f;
    private const float RadarOffsetRight = 20.0f;
    private const float RadarOffsetTop = 20.0f;
    private const float CompassY = 70.0f;
    private const float CompassHalfW = 152.0f;
    private const float CompassHalfH = 12.0f;
    private const float SpawnTagHalfW = 50.0f;
    private const float SpawnTagOffsetY = 8.0f;
    private const float SpawnTagHeight = 18.0f;
    private const float MinMoveDistSq = 0.0004f;
    private const float MinYawDiff = 0.002f;
    private const float MaxRedrawInterval = 0.15f;

    /*
     * Computes the screen-space center of the top-right radar dial for the current viewport size.
     */
    private static Vector2 GetRadarCenter(Vector2 size) => new(size.X - RadarRadius - RadarOffsetRight, RadarRadius + RadarOffsetTop);

    /*
     * Computes the screen-space center of the top-center compass strip for the current viewport size.
     */
    private static Vector2 GetCompassCenter(Vector2 size) => new(size.X * 0.5f, CompassY);

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private RadarBackdropCanvas _backdropCanvas = null!;
    private RadarCanvas _canvas = null!;

    private Vector3 _lastPlayerPos;
    private float _lastPlayerYaw;
    private OreType _lastHighlightedOre;
    private int _lastMachineCount;
    private float _timeSinceRedraw;
    private bool _hasDrawnOnce;

    /*
     * Places the HUD on Layer 4, resolves player/terrain/simulation nodes, and mounts the static
     * backdrop canvas beneath the dynamic blip canvas.
     */
    public override void _Ready()
    {
        // Layer 4 places radar/compass on the primary HUD plane below debug overlay and modal menus.
        Layer = 4;
        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty) _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        _backdropCanvas = new RadarBackdropCanvas { Name = "RadarBackdropCanvas", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _backdropCanvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_backdropCanvas);

        _canvas = new RadarCanvas { Name = "RadarCanvas", MouseFilter = Control.MouseFilterEnum.Ignore };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_canvas);
    }

    /*
     * Polls player position/yaw, scanner highlight, and machine count each frame, triggering a
     * dynamic canvas redraw only when state changes past movement/yaw thresholds or on a 0.15s cap.
     */
    public override void _Process(double delta)
    {
        if (_player == null) return;

        bool hasTerrain = _terrain != null;
        if (_backdropCanvas.Visible != hasTerrain)
        {
            _backdropCanvas.Visible = hasTerrain;
            if (hasTerrain)
            {
                _backdropCanvas.QueueRedraw();
            }
            else if (_hasDrawnOnce)
            {
                _canvas.Terrain = null;
                _hasDrawnOnce = false;
                _canvas.QueueRedraw();
            }
        }
        if (!hasTerrain) return;

        Vector3 pos = _player.GlobalPosition;
        float yaw = _player.Rotation.Y;
        OreType highlightedOre = _terrain!.ActiveHighlightedOre;
        int machineCount = _simRunner != null ? _simRunner.World.Machines.Count : 0;

        _timeSinceRedraw += (float)delta;
        if (_hasDrawnOnce
            && (pos - _lastPlayerPos).LengthSquared() < MinMoveDistSq
            && Mathf.Abs(Mathf.Wrap(yaw - _lastPlayerYaw, -Mathf.Pi, Mathf.Pi)) < MinYawDiff
            && highlightedOre == _lastHighlightedOre
            && machineCount == _lastMachineCount
            && _timeSinceRedraw < MaxRedrawInterval)
        {
            return;
        }

        _canvas.PlayerPos = pos;
        _canvas.PlayerYaw = yaw;
        _canvas.Terrain = _terrain;
        _canvas.SimRunner = _simRunner;
        _canvas.QueueRedraw();

        _lastPlayerPos = pos;
        _lastPlayerYaw = yaw;
        _lastHighlightedOre = highlightedOre;
        _lastMachineCount = machineCount;
        _timeSinceRedraw = 0.0f;
        _hasDrawnOnce = true;
    }

    /*
     * RadarBackdropCanvas
     * Draws the static chamfered compass housing, radar bezel/reticle, and spawn-distance plate.
     * Redrawn only on visibility toggle or viewport resize.
     */
    private partial class RadarBackdropCanvas : Control
    {
        /*
         * Draws both static HUD housings (top-right radar bezel and top-center compass frame).
         */
        public override void _Draw()
        {
            DrawRadarBackdrop(GetRadarCenter(Size));
            DrawCompassBackdrop(GetCompassCenter(Size));
        }

        /*
         * Renders the chamfered gunmetal/brass compass bar frame and top center index tick.
         */
        private void DrawCompassBackdrop(Vector2 center)
        {
            var rect = new Rect2(center.X - CompassHalfW, center.Y - CompassHalfH, CompassHalfW * 2.0f, CompassHalfH * 2.0f);
            Vector2[] poly = IndustrialTheme.BuildChamferPolygon(rect, 6.0f);
            DrawColoredPolygon(poly, new Color(IndustrialTheme.GunmetalBase, 0.90f));

            var closed = new Vector2[poly.Length + 1];
            poly.CopyTo(closed, 0);
            closed[poly.Length] = poly[0];
            DrawPolyline(closed, IndustrialTheme.AgedBrass, 1.4f);

            DrawLine(new Vector2(center.X, rect.Position.Y), new Vector2(center.X, rect.Position.Y + 5.0f), IndustrialTheme.Brass, 1.8f);
        }

        /*
         * Renders the circular radar housing, range rings, crosshairs, 12-hour dial ticks, and
         * bottom spawn-distance nameplate.
         */
        private void DrawRadarBackdrop(Vector2 center)
        {
            DrawCircle(center, RadarRadius + 4.0f, IndustrialTheme.GunmetalRaised);
            DrawArc(center, RadarRadius + 4.0f, 0.0f, Mathf.Tau, 48, IndustrialTheme.GunmetalDark, 1.5f, true);
            DrawCircle(center, RadarRadius, IndustrialTheme.RecessedWell);
            DrawArc(center, RadarRadius, 0.0f, Mathf.Tau, 48, IndustrialTheme.Brass, 1.8f, true);
            DrawArc(center, RadarRadius * 0.5f, 0.0f, Mathf.Tau, 32, new Color(IndustrialTheme.AgedBrass, 0.45f), 1.0f, true);

            DrawLine(center + new Vector2(-RadarRadius + 4, 0), center + new Vector2(RadarRadius - 4, 0), new Color(IndustrialTheme.MutedText, 0.22f), 1.0f);
            DrawLine(center + new Vector2(0, -RadarRadius + 4), center + new Vector2(0, RadarRadius - 4), new Color(IndustrialTheme.MutedText, 0.22f), 1.0f);

            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12.0f) * Mathf.Tau;
                Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                bool card = i % 3 == 0;
                DrawLine(center + dir * (RadarRadius - (card ? 6.0f : 3.5f)), center + dir * RadarRadius,
                    card ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass, card ? 1.6f : 1.0f);
            }

            var tagRect = new Rect2(center.X - SpawnTagHalfW, center.Y + RadarRadius + SpawnTagOffsetY, SpawnTagHalfW * 2.0f, SpawnTagHeight);
            Vector2[] tagPoly = IndustrialTheme.BuildChamferPolygon(tagRect, 4.0f);
            DrawColoredPolygon(tagPoly, new Color(IndustrialTheme.GunmetalBase, 0.92f));
            var closed = new Vector2[tagPoly.Length + 1];
            tagPoly.CopyTo(closed, 0);
            closed[tagPoly.Length] = tagPoly[0];
            DrawPolyline(closed, IndustrialTheme.AgedBrass, 1.1f);
        }
    }

    /*
     * RadarCanvas
     * Draws the dynamic compass ticks/cardinals, rotating radar blips (deposits, machines, spawn),
     * player heading chevron, and spawn distance readout using preallocated polygon buffers.
     */
    private partial class RadarCanvas : Control
    {
        private static readonly (string lbl, float ang)[] CardinalDirs =
        {
            ("N", 0.0f), ("NE", Mathf.Pi * 0.25f), ("E", Mathf.Pi * 0.5f), ("SE", Mathf.Pi * 0.75f),
            ("S", Mathf.Pi), ("SW", Mathf.Pi * 1.25f), ("W", Mathf.Pi * 1.5f), ("NW", Mathf.Pi * 1.75f)
        };

        public Vector3 PlayerPos;
        public float PlayerYaw;
        public WorldTerrainView? Terrain;
        public SimulationRunner? SimRunner;

        private readonly float[] _dirHalfWidths = new float[CardinalDirs.Length];
        private Font? _cachedHdrFont;

        private readonly Vector2[] _compassDiamondBuf = new Vector2[4];
        private readonly Vector2[] _spawnDiamondBuf = new Vector2[4];
        private readonly Vector2[] _arrowBuf = new Vector2[3];

        private Font? _cachedMonoFont;
        private int _lastSpawnDistMeters = int.MinValue;
        private string _cachedSpawnDistText = "";
        private float _cachedSpawnDistHalfW;

        /*
         * Draws the live radar blips and scrolling compass strip when terrain is loaded.
         */
        public override void _Draw()
        {
            if (Terrain == null) return;
            DrawRadar(GetRadarCenter(Size));
            DrawCompass(GetCompassCenter(Size));
        }

        /*
         * Renders degree ticks, cardinal/intercardinal labels, and a green spawn-direction diamond
         * scrolled relative to the player's current yaw heading.
         */
        private void DrawCompass(Vector2 center)
        {
            float heading = Mathf.PosMod(-PlayerYaw, Mathf.Tau);
            Font hdrFont = IndustrialTheme.HeaderFont;
            if (hdrFont != _cachedHdrFont)
            {
                _cachedHdrFont = hdrFont;
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    _dirHalfWidths[i] = hdrFont.GetStringSize(CardinalDirs[i].lbl, HorizontalAlignment.Center, -1, 11).X * 0.5f;
                }
            }

            float bottomY = center.Y + CompassHalfH;
            for (int deg = 0; deg < 360; deg += 15)
            {
                float ang = Mathf.DegToRad(deg);
                float diff = Mathf.Wrap(ang - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > 1.22f) continue;

                float x = center.X + (diff / 1.25f) * (CompassHalfW - 14.0f);
                bool major = deg % 45 == 0;
                DrawLine(new Vector2(x, bottomY - (major ? 5.0f : 3.0f)), new Vector2(x, bottomY - 1.0f),
                    major ? IndustrialTheme.Brass : IndustrialTheme.MutedText, 1.0f);
            }

            for (int i = 0; i < CardinalDirs.Length; i++)
            {
                float diff = Mathf.Wrap(CardinalDirs[i].ang - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > 1.22f) continue;
                float x = center.X + (diff / 1.25f) * (CompassHalfW - 14.0f);
                Color col = i == 0 ? IndustrialTheme.SignalWarn : IndustrialTheme.SteelText;
                DrawString(hdrFont, new Vector2(x - _dirHalfWidths[i], center.Y + 4.0f), CardinalDirs[i].lbl, HorizontalAlignment.Left, -1, 11, col);
            }

            Vector2 toSpawn = new(-PlayerPos.X, -PlayerPos.Z);
            if (toSpawn.LengthSquared() > 16.0f)
            {
                float spawnAng = Mathf.Atan2(toSpawn.X, -toSpawn.Y);
                float diff = Mathf.Wrap(spawnAng - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) <= 1.22f)
                {
                    float x = center.X + (diff / 1.25f) * (CompassHalfW - 14.0f);
                    _compassDiamondBuf[0] = new Vector2(x, center.Y - 12.0f);
                    _compassDiamondBuf[1] = new Vector2(x + 4.0f, center.Y - 8.0f);
                    _compassDiamondBuf[2] = new Vector2(x, center.Y - 4.0f);
                    _compassDiamondBuf[3] = new Vector2(x - 4.0f, center.Y - 8.0f);
                    DrawColoredPolygon(_compassDiamondBuf, IndustrialTheme.SignalOk);
                }
            }
        }

        /*
         * Projects nearby mineral deposits, factory machines, and the spawn origin into player-relative
         * radar coordinates, clamping out-of-range markers to the bezel edge and updating the spawn meter tag.
         */
        private void DrawRadar(Vector2 center)
        {
            float cosY = Mathf.Cos(PlayerYaw);
            float sinY = Mathf.Sin(PlayerYaw);

            // Rotate world XZ delta by player yaw so forward always points up on the radar dial.
            Vector2 WorldToRadar(float wx, float wz)
            {
                float dx = wx - PlayerPos.X;
                float dz = wz - PlayerPos.Z;
                float rx = dx * cosY - dz * sinY;
                float rz = dx * sinY + dz * cosY;
                Vector2 v = new Vector2(rx, rz) * (RadarRadius / RadarRangeMeters);
                if (v.Length() > RadarRadius - 5.0f) v = v.Normalized() * (RadarRadius - 5.0f);
                return center + v;
            }

            Vector2 spawnPt = WorldToRadar(0.0f, 0.0f);
            _spawnDiamondBuf[0] = spawnPt + new Vector2(0, -4.5f);
            _spawnDiamondBuf[1] = spawnPt + new Vector2(4.5f, 0);
            _spawnDiamondBuf[2] = spawnPt + new Vector2(0, 4.5f);
            _spawnDiamondBuf[3] = spawnPt + new Vector2(-4.5f, 0);
            DrawColoredPolygon(_spawnDiamondBuf, IndustrialTheme.SignalOk);

            OreType scanned = Terrain!.ActiveHighlightedOre;
            foreach (MineralDeposit d in Terrain.GetLoadedDeposits())
            {
                float dx = d.WorldX - PlayerPos.X;
                float dz = d.WorldZ - PlayerPos.Z;
                if (dx * dx + dz * dz > RadarRangeMeters * RadarRangeMeters) continue;

                Vector2 pt = WorldToRadar(d.WorldX, d.WorldZ);
                bool isScanned = scanned != OreType.None && d.Ore == scanned;
                var (r, g, b) = ItemCatalog.GetColorRgb(ItemCatalog.FromOre(d.Ore));
                Color col = isScanned ? IndustrialTheme.SignalOk : new Color(r, g, b, 0.85f);
                DrawRect(new Rect2(pt - new Vector2(isScanned ? 3.0f : 1.8f, isScanned ? 3.0f : 1.8f),
                    new Vector2(isScanned ? 6.0f : 3.6f, isScanned ? 6.0f : 3.6f)), col, true);
            }

            if (SimRunner != null)
            {
                foreach (FactoryMachine m in SimRunner.World.Machines.Values)
                {
                    float dx = m.WorldX - PlayerPos.X;
                    float dz = m.WorldZ - PlayerPos.Z;
                    if (dx * dx + dz * dz > RadarRangeMeters * RadarRangeMeters) continue;

                    Vector2 pt = WorldToRadar(m.WorldX, m.WorldZ);
                    Color col = m.State == MachineState.Working ? IndustrialTheme.SignalFluid : IndustrialTheme.SignalSolid;
                    DrawRect(new Rect2(pt - new Vector2(2.2f, 2.2f), new Vector2(4.4f, 4.4f)), col, true);
                }
            }

            _arrowBuf[0] = center + new Vector2(0.0f, -6.5f);
            _arrowBuf[1] = center + new Vector2(4.5f, 4.5f);
            _arrowBuf[2] = center + new Vector2(-4.5f, 4.5f);
            DrawColoredPolygon(_arrowBuf, IndustrialTheme.Brass);

            int distMeters = Mathf.RoundToInt(new Vector2(PlayerPos.X, PlayerPos.Z).Length());
            Font mono = IndustrialTheme.MonoFont;
            if (distMeters != _lastSpawnDistMeters || mono != _cachedMonoFont)
            {
                _lastSpawnDistMeters = distMeters;
                _cachedMonoFont = mono;
                _cachedSpawnDistText = $"SPAWN {distMeters,3}m";
                _cachedSpawnDistHalfW = mono.GetStringSize(_cachedSpawnDistText, HorizontalAlignment.Center, -1, 10).X * 0.5f;
            }
            DrawString(mono, new Vector2(center.X - _cachedSpawnDistHalfW, center.Y + RadarRadius + SpawnTagOffsetY + 13.0f), _cachedSpawnDistText, HorizontalAlignment.Left, -1, 10, IndustrialTheme.SteelText);
        }
    }
}
