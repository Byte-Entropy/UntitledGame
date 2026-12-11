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
            DrawLine(c + new Vector2(-14, 14), c + new Vector2(-2, 2), new Color(0.55f, 0.34f, 0.18f), 6.0f);
            DrawLine(c + new Vector2(-2, 2), c + new Vector2(10, -10), new Color(0.66f, 0.70f, 0.75f), 4.5f);
            Vector2[] tip =
            {
                c + new Vector2(7, -13),
                c + new Vector2(16, -16),
                c + new Vector2(13, -7)
            };
            DrawColoredPolygon(tip, new Color(0.84f, 0.88f, 0.92f));
        }
        else if (_tool == ToolType.Mallet)
        {
            DrawLine(c + new Vector2(-14, 15), c + new Vector2(4, -3), new Color(0.55f, 0.34f, 0.18f), 5.0f);
            Vector2[] head =
            {
                c + new Vector2(-6, -14),
                c + new Vector2(16, -6),
                c + new Vector2(11, 5),
                c + new Vector2(-11, -3)
            };
            DrawColoredPolygon(head, new Color(0.62f, 0.66f, 0.72f));
            DrawPolyline(new[] { head[0], head[1], head[2], head[3], head[0] }, new Color(0.32f, 0.36f, 0.40f), 1.5f);
        }
        else
        {
            DrawCircle(c, 2.5f, new Color(0.38f, 0.42f, 0.39f, 0.55f));
        }
    }
}
