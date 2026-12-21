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

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetTree().Paused || _builder == null) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (KeybindConfig.Matches(key, GameAction.BuildWheel))
            {
                if (!_builder.IsBuildModeActive && !_isOpen) return;

                if (_isOpen)
                {
                    OnItemSelected(_wheel.HoveredType);
                }
                else
                {
                    SetOpen(true);
                }
                GetViewport().SetInputAsHandled();
            }
            else if (_isOpen && key.Keycode == Key.Tab)
            {
                _wheel.ToggleCategory();
                GetViewport().SetInputAsHandled();
            }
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

    private partial class WheelCanvas : Control
    {
        public event System.Action<StructureType>? ItemSelected;

        private readonly StructureType[] _structureItems =
        {
            StructureType.Floor,
            StructureType.Wall,
            StructureType.Roof,
            StructureType.Stairs,
            StructureType.Belt,
            StructureType.FluidPipe,
            StructureType.Splitter,
            StructureType.Merger,
            StructureType.PipeJunction,
            StructureType.SupportPole
        };

        private readonly StructureType[] _machineItems =
        {
            StructureType.ManualBloomery,
            StructureType.WaterBoiler,
            StructureType.SteamMiner,
            StructureType.ElectricMiner,
            StructureType.LaserOpticMiner,
            StructureType.Smelter,
            StructureType.ChemicalReactor,
            StructureType.PcbAssembler
        };

        private int _category;
        public StructureType HoveredType { get; set; } = StructureType.Floor;

        private StructureType[] ActiveItems => _category == 0 ? _structureItems : _machineItems;

        public void SyncToStructure(StructureType type)
        {
            _category = PlacedStructure.IsMachine(type) ? 1 : 0;
            HoveredType = type;
            QueueRedraw();
        }

        public void ToggleCategory()
        {
            _category = 1 - _category;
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
                if (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown || mb.ButtonIndex == MouseButton.Right)
                {
                    ToggleCategory();
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    Vector2 delta = mb.Position - Size * 0.5f;
                    if (delta.LengthSquared() < 62.0f * 62.0f)
                    {
                        ToggleCategory();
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
            if (delta.LengthSquared() < 62.0f * 62.0f) return;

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
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.04f, 0.52f));

            StructureType[] items = ActiveItems;
            float outerR = 205.0f;
            float innerR = 66.0f;
            float sector = Mathf.Tau / items.Length;
            Font font = ThemeDB.FallbackFont;

            for (int i = 0; i < items.Length; i++)
            {
                float midAngle = -Mathf.Pi * 0.5f + i * sector;
                float a0 = midAngle - sector * 0.46f;
                float a1 = midAngle + sector * 0.46f;

                bool selected = items[i] == HoveredType;
                Color fill = selected
                    ? new Color(0.20f, 0.52f, 0.34f, 0.92f)
                    : new Color(0.11f, 0.14f, 0.13f, 0.88f);
                Color border = selected
                    ? new Color(0.45f, 0.95f, 0.58f, 1.0f)
                    : new Color(0.32f, 0.38f, 0.34f, 0.9f);

                DrawWedge(center, innerR, outerR, a0, a1, fill, border);

                Vector2 labelPos = center + new Vector2(Mathf.Cos(midAngle), Mathf.Sin(midAngle)) * ((innerR + outerR) * 0.5f);
                string text = GetShortLabel(items[i]);
                Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Center, -1, 13);
                DrawString(font, labelPos - new Vector2(textSize.X * 0.5f, -textSize.Y * 0.25f), text, HorizontalAlignment.Left, -1, 13, Colors.White);
            }

            DrawCircle(center, innerR - 4.0f, new Color(0.08f, 0.10f, 0.09f, 0.96f));
            string catText = _category == 0 ? "STRUCTURES" : "MACHINES";
            Vector2 cSize = font.GetStringSize(catText, HorizontalAlignment.Center, -1, 13);
            DrawString(font, center - new Vector2(cSize.X * 0.5f, 4.0f), catText, HorizontalAlignment.Left, -1, 13, new Color(0.75f, 0.96f, 0.78f));

            string hint = "[Click/Scroll]";
            Vector2 hSize = font.GetStringSize(hint, HorizontalAlignment.Center, -1, 11);
            DrawString(font, center - new Vector2(hSize.X * 0.5f, -14.0f), hint, HorizontalAlignment.Left, -1, 11, new Color(0.60f, 0.68f, 0.62f));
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
            const int steps = 10;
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
            DrawPolyline(outline, border, 2.0f);
        }
    }
}
