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
            Font font = ThemeDB.FallbackFont;
            DrawRadar(new Vector2(Size.X - RadarRadius - 18.0f, RadarRadius + 18.0f), font);
            DrawCompass(new Vector2(Size.X * 0.5f, 22.0f), font);
        }

        private void DrawCompass(Vector2 center, Font font)
        {
            const float halfW = 148.0f;
            var bg = new Rect2(center.X - halfW, center.Y - 12.0f, halfW * 2.0f, 24.0f);
            DrawRect(bg, new Color(0.06f, 0.08f, 0.08f, 0.74f), true);
            DrawRect(bg, new Color(0.32f, 0.42f, 0.38f, 0.88f), false, 1.2f);

            float heading = Mathf.PosMod(-PlayerYaw, Mathf.Tau);
            (string lbl, float ang)[] dirs =
            {
                ("N", 0.0f), ("NE", Mathf.Pi * 0.25f), ("E", Mathf.Pi * 0.5f), ("SE", Mathf.Pi * 0.75f),
                ("S", Mathf.Pi), ("SW", Mathf.Pi * 1.25f), ("W", Mathf.Pi * 1.5f), ("NW", Mathf.Pi * 1.75f)
            };

            for (int i = 0; i < dirs.Length; i++)
            {
                float diff = Mathf.Wrap(dirs[i].ang - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > 1.25f) continue;
                float x = center.X + (diff / 1.25f) * (halfW - 16.0f);
                Vector2 sz = font.GetStringSize(dirs[i].lbl, HorizontalAlignment.Center, -1, 11);
                Color col = dirs[i].lbl == "N" ? new Color(0.96f, 0.48f, 0.42f) : new Color(0.84f, 0.90f, 0.86f);
                DrawString(font, new Vector2(x - sz.X * 0.5f, center.Y + 4.0f), dirs[i].lbl, HorizontalAlignment.Left, -1, 11, col);
            }

            Vector2 toSpawn = new(-PlayerPos.X, -PlayerPos.Z);
            if (toSpawn.LengthSquared() > 16.0f)
            {
                float spawnAng = Mathf.Atan2(toSpawn.X, -toSpawn.Y);
                float diff = Mathf.Wrap(spawnAng - heading, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) <= 1.25f)
                {
                    float x = center.X + (diff / 1.25f) * (halfW - 14.0f);
                    DrawCircle(new Vector2(x, center.Y - 9.0f), 3.5f, new Color(0.36f, 0.94f, 0.54f));
                }
            }
        }

        private void DrawRadar(Vector2 center, Font font)
        {
            DrawCircle(center, RadarRadius, new Color(0.06f, 0.08f, 0.08f, 0.78f));
            DrawArc(center, RadarRadius, 0.0f, Mathf.Tau, 40, new Color(0.34f, 0.46f, 0.40f, 0.92f), 1.6f, true);
            DrawArc(center, RadarRadius * 0.5f, 0.0f, Mathf.Tau, 28, new Color(0.22f, 0.30f, 0.28f, 0.55f), 1.0f, true);

            float cosY = Mathf.Cos(PlayerYaw);
            float sinY = Mathf.Sin(PlayerYaw);

            Vector2 WorldToRadar(float wx, float wz)
            {
                float dx = wx - PlayerPos.X;
                float dz = wz - PlayerPos.Z;
                float rx = dx * cosY - dz * sinY;
                float rz = dx * sinY + dz * cosY;
                Vector2 v = new Vector2(rx, rz) * (RadarRadius / RadarRangeMeters);
                if (v.Length() > RadarRadius - 4.0f) v = v.Normalized() * (RadarRadius - 4.0f);
                return center + v;
            }

            Vector2 spawnPt = WorldToRadar(0.0f, 0.0f);
            DrawCircle(spawnPt, 4.2f, new Color(0.34f, 0.94f, 0.54f));

            OreType scanned = Terrain!.ActiveHighlightedOre;
            foreach (MineralDeposit d in Terrain.GetLoadedDeposits())
            {
                float dx = d.WorldX - PlayerPos.X;
                float dz = d.WorldZ - PlayerPos.Z;
                if (dx * dx + dz * dz > RadarRangeMeters * RadarRangeMeters) continue;

                Vector2 pt = WorldToRadar(d.WorldX, d.WorldZ);
                bool isScanned = scanned != OreType.None && d.Ore == scanned;
                var (r, g, b) = ItemCatalog.GetColorRgb(ItemCatalog.FromOre(d.Ore));
                Color col = isScanned ? new Color(0.38f, 1.0f, 0.52f) : new Color(r, g, b, 0.85f);
                DrawCircle(pt, isScanned ? 3.8f : 2.2f, col);
            }

            if (SimRunner != null)
            {
                foreach (FactoryMachine m in SimRunner.World.Machines.Values)
                {
                    float dx = m.WorldX - PlayerPos.X;
                    float dz = m.WorldZ - PlayerPos.Z;
                    if (dx * dx + dz * dz > RadarRangeMeters * RadarRangeMeters) continue;

                    Vector2 pt = WorldToRadar(m.WorldX, m.WorldZ);
                    Color col = m.State == MachineState.Working
                        ? new Color(0.34f, 0.86f, 0.98f)
                        : new Color(0.92f, 0.62f, 0.24f);
                    DrawRect(new Rect2(pt - new Vector2(2.0f, 2.0f), new Vector2(4.0f, 4.0f)), col, true);
                }
            }

            Vector2[] arrow =
            {
                center + new Vector2(0.0f, -6.0f),
                center + new Vector2(4.5f, 4.5f),
                center + new Vector2(-4.5f, 4.5f)
            };
            DrawColoredPolygon(arrow, Colors.White);

            string distTxt = $"Spawn: {Mathf.RoundToInt(new Vector2(PlayerPos.X, PlayerPos.Z).Length())}m";
            Vector2 sz = font.GetStringSize(distTxt, HorizontalAlignment.Center, -1, 10);
            DrawString(font, new Vector2(center.X - sz.X * 0.5f, center.Y + RadarRadius + 14.0f), distTxt, HorizontalAlignment.Left, -1, 10, new Color(0.76f, 0.84f, 0.80f));
        }
    }
}
