using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class ToolIconView : Control
{
    private ToolType _tool = ToolType.None;

    public ToolType Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            _tool = value;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        Vector2 c = Size * 0.5f;

        if (_tool == ToolType.Chisel)
        {
            ImageTexture? icon = IndustrialTheme.GetSvgIcon("chisel", IndustrialTheme.SteelText);
            if (icon != null)
            {
                float s = Mathf.Min(Size.X, Size.Y) - 10.0f;
                Rect2 rect = new(c - new Vector2(s * 0.5f, s * 0.5f), new Vector2(s, s));
                DrawTextureRect(icon, rect, false);
            }
        }
        else if (_tool == ToolType.Mallet)
        {
            ImageTexture? icon = IndustrialTheme.GetStructureIcon(StructureType.Floor, IndustrialTheme.Brass);
            if (icon != null)
            {
                float s = Mathf.Min(Size.X, Size.Y) - 12.0f;
                Rect2 rect = new(c - new Vector2(s * 0.5f, s * 0.5f), new Vector2(s, s));
                DrawTextureRect(icon, rect, false);
            }
        }
        else
        {
            float d = 2.5f;
            Vector2[] diamond =
            {
                c + new Vector2(0, -d),
                c + new Vector2(d, 0),
                c + new Vector2(0, d),
                c + new Vector2(-d, 0)
            };
            DrawColoredPolygon(diamond, new Color(IndustrialTheme.MutedText, 0.45f));
        }
    }
}
