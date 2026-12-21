using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class BuildWheelMenu : CanvasLayer
{
    [Export] public NodePath? BuildControllerPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private BuildController? _builder;
    private SimulationRunner? _simRunner;
    private WheelCanvas _wheel = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 8;

        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
        {
            _builder = GetNodeOrNull<BuildController>(BuildControllerPath);
        }
        if (SimulationPath != null && !SimulationPath.IsEmpty)
        {
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        }

        _wheel = new WheelCanvas { Name = "WheelCanvas" };
        _wheel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _wheel.IsUnlockedCheck = type => _simRunner == null || _simRunner.World.Progression.IsStructureUnlocked(type);
        _wheel.ItemSelected += OnItemSelected;
        AddChild(_wheel);

        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused || _builder == null) return;

        if (@event is InputEventKey key && !key.Echo && KeybindConfig.Matches(key, GameAction.BuildWheel))
        {
            if (key.Pressed)
            {
                if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;

                if (GameSettings.BuildWheelToggleMode)
                {
                    if (_isOpen)
                        OnItemSelected(_wheel.HoveredType);
                    else
                        SetOpen(true);
                }
                else
                {
                    if (!_isOpen) SetOpen(true);
                }
                GetViewport().SetInputAsHandled();
            }
            else if (!GameSettings.BuildWheelToggleMode && _isOpen)
            {
                OnItemSelected(_wheel.HoveredType);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (_isOpen && @event is InputEventKey tabKey && tabKey.Pressed && !tabKey.Echo && tabKey.Keycode == Key.Tab)
        {
            _wheel.StepCategory(tabKey.ShiftPressed ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _wheel.Visible = open;
        if (open)
        {
            if (_builder != null) _wheel.SyncToStructure(_builder.SelectedType);
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void OnItemSelected(StructureType type)
    {
        if (_simRunner != null && !_simRunner.World.Progression.IsStructureUnlocked(type))
        {
            SetOpen(false);
            return;
        }
        _builder?.SetBuildMode(true);
        _builder?.SelectStructure(type);
        SetOpen(false);
    }

    private enum WheelCategory
    {
        Structures = 0,
        Conveyors = 1,
        Pipes = 2,
        Extractors = 3,
        Processing = 4,
        Power = 5
    }

    private partial class WheelCanvas : Control
    {
        public event System.Action<StructureType>? ItemSelected;
        public System.Func<StructureType, bool>? IsUnlockedCheck;

        private static readonly StructureType[][] CategoryItems =
        {
            new[] { StructureType.Floor, StructureType.Wall, StructureType.Roof, StructureType.Stairs },
            new[] { StructureType.Belt, StructureType.Splitter, StructureType.Merger, StructureType.SupportPole },
            new[] { StructureType.FluidPipe, StructureType.PipeJunction, StructureType.WaterPump, StructureType.WaterTower, StructureType.WaterBoiler },
            new[] { StructureType.SteamMiner, StructureType.ElectricMiner, StructureType.LaserOpticMiner },
            new[] { StructureType.ManualBloomery, StructureType.Smelter, StructureType.ChemicalReactor, StructureType.PcbAssembler },
            new[] { StructureType.SteamTurbine, StructureType.PowerPylon, StructureType.LaserRelay, StructureType.PortalGate }
        };

        private static readonly string[] CategoryNames =
        {
            "STRUCTURES",
            "CONVEYORS",
            "PIPES",
            "EXTRACTORS",
            "PROCESSING",
            "POWER"
        };

        private readonly Rect2[] _pillRects = new Rect2[6];
        private WheelCategory _category = WheelCategory.Structures;
        public StructureType HoveredType { get; set; } = StructureType.Floor;

        private StructureType[] ActiveItems => CategoryItems[(int)_category];

        public void SyncToStructure(StructureType type)
        {
            _category = type switch
            {
                StructureType.Floor or StructureType.Wall or StructureType.Roof or StructureType.Stairs => WheelCategory.Structures,
                StructureType.Belt or StructureType.Splitter or StructureType.Merger or StructureType.SupportPole => WheelCategory.Conveyors,
                StructureType.FluidPipe or StructureType.PipeJunction or StructureType.WaterBoiler or StructureType.WaterPump or StructureType.WaterTower => WheelCategory.Pipes,
                StructureType.SteamMiner or StructureType.ElectricMiner or StructureType.LaserOpticMiner => WheelCategory.Extractors,
                StructureType.SteamTurbine or StructureType.PowerPylon or StructureType.LaserRelay or StructureType.PortalGate => WheelCategory.Power,
                _ => WheelCategory.Processing
            };
            HoveredType = type;
            QueueRedraw();
        }

        public void StepCategory(int delta)
        {
            int next = (((int)_category + delta) % CategoryItems.Length + CategoryItems.Length) % CategoryItems.Length;
            SetCategory((WheelCategory)next);
        }

        private void SetCategory(WheelCategory cat)
        {
            _category = cat;
            HoveredType = ActiveItems[0];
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
                    StepCategory(-1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown || mb.ButtonIndex == MouseButton.Right)
                {
                    StepCategory(1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    for (int i = 0; i < _pillRects.Length; i++)
                    {
                        if (_pillRects[i].HasPoint(mb.Position))
                        {
                            SetCategory((WheelCategory)i);
                            AcceptEvent();
                            return;
                        }
                    }

                    Vector2 delta = mb.Position - Size * 0.5f;
                    if (delta.LengthSquared() < 74.0f * 74.0f)
                    {
                        StepCategory(1);
                    }
                    else
                    {
                        UpdateHover(mb.Position);
                        ItemSelected?.Invoke(HoveredType);
                    }
                    AcceptEvent();
                }
            }
        }

        private void UpdateHover(Vector2 mousePos)
        {
            for (int i = 0; i < _pillRects.Length; i++)
            {
                if (_pillRects[i].HasPoint(mousePos)) return;
            }

            Vector2 delta = mousePos - Size * 0.5f;
            if (delta.LengthSquared() < 74.0f * 74.0f) return;

            float angle = Mathf.Atan2(delta.Y, delta.X) + Mathf.Pi * 0.5f;
            if (angle < 0.0f) angle += Mathf.Tau;

            StructureType[] items = ActiveItems;
            float sectorSize = Mathf.Tau / items.Length;
            int idx = Mathf.FloorToInt((angle + sectorSize * 0.5f) / sectorSize) % items.Length;
            if (HoveredType != items[idx])
            {
                HoveredType = items[idx];
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            Vector2 center = Size * 0.5f;
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.04f, 0.48f));

            StructureType[] items = ActiveItems;
            float outerR = Mathf.Min(Size.X, Size.Y) * 0.32f;
            outerR = Mathf.Clamp(outerR, 165.0f, 215.0f);
            float innerR = 74.0f;
            float sector = Mathf.Tau / items.Length;
            Font font = ThemeDB.FallbackFont;

            for (int i = 0; i < items.Length; i++)
            {
                float midAngle = -Mathf.Pi * 0.5f + i * sector;
                float a0 = midAngle - sector * 0.465f;
                float a1 = midAngle + sector * 0.465f;

                bool unlocked = IsUnlockedCheck == null || IsUnlockedCheck(items[i]);
                bool selected = items[i] == HoveredType && unlocked;
                GetCategoryPalette(_category, selected, out Color fill, out Color border);
                if (!unlocked)
                {
                    fill = new Color(0.08f, 0.08f, 0.09f, 0.85f);
                    border = new Color(0.24f, 0.24f, 0.26f, 0.70f);
                }
                DrawWedge(center, innerR, outerR, a0, a1, fill, border);

                Vector2 labelPos = center + new Vector2(Mathf.Cos(midAngle), Mathf.Sin(midAngle)) * ((innerR + outerR) * 0.52f);
                string text = unlocked
                    ? GetShortLabel(items[i])
                    : $"{GetShortLabel(items[i])} [E{ProgressionState.GetStructureEra(items[i])}]";
                Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Center, -1, unlocked ? 14 : 11);
                DrawString(font, labelPos - new Vector2(textSize.X * 0.5f, -textSize.Y * 0.25f), text, HorizontalAlignment.Left, -1, unlocked ? 14 : 11, unlocked ? Colors.White : new Color(0.55f, 0.55f, 0.58f));
            }

            GetCategoryPalette(_category, true, out _, out Color accentCol);
            DrawCircle(center, innerR - 4.0f, new Color(0.08f, 0.10f, 0.10f, 0.96f));
            DrawArc(center, innerR - 4.0f, 0.0f, Mathf.Tau, 40, accentCol, 2.0f, true);

            string catTitle = CategoryNames[(int)_category];
            Vector2 ctSize = font.GetStringSize(catTitle, HorizontalAlignment.Center, -1, 11);
            DrawString(font, center - new Vector2(ctSize.X * 0.5f, 14.0f), catTitle, HorizontalAlignment.Left, -1, 11, accentCol);

            string selName = GetShortLabel(HoveredType);
            Vector2 snSize = font.GetStringSize(selName, HorizontalAlignment.Center, -1, 14);
            DrawString(font, center - new Vector2(snSize.X * 0.5f, -6.0f), selName, HorizontalAlignment.Left, -1, 14, Colors.White);

            string hint = "[Scroll / Tab / Click Tab] Switch Category";
            Vector2 hSize = font.GetStringSize(hint, HorizontalAlignment.Center, -1, 11);
            DrawString(font, new Vector2(center.X - hSize.X * 0.5f, center.Y + outerR + 30.0f), hint, HorizontalAlignment.Left, -1, 11, new Color(0.76f, 0.84f, 0.78f));

            DrawCategoryBar(center - new Vector2(0.0f, outerR + 36.0f), font);
        }

        private void DrawCategoryBar(Vector2 barCenter, Font font)
        {
            const float pillW = 108.0f;
            const float pillH = 26.0f;
            const float gap = 8.0f;
            float totalW = CategoryNames.Length * pillW + (CategoryNames.Length - 1) * gap;
            float startX = barCenter.X - totalW * 0.5f;

            for (int i = 0; i < CategoryNames.Length; i++)
            {
                WheelCategory cat = (WheelCategory)i;
                bool active = cat == _category;
                GetCategoryPalette(cat, active, out Color bg, out Color border);

                var rect = new Rect2(startX + i * (pillW + gap), barCenter.Y - pillH * 0.5f, pillW, pillH);
                _pillRects[i] = rect;
                DrawRect(rect, bg, true);
                DrawRect(rect, border, false, active ? 2.0f : 1.2f);

                string label = CategoryNames[i];
                Vector2 sz = font.GetStringSize(label, HorizontalAlignment.Center, -1, 11);
                DrawString(
                    font,
                    new Vector2(rect.Position.X + (pillW - sz.X) * 0.5f, rect.Position.Y + (pillH + sz.Y * 0.55f) * 0.5f),
                    label,
                    HorizontalAlignment.Left,
                    -1,
                    11,
                    active ? Colors.White : new Color(0.78f, 0.84f, 0.80f));
            }
        }

        private static void GetCategoryPalette(WheelCategory cat, bool selected, out Color fill, out Color border)
        {
            if (selected)
            {
                (fill, border) = cat switch
                {
                    WheelCategory.Structures => (new Color(0.22f, 0.36f, 0.52f, 0.94f), new Color(0.56f, 0.82f, 1.0f, 1.0f)),
                    WheelCategory.Conveyors => (new Color(0.50f, 0.40f, 0.14f, 0.94f), new Color(0.98f, 0.82f, 0.32f, 1.0f)),
                    WheelCategory.Pipes => (new Color(0.14f, 0.46f, 0.50f, 0.94f), new Color(0.38f, 0.94f, 0.98f, 1.0f)),
                    WheelCategory.Extractors => (new Color(0.20f, 0.48f, 0.28f, 0.94f), new Color(0.52f, 0.96f, 0.60f, 1.0f)),
                    WheelCategory.Power => (new Color(0.38f, 0.24f, 0.56f, 0.94f), new Color(0.76f, 0.56f, 1.0f, 1.0f)),
                    _ => (new Color(0.54f, 0.30f, 0.18f, 0.94f), new Color(1.0f, 0.66f, 0.36f, 1.0f))
                };
                return;
            }

            (fill, border) = cat switch
            {
                WheelCategory.Structures => (new Color(0.12f, 0.16f, 0.21f, 0.88f), new Color(0.32f, 0.44f, 0.58f, 0.85f)),
                WheelCategory.Conveyors => (new Color(0.20f, 0.17f, 0.10f, 0.88f), new Color(0.56f, 0.46f, 0.20f, 0.85f)),
                WheelCategory.Pipes => (new Color(0.09f, 0.17f, 0.19f, 0.88f), new Color(0.24f, 0.50f, 0.54f, 0.85f)),
                WheelCategory.Extractors => (new Color(0.11f, 0.19f, 0.13f, 0.88f), new Color(0.30f, 0.54f, 0.34f, 0.85f)),
                WheelCategory.Power => (new Color(0.16f, 0.12f, 0.22f, 0.88f), new Color(0.46f, 0.34f, 0.62f, 0.85f)),
                _ => (new Color(0.20f, 0.13f, 0.10f, 0.88f), new Color(0.56f, 0.34f, 0.22f, 0.85f))
            };
        }

        private static string GetShortLabel(StructureType t) => t switch
        {
            StructureType.FluidPipe => "Pipe",
            StructureType.PipeJunction => "Junction",
            StructureType.SupportPole => "Pole",
            StructureType.ManualBloomery => "Bloomery",
            StructureType.WaterBoiler => "Boiler",
            StructureType.WaterPump => "Water Pump",
            StructureType.WaterTower => "Water Tower",
            StructureType.SteamMiner => "Steam Miner",
            StructureType.ElectricMiner => "Elec Miner",
            StructureType.LaserOpticMiner => "Laser Miner",
            StructureType.ChemicalReactor => "Reactor",
            StructureType.PcbAssembler => "PCB Maker",
            StructureType.SteamTurbine => "Turbine",
            StructureType.PowerPylon => "Pylon",
            StructureType.LaserRelay => "Laser Relay",
            StructureType.PortalGate => "Portal Gate",
            _ => t.ToString()
        };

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
            DrawPolyline(outline, border, 2.0f, true);
        }
    }
}
