using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * MineralScannerMenu
 * Radial mineral scanner wheel ([V]) styled to match BuildWheelMenu / IndustrialTheme
 * with chamfered chassis tabs (PLAINS, MOUNTAINS, SALT FLATS, VOLCANIC).
 */
public partial class MineralScannerMenu : CanvasLayer
{
    [Export] public NodePath? TerrainPath { get; set; }

    private WorldTerrainView? _terrain;
    private ScannerWheelCanvas _wheel = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 8;

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }

        _wheel = new ScannerWheelCanvas { Name = "ScannerWheelCanvas" };
        _wheel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _wheel.OreSelected += SelectMineral;
        AddChild(_wheel);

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
        else if (_isOpen && @event is InputEventKey tabKey && tabKey.Pressed && !tabKey.Echo && tabKey.Keycode == Key.Tab)
        {
            _wheel.StepBiome(tabKey.ShiftPressed ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _wheel.Visible = open;
        if (open)
        {
            IndustrialAudioManager.PlayUiClick();
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void SelectMineral(OreType ore)
    {
        IndustrialAudioManager.PlayUiClick();
        _terrain?.HighlightMineral(ore);
        SetOpen(false);
    }

    private partial class ScannerWheelCanvas : Control
    {
        public event System.Action<OreType>? OreSelected;

        private static readonly (string Name, TerrainBiome Biome)[] Biomes =
        {
            ("PLAINS", TerrainBiome.Plains),
            ("MOUNTAINS", TerrainBiome.Mountains),
            ("SALT FLATS", TerrainBiome.SaltFlats),
            ("VOLCANIC", TerrainBiome.Volcanic)
        };

        private readonly Rect2[] _pillRects = new Rect2[4];
        private int _biomeIndex;
        private OreType _hoveredOre = OreType.None;
        private bool _hoverClear;

        private OreType[] ActiveOres => MineralDeposit.GetBiomeMinerals(Biomes[_biomeIndex].Biome);

        public void StepBiome(int delta)
        {
            _biomeIndex = ((_biomeIndex + delta) % Biomes.Length + Biomes.Length) % Biomes.Length;
            OreType[] ores = ActiveOres;
            _hoveredOre = ores.Length > 0 ? ores[0] : OreType.None;
            QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseMotion mm)
            {
                UpdateHover(mm.Position);
            }
            else if (@event is InputEventMouseButton mb && mb.Pressed)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp)
                {
                    StepBiome(-1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown || mb.ButtonIndex == MouseButton.Right)
                {
                    StepBiome(1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    for (int i = 0; i < _pillRects.Length; i++)
                    {
                        if (_pillRects[i].HasPoint(mb.Position))
                        {
                            _biomeIndex = i;
                            QueueRedraw();
                            AcceptEvent();
                            return;
                        }
                    }

                    UpdateHover(mb.Position);
                    if (_hoverClear) OreSelected?.Invoke(OreType.None);
                    else OreSelected?.Invoke(_hoveredOre);
                    AcceptEvent();
                }
            }
        }

        private void UpdateHover(Vector2 pos)
        {
            Vector2 center = Size * 0.5f;
            Vector2 d = pos - center;
            float dist = d.Length();
            _hoverClear = dist <= 88.0f;
            if (_hoverClear)
            {
                QueueRedraw();
                return;
            }

            OreType[] ores = ActiveOres;
            if (ores.Length == 0) return;
            float angle = Mathf.Atan2(d.Y, d.X);
            if (angle < -Mathf.Pi * 0.5f) angle += Mathf.Tau;
            float norm = Mathf.Wrap(angle + Mathf.Pi * 0.5f, 0.0f, Mathf.Tau);
            int idx = Mathf.Clamp((int)(norm / (Mathf.Tau / ores.Length)), 0, ores.Length - 1);
            _hoveredOre = ores[idx];
            QueueRedraw();
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.05f, 0.04f, 0.56f));
            Vector2 center = Size * 0.5f;
            Font font = ThemeDB.FallbackFont;

            // Top chamfered biome tabs.
            float totalW = 4 * 124.0f + 3 * 8.0f;
            float startX = center.X - totalW * 0.5f;
            float pillY = center.Y - 266.0f;
            for (int i = 0; i < Biomes.Length; i++)
            {
                var r = new Rect2(startX + i * 132.0f, pillY, 124.0f, 30.0f);
                _pillRects[i] = r;
                bool active = i == _biomeIndex;
                DrawChamferRect(r, 6.0f,
                    active ? new Color(0.18f, 0.16f, 0.10f, 0.96f) : IndustrialTheme.GunmetalBase,
                    active ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);
                DrawString(font, new Vector2(r.Position.X, r.Position.Y + 20.0f), Biomes[i].Name,
                    HorizontalAlignment.Center, r.Size.X, 12, active ? IndustrialTheme.Brass : IndustrialTheme.MutedText);
            }

            // Radial ore wedges.
            OreType[] ores = ActiveOres;
            const float rIn = 96.0f;
            const float rOut = 212.0f;
            float step = Mathf.Tau / Mathf.Max(1, ores.Length);
            for (int i = 0; i < ores.Length; i++)
            {
                OreType ore = ores[i];
                bool selected = !_hoverClear && ore == _hoveredOre;
                float a0 = -Mathf.Pi * 0.5f + i * step + 0.025f;
                float a1 = -Mathf.Pi * 0.5f + (i + 1) * step - 0.025f;
                DrawWedge(center, rIn, rOut, a0, a1,
                    selected ? new Color(0.18f, 0.18f, 0.14f, 0.96f) : new Color(0.10f, 0.12f, 0.11f, 0.90f),
                    selected ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);

                float midA = (a0 + a1) * 0.5f;
                Vector2 labelPos = center + new Vector2(Mathf.Cos(midA), Mathf.Sin(midA)) * ((rIn + rOut) * 0.5f);
                Color swatch = WorldPalette.GetOreColor(ore);
                DrawRect(new Rect2(labelPos.X - 7.0f, labelPos.Y - 22.0f, 14.0f, 14.0f), swatch);
                DrawRect(new Rect2(labelPos.X - 7.0f, labelPos.Y - 22.0f, 14.0f, 14.0f), IndustrialTheme.Brass, false, 1.2f);
                string label = ore == OreType.CrudeOil ? "OIL SEEP" : ore == OreType.Lithium ? "LI BRINE" : ore.ToString().ToUpperInvariant();
                DrawString(font, new Vector2(labelPos.X - 52.0f, labelPos.Y + 8.0f), label,
                    HorizontalAlignment.Center, 104.0f, 11, selected ? Colors.White : IndustrialTheme.MutedText);
            }

            // Center chamfered hub (click to clear highlight).
            var hub = new Rect2(center.X - 80.0f, center.Y - 34.0f, 160.0f, 68.0f);
            DrawChamferRect(hub, 10.0f,
                _hoverClear ? new Color(0.24f, 0.14f, 0.10f, 0.96f) : IndustrialTheme.GunmetalBase,
                _hoverClear ? IndustrialTheme.SignalWarn : IndustrialTheme.Brass);
            string title = _hoverClear ? "CLEAR SCAN" : (_hoveredOre == OreType.None ? "MINERAL SCAN" : MineralDeposit.GetDisplayName(_hoveredOre).ToUpperInvariant());
            DrawString(font, new Vector2(hub.Position.X + 6.0f, hub.Position.Y + 30.0f), title,
                HorizontalAlignment.Center, hub.Size.X - 12.0f, 10, _hoverClear ? IndustrialTheme.SignalWarn : IndustrialTheme.Brass);
            DrawString(font, new Vector2(hub.Position.X + 6.0f, hub.Position.Y + 50.0f), "[TAB/SCROLL] BIOME · [V] CLOSE",
                HorizontalAlignment.Center, hub.Size.X - 12.0f, 9, IndustrialTheme.MutedText);
        }

        private void DrawChamferRect(Rect2 r, float c, Color fill, Color border)
        {
            float x0 = r.Position.X, y0 = r.Position.Y;
            float x1 = r.End.X, y1 = r.End.Y;
            Vector2[] pts =
            {
                new(x0 + c, y0), new(x1 - c, y0), new(x1, y0 + c), new(x1, y1 - c),
                new(x1 - c, y1), new(x0 + c, y1), new(x0, y1 - c), new(x0, y0 + c)
            };
            DrawColoredPolygon(pts, fill);
            Vector2[] outline = new Vector2[pts.Length + 1];
            pts.CopyTo(outline, 0);
            outline[pts.Length] = pts[0];
            DrawPolyline(outline, border, 1.6f, true);
        }

        private void DrawWedge(Vector2 center, float rIn, float rOut, float a0, float a1, Color fill, Color border)
        {
            const int steps = 14;
            var pts = new Vector2[(steps + 1) * 2];
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)steps);
                pts[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rOut;
            }
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(a1, a0, i / (float)steps);
                pts[steps + 1 + i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rIn;
            }
            DrawColoredPolygon(pts, fill);
            var outline = new Vector2[pts.Length + 1];
            pts.CopyTo(outline, 0);
            outline[pts.Length] = pts[0];
            DrawPolyline(outline, border, 1.8f, true);
        }
    }
}
