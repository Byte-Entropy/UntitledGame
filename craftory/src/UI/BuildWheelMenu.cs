using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class BuildWheelMenu : CanvasLayer
{
    [Export] public NodePath? BuildControllerPath { get; set; }

    private BuildController? _builder;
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

        _wheel = new WheelCanvas { Name = "WheelCanvas" };
        _wheel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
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
                if (!_builder.IsBuildModeActive && !_isOpen) return;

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
            _wheel.TogglePage();
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _wheel.Visible = open;
        if (open && _builder != null)
        {
            _wheel.SyncToStructure(_builder.SelectedType);
        }
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void OnItemSelected(StructureType type)
    {
        _builder?.SelectStructure(type);
        SetOpen(false);
    }

    private enum WheelSubCategory
    {
        Structures,
        Logistics,
        Extractors,
        Processing
    }

    private readonly struct WheelEntry
    {
        public readonly StructureType Type;
        public readonly WheelSubCategory Category;

        public WheelEntry(StructureType type, WheelSubCategory category)
        {
            Type = type;
            Category = category;
        }
    }

    private partial class WheelCanvas : Control
    {
        public event System.Action<StructureType>? ItemSelected;

        private readonly WheelEntry[] _structurePage =
        {
            new(StructureType.Floor, WheelSubCategory.Structures),
            new(StructureType.Wall, WheelSubCategory.Structures),
            new(StructureType.Roof, WheelSubCategory.Structures),
            new(StructureType.Stairs, WheelSubCategory.Structures),
            new(StructureType.Belt, WheelSubCategory.Logistics),
            new(StructureType.Splitter, WheelSubCategory.Logistics),
            new(StructureType.Merger, WheelSubCategory.Logistics),
            new(StructureType.FluidPipe, WheelSubCategory.Logistics),
            new(StructureType.PipeJunction, WheelSubCategory.Logistics),
            new(StructureType.SupportPole, WheelSubCategory.Logistics)
        };

        private readonly WheelEntry[] _machinePage =
        {
            new(StructureType.SteamMiner, WheelSubCategory.Extractors),
            new(StructureType.ElectricMiner, WheelSubCategory.Extractors),
            new(StructureType.LaserOpticMiner, WheelSubCategory.Extractors),
            new(StructureType.WaterBoiler, WheelSubCategory.Extractors),
            new(StructureType.ManualBloomery, WheelSubCategory.Processing),
            new(StructureType.Smelter, WheelSubCategory.Processing),
            new(StructureType.ChemicalReactor, WheelSubCategory.Processing),
            new(StructureType.PcbAssembler, WheelSubCategory.Processing)
        };

        private int _page;
        public StructureType HoveredType { get; set; } = StructureType.Floor;

        private WheelEntry[] ActiveItems => _page == 0 ? _structurePage : _machinePage;

        public void SyncToStructure(StructureType type)
        {
            _page = PlacedStructure.IsMachine(type) ? 1 : 0;
            HoveredType = type;
            QueueRedraw();
        }

        public void TogglePage()
        {
            _page = 1 - _page;
            HoveredType = ActiveItems[0].Type;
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
                if (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown || mb.ButtonIndex == MouseButton.Right)
                {
                    TogglePage();
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    Vector2 delta = mb.Position - Size * 0.5f;
                    if (delta.LengthSquared() < 72.0f * 72.0f)
                    {
                        TogglePage();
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
            Vector2 delta = mousePos - Size * 0.5f;
            if (delta.LengthSquared() < 72.0f * 72.0f) return;

            float angle = Mathf.Atan2(delta.Y, delta.X) + Mathf.Pi * 0.5f;
            if (angle < 0.0f) angle += Mathf.Tau;

            WheelEntry[] items = ActiveItems;
            float sectorSize = Mathf.Tau / items.Length;
            int idx = Mathf.FloorToInt((angle + sectorSize * 0.5f) / sectorSize) % items.Length;
            if (HoveredType != items[idx].Type)
            {
                HoveredType = items[idx].Type;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            Vector2 center = Size * 0.5f;
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.04f, 0.48f));

            WheelEntry[] items = ActiveItems;
            float outerR = Mathf.Min(Size.X, Size.Y) * 0.34f;
            outerR = Mathf.Clamp(outerR, 175.0f, 225.0f);
            float innerR = 74.0f;
            float sector = Mathf.Tau / items.Length;
            Font font = ThemeDB.FallbackFont;

            WheelSubCategory hoveredCat = items[0].Category;
            for (int i = 0; i < items.Length; i++)
            {
                float midAngle = -Mathf.Pi * 0.5f + i * sector;
                float a0 = midAngle - sector * 0.465f;
                float a1 = midAngle + sector * 0.465f;

                bool selected = items[i].Type == HoveredType;
                if (selected) hoveredCat = items[i].Category;

                GetCategoryPalette(items[i].Category, selected, out Color fill, out Color border);
                DrawWedge(center, innerR, outerR, a0, a1, fill, border);

                Vector2 labelPos = center + new Vector2(Mathf.Cos(midAngle), Mathf.Sin(midAngle)) * ((innerR + outerR) * 0.52f);
                string text = GetShortLabel(items[i].Type);
                Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Center, -1, 13);
                DrawString(font, labelPos - new Vector2(textSize.X * 0.5f, -textSize.Y * 0.25f), text, HorizontalAlignment.Left, -1, 13, Colors.White);
            }

            DrawCircle(center, innerR - 4.0f, new Color(0.08f, 0.10f, 0.10f, 0.96f));
            DrawArc(center, innerR - 4.0f, 0.0f, Mathf.Tau, 40, new Color(0.38f, 0.48f, 0.44f, 0.95f), 2.0f, true);

            string pageTitle = _page == 0 ? "BUILD & LOGISTICS" : "MACHINES";
            Vector2 ptSize = font.GetStringSize(pageTitle, HorizontalAlignment.Center, -1, 11);
            DrawString(font, center - new Vector2(ptSize.X * 0.5f, 16.0f), pageTitle, HorizontalAlignment.Left, -1, 11, new Color(0.68f, 0.78f, 0.72f));

            string selName = GetShortLabel(HoveredType);
            Vector2 snSize = font.GetStringSize(selName, HorizontalAlignment.Center, -1, 14);
            DrawString(font, center - new Vector2(snSize.X * 0.5f, -2.0f), selName, HorizontalAlignment.Left, -1, 14, Colors.White);

            string catBadge = hoveredCat.ToString().ToUpperInvariant();
            Vector2 cbSize = font.GetStringSize(catBadge, HorizontalAlignment.Center, -1, 10);
            GetCategoryPalette(hoveredCat, true, out _, out Color badgeCol);
            DrawString(font, center - new Vector2(cbSize.X * 0.5f, -18.0f), catBadge, HorizontalAlignment.Left, -1, 10, badgeCol);

            string hint = "[Tab/Scroll] Switch Page";
            Vector2 hSize = font.GetStringSize(hint, HorizontalAlignment.Center, -1, 11);
            DrawString(font, new Vector2(center.X - hSize.X * 0.5f, center.Y + outerR + 28.0f), hint, HorizontalAlignment.Left, -1, 11, new Color(0.76f, 0.84f, 0.78f));

            DrawCategoryLegend(center - new Vector2(0.0f, outerR + 28.0f), font);
        }

        private void DrawCategoryLegend(Vector2 pos, Font font)
        {
            WheelSubCategory leftCat = _page == 0 ? WheelSubCategory.Structures : WheelSubCategory.Extractors;
            WheelSubCategory rightCat = _page == 0 ? WheelSubCategory.Logistics : WheelSubCategory.Processing;

            DrawLegendPill(pos + new Vector2(-88.0f, 0.0f), leftCat, font);
            DrawLegendPill(pos + new Vector2(88.0f, 0.0f), rightCat, font);
        }

        private void DrawLegendPill(Vector2 center, WheelSubCategory cat, Font font)
        {
            GetCategoryPalette(cat, false, out Color bg, out Color border);
            var rect = new Rect2(center - new Vector2(68.0f, 12.0f), new Vector2(136.0f, 24.0f));
            DrawRect(rect, bg, true);
            DrawRect(rect, border, false, 1.5f);

            string label = cat.ToString().ToUpperInvariant();
            Vector2 sz = font.GetStringSize(label, HorizontalAlignment.Center, -1, 11);
            DrawString(font, center - new Vector2(sz.X * 0.5f, -sz.Y * 0.28f), label, HorizontalAlignment.Left, -1, 11, Colors.White);
        }

        private static void GetCategoryPalette(WheelSubCategory cat, bool selected, out Color fill, out Color border)
        {
            if (selected)
            {
                (fill, border) = cat switch
                {
                    WheelSubCategory.Structures => (new Color(0.22f, 0.36f, 0.52f, 0.94f), new Color(0.56f, 0.82f, 1.0f, 1.0f)),
                    WheelSubCategory.Logistics => (new Color(0.18f, 0.48f, 0.42f, 0.94f), new Color(0.42f, 0.96f, 0.84f, 1.0f)),
                    WheelSubCategory.Extractors => (new Color(0.24f, 0.48f, 0.28f, 0.94f), new Color(0.56f, 0.96f, 0.60f, 1.0f)),
                    _ => (new Color(0.54f, 0.34f, 0.18f, 0.94f), new Color(1.0f, 0.72f, 0.36f, 1.0f))
                };
                return;
            }

            (fill, border) = cat switch
            {
                WheelSubCategory.Structures => (new Color(0.12f, 0.16f, 0.21f, 0.88f), new Color(0.32f, 0.44f, 0.58f, 0.85f)),
                WheelSubCategory.Logistics => (new Color(0.10f, 0.18f, 0.18f, 0.88f), new Color(0.26f, 0.52f, 0.48f, 0.85f)),
                WheelSubCategory.Extractors => (new Color(0.11f, 0.19f, 0.13f, 0.88f), new Color(0.30f, 0.54f, 0.34f, 0.85f)),
                _ => (new Color(0.20f, 0.14f, 0.10f, 0.88f), new Color(0.56f, 0.38f, 0.24f, 0.85f))
            };
        }

        private static string GetShortLabel(StructureType t) => t switch
        {
            StructureType.FluidPipe => "Pipe",
            StructureType.PipeJunction => "Junction",
            StructureType.SupportPole => "Pole",
            StructureType.ManualBloomery => "Bloomery",
            StructureType.WaterBoiler => "Boiler",
            StructureType.SteamMiner => "Steam Miner",
            StructureType.ElectricMiner => "Elec Miner",
            StructureType.LaserOpticMiner => "Laser Miner",
            StructureType.ChemicalReactor => "Reactor",
            StructureType.PcbAssembler => "PCB Maker",
            _ => t.ToString()
        };

        private void DrawWedge(Vector2 center, float rIn, float rOut, float a0, float a1, Color fill, Color border)
        {
            const int steps = 12;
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
