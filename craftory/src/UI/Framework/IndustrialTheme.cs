using System.Collections.Generic;
using Godot;

namespace Craftory.UI;

/*
 * Shared industrial metal & brass UI theme, palette, fonts, keycap badges, and cached SVG icon generators
 * (GetStructureIcon, GetSvgIcon, GetItemIcon) used across all menus and HUDs.
 */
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
    private static readonly Dictionary<(string Id, uint Rgba32), ImageTexture?> SvgIconFastCache = new();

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

    /*
     * Builds a sharp-cornered StyleBoxFlat with uniform border width and industrial button padding.
     */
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

    /*
     * Applies IndustrialTheme normal/hover/pressed/disabled StyleBoxes, colors, and HeaderFont to a Button.
     */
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

    /*
     * Creates a horizontal aged-brass divider rule spanning its parent container width.
     */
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

    /*
     * Creates an uppercase condensed header Label styled with HeaderFont.
     */
    public static Label CreateHeaderLabel(string text, int fontSize = 15, Color? color = null)
    {
        var lbl = new Label { Text = text.ToUpperInvariant() };
        lbl.AddThemeFontOverride("font", HeaderFont);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? SteelText);
        return lbl;
    }

    /*
     * Creates a monospace data/telemetry Label styled with MonoFont.
     */
    public static Label CreateMonoLabel(string text, int fontSize = 13, Color? color = null)
    {
        var lbl = new Label { Text = text };
        lbl.AddThemeFontOverride("font", MonoFont);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color ?? SteelText);
        return lbl;
    }

    /*
     * Builds a chamfered keycap badge paired with an optional uppercase action label for HUD prompts.
     */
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

    /*
     * Generates and caches a 24x24 inline SVG icon for a StructureType tinted by accent color,
     * rasterized at 1.5x scale into an ImageTexture.
     */
    public static ImageTexture? GetStructureIcon(Craftory.Simulation.StructureType type, Color accent)
    {
        string hex = "#" + accent.ToHtml(false);
        string key = $"st_{type}_{hex}";
        if (IconCache.TryGetValue(key, out ImageTexture? cached)) return cached;

        string body = type switch
        {
            Craftory.Simulation.StructureType.Floor =>
                $"<polygon points='3,14 12,9 21,14 12,19' fill='{hex}' stroke='#d4d8d4' stroke-width='1.4'/>" +
                $"<polyline points='3,14 3,17 12,22 21,17 21,14' fill='none' stroke='#c89b3c' stroke-width='1.4'/>",
            Craftory.Simulation.StructureType.Wall =>
                $"<rect x='5' y='3' width='14' height='18' fill='none' stroke='{hex}' stroke-width='1.8'/>" +
                $"<line x1='5' y1='12' x2='19' y2='12' stroke='#c89b3c' stroke-width='1.4'/>" +
                $"<line x1='12' y1='3' x2='12' y2='21' stroke='#7f8a8c' stroke-width='1.2'/>",
            Craftory.Simulation.StructureType.Roof =>
                $"<polygon points='2,14 12,5 22,14' fill='{hex}' stroke='#d4d8d4' stroke-width='1.5'/>" +
                $"<line x1='4' y1='17' x2='20' y2='17' stroke='#c89b3c' stroke-width='1.8'/>",
            Craftory.Simulation.StructureType.Stairs =>
                $"<polyline points='3,20 8,20 8,15 13,15 13,10 18,10 18,5 21,5' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='3' y1='20' x2='21' y2='20' stroke='#c89b3c' stroke-width='1.5'/>",
            Craftory.Simulation.StructureType.Belt =>
                $"<rect x='2' y='7' width='20' height='10' fill='none' stroke='#7f8a8c' stroke-width='1.6'/>" +
                $"<polyline points='7,9 11,12 7,15' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<polyline points='13,9 17,12 13,15' fill='none' stroke='#c89b3c' stroke-width='2.0'/>",
            Craftory.Simulation.StructureType.Splitter =>
                $"<line x1='2' y1='12' x2='11' y2='12' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<polyline points='11,12 20,6' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<polyline points='11,12 20,18' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<rect x='8' y='9' width='6' height='6' fill='#c89b3c'/>",
            Craftory.Simulation.StructureType.Merger =>
                $"<polyline points='4,6 13,12' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<polyline points='4,18 13,12' fill='none' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='13' y1='12' x2='22' y2='12' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<rect x='10' y='9' width='6' height='6' fill='#c89b3c'/>",
            Craftory.Simulation.StructureType.SupportPole =>
                $"<line x1='7' y1='6' x2='7' y2='21' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<line x1='17' y1='6' x2='17' y2='21' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<rect x='4' y='4' width='16' height='3' fill='{hex}'/>" +
                $"<line x1='4' y1='21' x2='20' y2='21' stroke='#c89b3c' stroke-width='1.8'/>",
            Craftory.Simulation.StructureType.FluidPipe =>
                $"<rect x='2' y='9' width='20' height='6' fill='none' stroke='{hex}' stroke-width='1.8'/>" +
                $"<rect x='1' y='7' width='3' height='10' fill='#c89b3c'/>" +
                $"<rect x='20' y='7' width='3' height='10' fill='#c89b3c'/>",
            Craftory.Simulation.StructureType.PipeJunction =>
                $"<line x1='2' y1='12' x2='22' y2='12' stroke='{hex}' stroke-width='3.5'/>" +
                $"<line x1='12' y1='2' x2='12' y2='22' stroke='{hex}' stroke-width='3.5'/>" +
                $"<rect x='8' y='8' width='8' height='8' fill='#1e2326' stroke='#c89b3c' stroke-width='1.6'/>",
            Craftory.Simulation.StructureType.WaterPump =>
                $"<rect x='8' y='9' width='8' height='12' fill='none' stroke='{hex}' stroke-width='1.8'/>" +
                $"<line x1='12' y1='4' x2='12' y2='9' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<line x1='6' y1='4' x2='18' y2='4' stroke='#c89b3c' stroke-width='2.2'/>",
            Craftory.Simulation.StructureType.WaterTower =>
                $"<rect x='6' y='3' width='12' height='9' fill='{hex}' stroke='#c89b3c' stroke-width='1.5'/>" +
                $"<line x1='8' y1='12' x2='5' y2='21' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<line x1='16' y1='12' x2='19' y2='21' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<line x1='6' y1='17' x2='18' y2='17' stroke='#7f8a8c' stroke-width='1.2'/>",
            Craftory.Simulation.StructureType.WaterBoiler =>
                $"<rect x='3' y='10' width='15' height='10' fill='none' stroke='{hex}' stroke-width='1.8'/>" +
                $"<rect x='14' y='3' width='4' height='7' fill='#d4d8d4'/>" +
                $"<circle cx='8' cy='15' r='2.5' fill='#c89b3c'/>",
            Craftory.Simulation.StructureType.SteamMiner =>
                $"<rect x='6' y='4' width='12' height='7' fill='none' stroke='#d4d8d4' stroke-width='1.6'/>" +
                $"<polygon points='8,11 16,11 12,21' fill='{hex}'/>" +
                $"<line x1='4' y1='4' x2='20' y2='4' stroke='#c89b3c' stroke-width='1.8'/>",
            Craftory.Simulation.StructureType.ElectricMiner =>
                $"<rect x='5' y='4' width='14' height='8' fill='none' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<polygon points='7,12 17,12 12,22' fill='{hex}'/>",
            Craftory.Simulation.StructureType.LaserOpticMiner =>
                $"<polygon points='4,5 20,5 16,10 8,10' fill='none' stroke='#c89b3c' stroke-width='1.6'/>" +
                $"<line x1='12' y1='10' x2='12' y2='22' stroke='{hex}' stroke-width='2.6'/>",
            Craftory.Simulation.StructureType.ManualBloomery =>
                $"<polygon points='6,20 18,20 15,5 9,5' fill='none' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<rect x='9' y='13' width='6' height='5' fill='{hex}'/>",
            Craftory.Simulation.StructureType.Smelter =>
                $"<rect x='4' y='10' width='16' height='10' fill='none' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<rect x='6' y='3' width='4' height='7' fill='#c89b3c'/>" +
                $"<rect x='14' y='5' width='3' height='5' fill='#7f8a8c'/>" +
                $"<rect x='9' y='14' width='6' height='4' fill='{hex}'/>",
            Craftory.Simulation.StructureType.ChemicalReactor =>
                $"<rect x='4' y='4' width='6' height='12' fill='{hex}' stroke='#d4d8d4' stroke-width='1.4'/>" +
                $"<rect x='14' y='4' width='6' height='12' fill='#c89b3c' stroke='#d4d8d4' stroke-width='1.4'/>" +
                $"<rect x='3' y='16' width='18' height='5' fill='#2b3236'/>",
            Craftory.Simulation.StructureType.PcbAssembler =>
                $"<rect x='4' y='13' width='16' height='7' fill='none' stroke='#d4d8d4' stroke-width='1.6'/>" +
                $"<rect x='7' y='15' width='10' height='3' fill='{hex}'/>" +
                $"<polyline points='5,13 9,5 15,9' fill='none' stroke='#c89b3c' stroke-width='2.0'/>",
            Craftory.Simulation.StructureType.SteamTurbine =>
                $"<rect x='3' y='7' width='12' height='10' fill='none' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<circle cx='17' cy='12' r='5' fill='{hex}' stroke='#c89b3c' stroke-width='1.5'/>",
            Craftory.Simulation.StructureType.PowerPylon =>
                $"<polygon points='8,21 16,21 13,4 11,4' fill='none' stroke='#d4d8d4' stroke-width='1.6'/>" +
                $"<line x1='5' y1='8' x2='19' y2='8' stroke='#c89b3c' stroke-width='2.0'/>" +
                $"<circle cx='12' cy='3' r='2' fill='{hex}'/>",
            Craftory.Simulation.StructureType.LaserRelay =>
                $"<line x1='12' y1='13' x2='12' y2='21' stroke='#d4d8d4' stroke-width='2.2'/>" +
                $"<circle cx='12' cy='9' r='5' fill='none' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<circle cx='12' cy='9' r='2.2' fill='{hex}'/>",
            Craftory.Simulation.StructureType.PortalGate =>
                $"<rect x='5' y='3' width='14' height='18' fill='none' stroke='#c89b3c' stroke-width='2.2'/>" +
                $"<rect x='8' y='6' width='8' height='12' fill='{hex}'/>",
            Craftory.Simulation.StructureType.StorageDepot =>
                $"<rect x='3' y='5' width='18' height='14' fill='none' stroke='#d4d8d4' stroke-width='1.8'/>" +
                $"<line x1='3' y1='12' x2='21' y2='12' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<rect x='8' y='8' width='8' height='8' fill='{hex}'/>",
            Craftory.Simulation.StructureType.SlagSink =>
                $"<polygon points='3,5 21,5 17,13 7,13' fill='none' stroke='#c89b3c' stroke-width='1.8'/>" +
                $"<rect x='6' y='13' width='12' height='7' fill='{hex}' stroke='#d4d8d4' stroke-width='1.4'/>" +
                $"<line x1='9' y1='8' x2='15' y2='11' stroke='#b84a46' stroke-width='1.8'/>",
            Craftory.Simulation.StructureType.PipeValve =>
                $"<line x1='2' y1='15' x2='22' y2='15' stroke='{hex}' stroke-width='3.2'/>" +
                $"<line x1='12' y1='6' x2='12' y2='15' stroke='#d4d8d4' stroke-width='2.0'/>" +
                $"<circle cx='12' cy='6' r='4' fill='none' stroke='#b84a46' stroke-width='2.0'/>",
            _ =>
                $"<rect x='4' y='4' width='16' height='16' fill='none' stroke='{hex}' stroke-width='1.8'/>"
        };

        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'>{body}</svg>";
        var img = new Image();
        ImageTexture? tex = img.LoadSvgFromString(svg, 1.5f) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
        IconCache[key] = tex;
        return tex;
    }

    /*
     * Generates and caches a 22x22 HUD/tool/hazard inline SVG icon by symbolic id and optional primary
     * color, using a fast (id, Rgba32) tuple cache to avoid per-frame hex string allocations.
     */
    public static ImageTexture? GetSvgIcon(string id, Color? primaryOverride = null)
    {
        // Fast value-tuple lookup avoids per-frame ToHtml() allocations during live HUD polling.
        uint rgba = primaryOverride.HasValue ? primaryOverride.Value.ToRgba32() : 0xD4D8D4FFu;
        if (SvgIconFastCache.TryGetValue((id, rgba), out ImageTexture? fast)) return fast;

        string hex = primaryOverride.HasValue ? "#" + primaryOverride.Value.ToHtml(false) : "#d4d8d4";
        string key = $"{id}_{hex}";
        if (IconCache.TryGetValue(key, out ImageTexture? cached))
        {
            SvgIconFastCache[(id, rgba)] = cached;
            return cached;
        }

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
            "chisel" =>
                $"<polygon points='2,20 4,22 6,20 4,18' fill='#c89b3c' stroke='#8c6820' stroke-width='0.9'/>" +
                $"<polygon points='4,18 6,20 11,15 9,13' fill='#2b3236' stroke='#8c6820' stroke-width='1.2'/>" +
                $"<line x1='6' y1='16' x2='8' y2='18' stroke='#1e2326' stroke-width='1.1'/>" +
                $"<polygon points='9,13 11,15 13,13 11,11' fill='#c89b3c' stroke='#d4d8d4' stroke-width='0.9'/>" +
                $"<polygon points='11,11 13,13 18,8 16,6' fill='#7f8a8c' stroke='#d4d8d4' stroke-width='1.1'/>" +
                $"<polygon points='16,6 18,8 22,2 20,2' fill='{hex}' stroke='#d4d8d4' stroke-width='1.1'/>",
            "hazard_heat" =>
                $"<path d='M12 2 C15 7 19 10 19 15 A7 7 0 0 1 5 15 C5 11 8 8 10 6 C10 9 11 10 12 10 C11 7 12 4 12 2 Z' fill='{hex}' stroke='#c89b3c' stroke-width='1.3'/>",
            "hazard_cold" =>
                $"<line x1='12' y1='2' x2='12' y2='22' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='3' y1='7' x2='21' y2='17' stroke='{hex}' stroke-width='1.8'/>" +
                $"<line x1='21' y1='7' x2='3' y2='17' stroke='{hex}' stroke-width='1.8'/>" +
                $"<circle cx='12' cy='12' r='2.5' fill='#c89b3c'/>",
            "hazard_glare" =>
                $"<circle cx='12' cy='12' r='4.5' fill='{hex}' stroke='#c89b3c' stroke-width='1.5'/>" +
                $"<line x1='12' y1='2' x2='12' y2='5' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='12' y1='19' x2='12' y2='22' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='2' y1='12' x2='5' y2='12' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='19' y1='12' x2='22' y2='12' stroke='{hex}' stroke-width='2.0'/>" +
                $"<line x1='5' y1='5' x2='7' y2='7' stroke='#c89b3c' stroke-width='1.6'/>" +
                $"<line x1='17' y1='17' x2='19' y2='19' stroke='#c89b3c' stroke-width='1.6'/>" +
                $"<line x1='19' y1='5' x2='17' y2='7' stroke='#c89b3c' stroke-width='1.6'/>" +
                $"<line x1='7' y1='17' x2='5' y2='19' stroke='#c89b3c' stroke-width='1.6'/>",
            _ =>
                $"<rect x='4' y='4' width='16' height='16' fill='none' stroke='{hex}' stroke-width='1.8'/>"
        };

        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='22' height='22' viewBox='0 0 24 24'>{body}</svg>";
        var img = new Image();
        ImageTexture? tex = img.LoadSvgFromString(svg, 1.5f) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
        IconCache[key] = tex;
        SvgIconFastCache[(id, rgba)] = tex;
        return tex;
    }

    /*
     * Generates and caches a 24x24 inline SVG inventory icon for an ItemId using either custom
     * consumable silhouettes (WildBerry, RawMeat) or its ItemMeshKind shape tinted by ItemCatalog RGB.
     */
    public static ImageTexture? GetItemIcon(Craftory.Simulation.ItemId item)
    {
        string key = $"item_{item}";
        if (IconCache.TryGetValue(key, out ImageTexture? cached)) return cached;

        var (r, g, b) = Craftory.Simulation.ItemCatalog.GetColorRgb(item);
        Color col = new(r, g, b);
        string hex = "#" + col.ToHtml(false);
        string darkHex = "#" + (col * 0.65f).ToHtml(false);

        string body;
        if (item == Craftory.Simulation.ItemId.WildBerry)
        {
            body =
                $"<polygon points='12,4 7,9 12,11 17,9' fill='#4b7a3f' stroke='#66a870' stroke-width='1.1'/>" +
                $"<circle cx='9' cy='15' r='4.2' fill='{hex}' stroke='#c89b3c' stroke-width='1.1'/>" +
                $"<circle cx='15.5' cy='14.5' r='4.0' fill='{darkHex}' stroke='#c89b3c' stroke-width='1.1'/>" +
                $"<circle cx='12' cy='11' r='3.6' fill='{hex}' stroke='#d4d8d4' stroke-width='0.9'/>";
        }
        else if (item == Craftory.Simulation.ItemId.CactusFruit)
        {
            body =
                $"<polygon points='12,3 17,9 16,19 8,19 7,9' fill='{hex}' stroke='#c89b3c' stroke-width='1.3'/>" +
                $"<polygon points='10,3 12,6 14,3' fill='#e6c64a' stroke='#66a870' stroke-width='0.9'/>" +
                $"<line x1='9' y1='11' x2='15' y2='11' stroke='#d4d8d4' stroke-width='0.9'/>" +
                $"<line x1='9' y1='15' x2='15' y2='15' stroke='{darkHex}' stroke-width='1.0'/>";
        }
        else if (item == Craftory.Simulation.ItemId.RawMeat)
        {
            body =
                $"<line x1='15' y1='9' x2='20' y2='4' stroke='#d4d8d4' stroke-width='3.2' stroke-linecap='square'/>" +
                $"<rect x='18.5' y='2.5' width='3.2' height='3.2' fill='#c89b3c'/>" +
                $"<polygon points='4,14 9,8 17,8 20,13 15,20 7,20' fill='{hex}' stroke='#c89b3c' stroke-width='1.4'/>" +
                $"<polygon points='7,14 10,11 15,11 16,14 13,17 9,17' fill='{darkHex}'/>";
        }
        else
        {
            Craftory.Simulation.ItemMeshKind kind = Craftory.Simulation.ItemCatalog.GetMeshKind(item);
            body = kind switch
            {
                Craftory.Simulation.ItemMeshKind.RawOreChunk =>
                    $"<polygon points='12,3 20,8 18,18 11,21 4,16 5,7' fill='{hex}' stroke='#c89b3c' stroke-width='1.3'/>" +
                    $"<polygon points='12,3 18,9 12,13 6,8' fill='#d4d8d4' fill-opacity='0.28'/>",
                Craftory.Simulation.ItemMeshKind.Ingot =>
                    $"<polygon points='4,15 8,8 18,8 21,15' fill='{hex}' stroke='#c89b3c' stroke-width='1.3'/>" +
                    $"<polygon points='4,15 21,15 19,19 6,19' fill='{darkHex}' stroke='#d4d8d4' stroke-width='1.0'/>" +
                    $"<line x1='9' y1='10' x2='17' y2='10' stroke='#d4d8d4' stroke-width='1.1'/>",
                Craftory.Simulation.ItemMeshKind.Powder =>
                    $"<polygon points='3,19 9,10 12,7 16,11 21,19' fill='{hex}' stroke='#c89b3c' stroke-width='1.3'/>" +
                    $"<rect x='9' y='13' width='2' height='2' fill='#d4d8d4'/>" +
                    $"<rect x='14' y='15' width='2' height='2' fill='#d4d8d4'/>",
                Craftory.Simulation.ItemMeshKind.PlatePcb =>
                    $"<polygon points='5,5 19,5 21,7 21,17 19,19 5,19 3,17 3,7' fill='{hex}' stroke='#c89b3c' stroke-width='1.4'/>" +
                    $"<line x1='6' y1='9' x2='15' y2='9' stroke='#c89b3c' stroke-width='1.3'/>" +
                    $"<line x1='9' y1='15' x2='18' y2='15' stroke='#d4d8d4' stroke-width='1.2'/>" +
                    $"<rect x='14' y='8' width='3' height='3' fill='#d4d8d4'/>",
                _ =>
                    $"<rect x='6' y='5' width='12' height='14' fill='#121618' stroke='#c89b3c' stroke-width='1.5'/>" +
                    $"<rect x='8' y='10' width='8' height='7' fill='{hex}'/>" +
                    $"<rect x='5' y='3' width='14' height='3' fill='#7f8a8c'/>" +
                    $"<rect x='5' y='18' width='14' height='3' fill='#7f8a8c'/>"
            };
        }

        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'>{body}</svg>";
        var img = new Image();
        ImageTexture? tex = img.LoadSvgFromString(svg, 1.5f) == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
        IconCache[key] = tex;
        return tex;
    }

    /*
     * Computes the 8-vertex clockwise octagon polygon for a rectangle with 45-degree chamfered corners.
     */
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

/*
 * CutCornerPanel
 * Custom-drawn chamfered MarginContainer rendering brushed gunmetal plates, bevel highlights,
 * brass borders/hairlines, and corner rivets used as the base container across all Craftory UI.
 */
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

    /*
     * Applies PaddingH and PaddingV as MarginContainer theme margin overrides.
     */
    public override void _Ready()
    {
        AddThemeConstantOverride("margin_left", PaddingH);
        AddThemeConstantOverride("margin_right", PaddingH);
        AddThemeConstantOverride("margin_top", PaddingV);
        AddThemeConstantOverride("margin_bottom", PaddingV);
    }

    /*
     * Convenience wrapper adding a child Control inside the padded panel area.
     */
    public void AddContent(Control child)
    {
        AddChild(child);
    }

    /*
     * Draws the chamfered fill polygon, optional horizontal brushed-metal lines, top/bottom bevel
     * edges, outer border, inner brass hairline, and four corner rivets.
     */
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

    /*
     * Draws a 4x4 aged-brass rivet square with a 2x2 bright brass highlight at point p.
     */
    private void DrawRivet(Vector2 p)
    {
        DrawRect(new Rect2(p - new Vector2(2.0f, 2.0f), new Vector2(4.0f, 4.0f)), IndustrialTheme.AgedBrass, true);
        DrawRect(new Rect2(p - new Vector2(1.0f, 1.0f), new Vector2(2.0f, 2.0f)), IndustrialTheme.Brass, true);
    }
}

/*
 * AnalogBarGauge
 * Segmented industrial progress/vitals bar Control that suppresses redundant redraws when the
 * normalized [0..1] value changes by less than 0.004.
 */
public partial class AnalogBarGauge : Control
{
    public float Value01 { get; set; }
    public Color FillColor { get; set; } = IndustrialTheme.SignalFluid;
    public int Segments { get; set; } = 10;

    /*
     * Initializes default minimum size and MouseFilter.Ignore so gauges never block HUD clicks.
     */
    public AnalogBarGauge()
    {
        CustomMinimumSize = new Vector2(100, 16);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private float _lastDrawnValue = -1.0f;

    /*
     * Clamps value01 to [0..1], optionally updates FillColor, and queues a redraw only if the
     * visual state changed beyond the redraw threshold.
     */
    public void SetValue(float value01, Color? color = null)
    {
        float clamped = Mathf.Clamp(value01, 0.0f, 1.0f);
        Value01 = clamped;
        bool changed = Mathf.Abs(clamped - _lastDrawnValue) > 0.004f;
        if (color.HasValue && color.Value != FillColor)
        {
            FillColor = color.Value;
            changed = true;
        }
        if (changed)
        {
            _lastDrawnValue = clamped;
            QueueRedraw();
        }
    }

    /*
     * Renders the recessed well background, aged-brass frame, filled bar with top specular highlight,
     * and evenly spaced dark vertical segment divider ticks.
     */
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
