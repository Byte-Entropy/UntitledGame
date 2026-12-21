using System.Collections.Generic;
using Godot;

namespace Craftory.UI;

public static class IndustrialTheme
{
    public static readonly Color GunmetalBase = Color.FromHtml("#1e2326");
    public static readonly Color GunmetalRaised = Color.FromHtml("#2b3236");
    public static readonly Color GunmetalDark = Color.FromHtml("#0d1012");
    public static readonly Color RecessedWell = Color.FromHtml("#121618");

    public static readonly Color Brass = Color.FromHtml("#c89b3c");
    public static readonly Color AgedBrass = Color.FromHtml("#8c6820");

    public static readonly Color SteelText = Color.FromHtml("#d4d8d4");
    public static readonly Color MutedText = Color.FromHtml("#7f8a8c");

    public static readonly Color SignalFluid = Color.FromHtml("#4da3a8");
    public static readonly Color SignalSolid = Color.FromHtml("#c9743a");
    public static readonly Color SignalOk = Color.FromHtml("#66a870");
    public static readonly Color SignalWarn = Color.FromHtml("#b84a46");

    private static Font? _headerFont;
    private static Font? _monoFont;
    private static readonly Dictionary<string, ImageTexture?> IconCache = new();

    public static Font HeaderFont => _headerFont ??= new SystemFont
    {
        FontNames = new[] { "Bahnschrift Condensed", "Arial Narrow", "Segoe UI Semibold", "Sans-Serif" },
        FontWeight = 700
    };

    public static Font MonoFont => _monoFont ??= new SystemFont
    {
        FontNames = new[] { "Consolas", "Cascadia Mono", "Courier New", "Monospace" },
        FontWeight = 600
    };

    public static StyleBoxFlat CreateButtonStyle(Color bg, Color border, int borderWidth = 1)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            CornerRadiusTopLeft = 0,
            CornerRadiusTopRight = 0,
            CornerRadiusBottomLeft = 0,
            CornerRadiusBottomRight = 0,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10
        };
    }

    public static void StyleIndustrialButton(Button btn, Color? accent = null)
    {
        Color bCol = accent ?? AgedBrass;
        btn.AddThemeStyleboxOverride("normal", CreateButtonStyle(GunmetalRaised, bCol, 1));
        btn.AddThemeStyleboxOverride("hover", CreateButtonStyle(GunmetalRaised.Lightened(0.08f), Brass, 1));
        btn.AddThemeStyleboxOverride("pressed", CreateButtonStyle(RecessedWell, Brass, 1));
        btn.AddThemeStyleboxOverride("disabled", CreateButtonStyle(RecessedWell, new Color(0.22f, 0.25f, 0.27f), 1));
        btn.AddThemeColorOverride("font_color", SteelText);
        btn.AddThemeColorOverride("font_hover_color", Brass);
        btn.AddThemeColorOverride("font_disabled_color", MutedText);
        btn.AddThemeFontOverride("font", HeaderFont);
    }

    public static ColorRect CreateBrassRule(float height = 1.0f)
    {
        return new ColorRect
        {
            Color = AgedBrass,
            CustomMinimumSize = new Vector2(0, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static Label CreateHeaderLabel(string text, int fontSize = 15, Color? color = null)
    {
        var lbl = new Label { Text = text.ToUpperInvariant() };
        lbl.AddThemeFontOverride("font", HeaderFont);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? SteelText);
        return lbl;
    }

    public static Label CreateMonoLabel(string text, int fontSize = 13, Color? color = null)
    {
        var lbl = new Label { Text = text };
        lbl.AddThemeFontOverride("font", MonoFont);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? SteelText);
        return lbl;
    }

    public static Control CreateKeycap(string keyText, string actionText)
    {
        var box = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 5);

        var cap = new CutCornerPanel
        {
            Chamfer = 4.0f,
            FillColor = GunmetalRaised,
            BorderColor = Brass,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 6,
            PaddingV = 2,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Label kLbl = CreateMonoLabel(keyText, 11, Brass);
        kLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
        cap.AddContent(kLbl);
        box.AddChild(cap);

        if (!string.IsNullOrEmpty(actionText))
        {
            Label aLbl = CreateHeaderLabel(actionText, 12, SteelText);
            aLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            box.AddChild(aLbl);
        }

        return box;
    }

    public static ImageTexture? GetSvgIcon(string id, Color? primaryOverride = null)
    {
        string hex = primaryOverride.HasValue ? "#" + primaryOverride.Value.ToHtml(false) : "#d4d8d4";
        string key = $"{id}_{hex}";
        if (IconCache.TryGetValue(key, out ImageTexture? cached)) return cached;

        string body = id switch
        {
            "pipe_fluid" =>
                $"<rect x='2' y='8' width='14' height='6' fill='none' stroke='{hex}' stroke-width='1.8'/>" +
                $"<rect x='1' y='6' width='3' height='10' fill='#c89b3c'/>" +
                $"<path d='M18 6 C18 6 22 12 22 15 A4 4 0 0 1 14 15 C14 12 18 6 18 6 Z' fill='{hex}'/>",
            "flow_arrow" =>
                $"<line x1='2' y1='12' x2='17' y2='12' stroke='{hex}' stroke-width='2'/>" +
                $"<polyline points='13,7 19,12 13,17' fill='none' stroke='#c89b3c' stroke-width='2'/>" +
                $"<line x1='5' y1='8' x2='8' y2='8' stroke='#7f8a8c' stroke-width='1.5'/>" +
                $"<line x1='5' y1='16' x2='8' y2='16' stroke='#7f8a8c' stroke-width='1.5'/>",
            "head_lift" =>
                $"<line x1='12' y1='20' x2='12' y2='5' stroke='{hex}' stroke-width='2'/>" +
                $"<polyline points='7,9 12,4 17,9' fill='none' stroke='#c89b3c' stroke-width='2'/>" +
                $"<line x1='6' y1='20' x2='18' y2='20' stroke='#8c6820' stroke-width='1.8'/>",
            "tank_gauge" =>
                $"<polygon points='5,4 19,4 21,6 21,18 19,20 5,20 3,18 3,6' fill='none' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<rect x='6' y='11' width='12' height='7' fill='{hex}'/>" +
                $"<line x1='6' y1='8' x2='10' y2='8' stroke='#7f8a8c' stroke-width='1.4'/>",
            "power_bolt" =>
                $"<polygon points='13,2 5,13 11,13 9,22 19,10 13,10' fill='{hex}' stroke='#c89b3c' stroke-width='1.2'/>",
            "coal_fuel" =>
                $"<polygon points='12,3 20,9 17,19 7,19 4,9' fill='none' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<polygon points='12,7 16,11 14,16 10,16 8,11' fill='{hex}'/>",
            _ =>
                $"<rect x='4' y='4' width='16' height='16' fill='none' stroke='{hex}' stroke-width='1.8'/>"
        };

        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='22' height='22' viewBox='0 0 24 24'>{body}</svg>";
        var img = new Image();
        ImageTexture? tex = img.LoadSvgFromString(svg, 1.5f) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
        IconCache[key] = tex;
        return tex;
    }

    public static Vector2[] BuildChamferPolygon(Rect2 r, float c)
    {
        float ch = Mathf.Min(c, Mathf.Min(r.Size.X, r.Size.Y) * 0.45f);
        float x0 = r.Position.X;
        float y0 = r.Position.Y;
        float x1 = r.End.X;
        float y1 = r.End.Y;
        return new[]
        {
            new Vector2(x0 + ch, y0),
            new Vector2(x1 - ch, y0),
            new Vector2(x1, y0 + ch),
            new Vector2(x1, y1 - ch),
            new Vector2(x1 - ch, y1),
            new Vector2(x0 + ch, y1),
            new Vector2(x0, y1 - ch),
            new Vector2(x0, y0 + ch)
        };
    }
}

public partial class CutCornerPanel : MarginContainer
{
    public float Chamfer { get; set; } = 10.0f;
    public Color FillColor { get; set; } = IndustrialTheme.GunmetalBase;
    public Color BorderColor { get; set; } = IndustrialTheme.Brass;
    public bool IsRecessed { get; set; }
    public bool ShowRivets { get; set; } = true;
    public bool ShowBrushedLines { get; set; } = true;
    public bool ShowBrassHairline { get; set; }
    public int PaddingH { get; set; } = 14;
    public int PaddingV { get; set; } = 10;

    public override void _Ready()
    {
        AddThemeConstantOverride("margin_left", PaddingH);
        AddThemeConstantOverride("margin_right", PaddingH);
        AddThemeConstantOverride("margin_top", PaddingV);
        AddThemeConstantOverride("margin_bottom", PaddingV);
    }

    public void AddContent(Control child)
    {
        AddChild(child);
    }

    public override void _Draw()
    {
        if (Size.X < 4.0f || Size.Y < 4.0f) return;

        var rect = new Rect2(Vector2.Zero, Size);
        Vector2[] poly = IndustrialTheme.BuildChamferPolygon(rect, Chamfer);
        DrawColoredPolygon(poly, FillColor);

        if (ShowBrushedLines && !IsRecessed)
        {
            Color lineCol = new(1.0f, 1.0f, 1.0f, 0.025f);
            for (float y = 4.0f; y < Size.Y - 4.0f; y += 4.0f)
            {
                float inset = y < Chamfer ? Chamfer - y : (y > Size.Y - Chamfer ? y - (Size.Y - Chamfer) : 0.0f);
                DrawLine(new Vector2(inset + 2.0f, y), new Vector2(Size.X - inset - 2.0f, y), lineCol, 1.0f);
            }
        }

        Color hiBevel = IsRecessed ? IndustrialTheme.GunmetalDark : IndustrialTheme.GunmetalRaised.Lightened(0.10f);
        Color loBevel = IsRecessed ? IndustrialTheme.GunmetalRaised : IndustrialTheme.GunmetalDark;

        DrawLine(poly[7], poly[0], hiBevel, 1.6f);
        DrawLine(poly[0], poly[1], hiBevel, 1.6f);
        DrawLine(poly[6], poly[7], hiBevel, 1.6f);

        DrawLine(poly[2], poly[3], loBevel, 1.8f);
        DrawLine(poly[3], poly[4], loBevel, 1.8f);
        DrawLine(poly[4], poly[5], loBevel, 1.8f);

        var closed = new Vector2[poly.Length + 1];
        poly.CopyTo(closed, 0);
        closed[poly.Length] = poly[0];
        DrawPolyline(closed, BorderColor, 1.4f);

        if (ShowBrassHairline && Size.X > 28.0f && Size.Y > 28.0f)
        {
            var inner = new Rect2(new Vector2(3.5f, 3.5f), Size - new Vector2(7.0f, 7.0f));
            Vector2[] innerPoly = IndustrialTheme.BuildChamferPolygon(inner, Mathf.Max(3.0f, Chamfer - 2.0f));
            var innerClosed = new Vector2[innerPoly.Length + 1];
            innerPoly.CopyTo(innerClosed, 0);
            innerClosed[innerPoly.Length] = innerPoly[0];
            DrawPolyline(innerClosed, new Color(IndustrialTheme.AgedBrass, 0.55f), 1.0f);
        }

        if (ShowRivets && Size.X > 36.0f && Size.Y > 24.0f)
        {
            float off = Mathf.Max(7.0f, Chamfer * 0.72f);
            DrawRivet(new Vector2(off, off));
            DrawRivet(new Vector2(Size.X - off, off));
            DrawRivet(new Vector2(off, Size.Y - off));
            DrawRivet(new Vector2(Size.X - off, Size.Y - off));
        }
    }

    private void DrawRivet(Vector2 p)
    {
        DrawRect(new Rect2(p - new Vector2(2.0f, 2.0f), new Vector2(4.0f, 4.0f)), IndustrialTheme.AgedBrass, true);
        DrawRect(new Rect2(p - new Vector2(1.0f, 1.0f), new Vector2(2.0f, 2.0f)), IndustrialTheme.Brass, true);
    }
}

public partial class AnalogBarGauge : Control
{
    public float Value01 { get; set; }
    public Color FillColor { get; set; } = IndustrialTheme.SignalFluid;
    public int Segments { get; set; } = 10;

    public AnalogBarGauge()
    {
        CustomMinimumSize = new Vector2(100, 16);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetValue(float value01, Color? color = null)
    {
        float clamped = Mathf.Clamp(value01, 0.0f, 1.0f);
        bool changed = Mathf.Abs(clamped - Value01) > 0.002f;
        Value01 = clamped;
        if (color.HasValue && color.Value != FillColor)
        {
            FillColor = color.Value;
            changed = true;
        }
        if (changed) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Size.X < 6.0f || Size.Y < 4.0f) return;

        var outer = new Rect2(Vector2.Zero, Size);
        DrawRect(outer, IndustrialTheme.RecessedWell, true);
        DrawRect(outer, IndustrialTheme.AgedBrass, false, 1.2f);

        float pad = 2.0f;
        float innerW = Size.X - pad * 2.0f;
        float innerH = Size.Y - pad * 2.0f;
        float fillW = innerW * Value01;
        if (fillW > 0.5f)
        {
            DrawRect(new Rect2(pad, pad, fillW, innerH), FillColor, true);
            DrawLine(new Vector2(pad, pad + 0.5f), new Vector2(pad + fillW, pad + 0.5f), FillColor.Lightened(0.22f), 1.0f);
        }

        Color tickCol = new(0.06f, 0.08f, 0.09f, 0.78f);
        for (int i = 1; i < Segments; i++)
        {
            float x = pad + (innerW * i / Segments);
            DrawLine(new Vector2(x, pad), new Vector2(x, Size.Y - pad), tickCol, 1.2f);
        }
    }
}
