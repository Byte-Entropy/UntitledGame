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

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.BuildWheel))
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
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _wheel.Visible = open;
        if (open && _builder != null)
        {
            _wheel.HoveredType = _builder.SelectedType;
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

        private readonly StructureType[] _items =
        {
            StructureType.Floor,
            StructureType.Belt,
            StructureType.Wall,
            StructureType.Roof,
            StructureType.Stairs
        };

        public StructureType HoveredType { get; set; } = StructureType.Floor;

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseMotion mm)
            {
                UpdateHover(mm.Position);
            }
            else if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                UpdateHover(mb.Position);
                ItemSelected?.Invoke(HoveredType);
                AcceptEvent();
            }
        }

        private void UpdateHover(Vector2 mousePos)
        {
            Vector2 delta = mousePos - Size * 0.5f;
            if (delta.LengthSquared() < 25.0f * 25.0f) return;

            float angle = Mathf.Atan2(delta.Y, delta.X) + Mathf.Pi * 0.5f;
            if (angle < 0.0f) angle += Mathf.Tau;

            float sectorSize = Mathf.Tau / _items.Length;
            int idx = Mathf.FloorToInt((angle + sectorSize * 0.5f) / sectorSize) % _items.Length;
            if (HoveredType != _items[idx])
            {
                HoveredType = _items[idx];
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            Vector2 center = Size * 0.5f;
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.04f, 0.48f));

            float outerR = 165.0f;
            float innerR = 52.0f;
            float sector = Mathf.Tau / _items.Length;

            for (int i = 0; i < _items.Length; i++)
            {
                float midAngle = -Mathf.Pi * 0.5f + i * sector;
                float a0 = midAngle - sector * 0.46f;
                float a1 = midAngle + sector * 0.46f;

                bool selected = _items[i] == HoveredType;
                Color fill = selected
                    ? new Color(0.20f, 0.52f, 0.34f, 0.92f)
                    : new Color(0.11f, 0.14f, 0.13f, 0.88f);
                Color border = selected
                    ? new Color(0.45f, 0.95f, 0.58f, 1.0f)
                    : new Color(0.32f, 0.38f, 0.34f, 0.9f);

                DrawWedge(center, innerR, outerR, a0, a1, fill, border);

                Vector2 labelPos = center + new Vector2(Mathf.Cos(midAngle), Mathf.Sin(midAngle)) * ((innerR + outerR) * 0.5f);
                string text = _items[i].ToString();
                Font font = ThemeDB.FallbackFont;
                Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Center, -1, 15);
                DrawString(font, labelPos - new Vector2(textSize.X * 0.5f, -textSize.Y * 0.25f), text, HorizontalAlignment.Left, -1, 15, Colors.White);
            }

            DrawCircle(center, innerR - 4.0f, new Color(0.08f, 0.10f, 0.09f, 0.95f));
            Font centerFont = ThemeDB.FallbackFont;
            string title = HoveredType.ToString();
            Vector2 tSize = centerFont.GetStringSize(title, HorizontalAlignment.Center, -1, 14);
            DrawString(centerFont, center - new Vector2(tSize.X * 0.5f, -tSize.Y * 0.25f), title, HorizontalAlignment.Left, -1, 14, new Color(0.75f, 0.96f, 0.78f));
        }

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
            DrawPolyline(outline, border, 2.0f);
        }
    }
}
