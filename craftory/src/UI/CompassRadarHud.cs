using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class CompassRadarHud : CanvasLayer
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private PlayerController? _player;
    private WorldTerrainView? _terrain;
    private SimulationRunner? _simRunner;
    private RadarCanvas _canvas = null!;

    public override void _Ready()
    {
        Layer = 4;
        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);
        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty) _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        _canvas = new RadarCanvas { Name = "RadarCanvas", MouseFilter = Control.MouseFilterEnum.Ignore };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_canvas);
    }

    public override void _Process(double delta)
    {
        if (_player == null) return;
        _canvas.PlayerPos = _player.GlobalPosition;
        _canvas.PlayerYaw = _player.Rotation.Y;
        _canvas.Terrain = _terrain;
        _canvas.SimRunner = _simRunner;
        _canvas.QueueRedraw();
    }

    private partial class RadarCanvas : Control
    {
        public Vector3 PlayerPos;
        public float PlayerYaw;
        public WorldTerrainView? Terrain;
        public SimulationRunner? SimRunner;

        private const float RadarRadius = 56.0f;
        private const float RadarRangeMeters = 180.0f;

        public override void _Draw()
        {
            if (Terrain == null) return;
            DrawRadar(new Vector2(Size.X - RadarRadius - 20.0f, RadarRadius + 20.0f));
            DrawCompass(new Vector2(Size.X * 0.5f, 70.0f));
        }

        private void DrawCompass(Vector2 center)
        {
            const float halfW = 152.0f;
            var rect = new Rect2(center.X - halfW, center.Y - 12.0f, halfW * 2.0f, 24.0f);
            Vector2[] poly = IndustrialTheme.BuildChamferPolygon(rect, 6.0f);
            DrawColoredPolygon(poly, new Color(IndustrialTheme.GunmetalBase, 0.90f));

            var closed = new Vector2[poly.Length + 1];
            poly.CopyTo(closed, 0);
            closed[poly.Length] = poly[0];
            DrawPolyline(closed, IndustrialTheme.AgedBrass, 1.4f);

            DrawLine(new Vector2(center.X, rect.Position.Y), new Vector2(center.X, rect.Position.Y + 5.0f), IndustrialTheme.Brass, 1.8f);

            float heading = Mathf.PosMod(-PlayerYaw, Mathf.Tau);
            Font hdrFont = IndustrialTheme.HeaderFont;

            for (int deg = 0; deg < 360; deg += 15)
            {
                float ang = Mathf.DegToRad(deg);
                float diff = Mathf.Wrap(ang - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > 1.22f) continue;

                float x = center.X + (diff / 1.25f) * (halfW - 14.0f);
                bool major = deg % 45 == 0;
                DrawLine(new Vector2(x, rect.End.Y - (major ? 5.0f : 3.0f)), new Vector2(x, rect.End.Y - 1.0f),
                    major ? IndustrialTheme.Brass : IndustrialTheme.MutedText, 1.0f);
            }

            (string lbl, float ang)[] dirs =
            {
                ("N", 0.0f), ("NE", Mathf.Pi * 0.25f), ("E", Mathf.Pi * 0.5f), ("SE", Mathf.Pi * 0.75f),
                ("S", Mathf.Pi), ("SW", Mathf.Pi * 1.25f), ("W", Mathf.Pi * 1.5f), ("NW", Mathf.Pi * 1.75f)
            };

            for (int i = 0; i < dirs.Length; i++)
            {
                float diff = Mathf.Wrap(dirs[i].ang - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > 1.22f) continue;
                float x = center.X + (diff / 1.25f) * (halfW - 14.0f);
                Vector2 sz = hdrFont.GetStringSize(dirs[i].lbl, HorizontalAlignment.Center, -1, 11);
                Color col = dirs[i].lbl == "N" ? IndustrialTheme.SignalWarn : IndustrialTheme.SteelText;
                DrawString(hdrFont, new Vector2(x - sz.X * 0.5f, center.Y + 4.0f), dirs[i].lbl, HorizontalAlignment.Left, -1, 11, col);
            }

            Vector2 toSpawn = new(-PlayerPos.X, -PlayerPos.Z);
            if (toSpawn.LengthSquared() > 16.0f)
            {
                float spawnAng = Mathf.Atan2(toSpawn.X, -toSpawn.Y);
                float diff = Mathf.Wrap(spawnAng - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) <= 1.22f)
                {
                    float x = center.X + (diff / 1.25f) * (halfW - 14.0f);
                    Vector2[] diamond =
                    {
                        new(x, center.Y - 12.0f),
                        new(x + 4.0f, center.Y - 8.0f),
                        new(x, center.Y - 4.0f),
                        new(x - 4.0f, center.Y - 8.0f)
                    };
                    DrawColoredPolygon(diamond, IndustrialTheme.SignalOk);
                }
            }
        }

        private void DrawRadar(Vector2 center)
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

            float cosY = Mathf.Cos(PlayerYaw);
            float sinY = Mathf.Sin(PlayerYaw);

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
            Vector2[] spawnD =
            {
                spawnPt + new Vector2(0, -4.5f), spawnPt + new Vector2(4.5f, 0),
                spawnPt + new Vector2(0, 4.5f), spawnPt + new Vector2(-4.5f, 0)
            };
            DrawColoredPolygon(spawnD, IndustrialTheme.SignalOk);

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

            Vector2[] arrow =
            {
                center + new Vector2(0.0f, -6.5f),
                center + new Vector2(4.5f, 4.5f),
                center + new Vector2(-4.5f, 4.5f)
            };
            DrawColoredPolygon(arrow, IndustrialTheme.Brass);

            var tagRect = new Rect2(center.X - 50.0f, center.Y + RadarRadius + 8.0f, 100.0f, 18.0f);
            Vector2[] tagPoly = IndustrialTheme.BuildChamferPolygon(tagRect, 4.0f);
            DrawColoredPolygon(tagPoly, new Color(IndustrialTheme.GunmetalBase, 0.92f));
            var closed = new Vector2[tagPoly.Length + 1];
            tagPoly.CopyTo(closed, 0);
            closed[tagPoly.Length] = tagPoly[0];
            DrawPolyline(closed, IndustrialTheme.AgedBrass, 1.1f);

            string distTxt = $"SPAWN {Mathf.RoundToInt(new Vector2(PlayerPos.X, PlayerPos.Z).Length()),3}m";
            Font mono = IndustrialTheme.MonoFont;
            Vector2 sz = mono.GetStringSize(distTxt, HorizontalAlignment.Center, -1, 10);
            DrawString(mono, new Vector2(center.X - sz.X * 0.5f, tagRect.Position.Y + 13.0f), distTxt, HorizontalAlignment.Left, -1, 10, IndustrialTheme.SteelText);
        }
    }
}
