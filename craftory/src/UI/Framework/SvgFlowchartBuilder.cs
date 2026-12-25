using System.Text;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * SvgFlowchartBuilder
 * Generates procedural inline SVG diagrams (recipe flowcharts, power distribution pipeline,
 * transport legend, extraction diagrams, item thumbnails, and mineral cards) and rasterizes them
 * into Godot ImageTextures for EncyclopediaMenu and IndustrialTheme.
 */
public static class SvgFlowchartBuilder
{
    /*
     * Builds and rasterizes a 560x114 recipe flowchart SVG showing inputs, belt/pipe flow arrows,
     * the center machine thumbnail, power delta, and output pills (or MW grid output for generators).
     */
    public static ImageTexture? BuildRecipeSvgTexture(RecipeDef recipe)
    {
        const int w = 560;
        const int h = 114;
        var sb = new StringBuilder(2048);

        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>");
        sb.Append($"<polygon points='8,1 {w - 8},1 {w - 1},8 {w - 1},{h - 8} {w - 8},{h - 1} 8,{h - 1} 1,{h - 8} 1,8' fill='#121618' stroke='#8c6820' stroke-width='1.5'/>");

        sb.Append($"<text x='14' y='18' font-family='sans-serif' font-size='11' font-weight='bold' fill='#c89b3c'>ERA {recipe.Era} · {Escape(recipe.Title.ToUpperInvariant())}</text>");
        if (recipe.PowerMw < -0.01f)
        {
            sb.Append($"<text x='{w - 14}' y='18' text-anchor='end' font-family='sans-serif' font-size='11' font-weight='bold' fill='#64e888'>+{-recipe.PowerMw:F0} MW</text>");
        }
        else if (recipe.PowerMw > 0.01f)
        {
            sb.Append($"<text x='{w - 14}' y='18' text-anchor='end' font-family='sans-serif' font-size='11' font-weight='bold' fill='#b488ff'>-{recipe.PowerMw:F0} MW</text>");
        }

        int inCount = recipe.Inputs.Length;
        for (int i = 0; i < inCount; i++)
        {
            RecipeIngredient ing = recipe.Inputs[i];
            float cy = ComputeRowY(i, inCount, 30, h - 10);
            bool isFluid = ItemCatalog.IsFluid(ing.Item);
            string hex = ItemHex(ing.Item);

            sb.Append($"<rect x='14' y='{cy - 11:F0}' width='134' height='22' rx='5' fill='#1e2624' stroke='{hex}' stroke-width='1.4'/>");
            sb.Append($"<circle cx='25' cy='{cy:F0}' r='5' fill='{hex}'/>");
            sb.Append($"<text x='35' y='{cy + 4:F0}' font-family='sans-serif' font-size='10' fill='#e8f0ec'>{ing.Count}x {Escape(ItemCatalog.GetDisplayName(ing.Item))}</text>");

            AppendFlowArrow(sb, 152, cy, 226, 62, isFluid);
        }

        AppendMachineThumbnail(sb, recipe.Machine, 232, 26, 96, 64);
        sb.Append($"<text x='280' y='104' text-anchor='middle' font-family='sans-serif' font-size='10' font-weight='bold' fill='#d6e6dc'>{Escape(GetMachineShortName(recipe.Machine))}</text>");

        int outCount = recipe.Outputs.Length;
        if (outCount == 0 && recipe.PowerMw < -0.01f)
        {
            AppendPowerArrow(sb, 332, 62, 404, 62);
            sb.Append("<rect x='408' y='48' width='138' height='28' rx='5' fill='#1b2b20' stroke='#5ce684' stroke-width='1.6'/>");
            sb.Append($"<text x='477' y='66' text-anchor='middle' font-family='sans-serif' font-size='11' font-weight='bold' fill='#82f8a4'>+{-recipe.PowerMw:F0} MW GRID</text>");
        }
        else
        {
            for (int i = 0; i < outCount; i++)
            {
                RecipeIngredient o = recipe.Outputs[i];
                float cy = ComputeRowY(i, outCount, 30, h - 10);
                bool isFluid = ItemCatalog.IsFluid(o.Item);
                string hex = ItemHex(o.Item);

                AppendFlowArrow(sb, 332, 62, 404, cy, isFluid);
                sb.Append($"<rect x='408' y='{cy - 11:F0}' width='138' height='22' rx='5' fill='#1e2624' stroke='{hex}' stroke-width='1.4'/>");
                sb.Append($"<circle cx='419' cy='{cy:F0}' r='5' fill='{hex}'/>");
                sb.Append($"<text x='429' y='{cy + 4:F0}' font-family='sans-serif' font-size='10' fill='#e8f0ec'>{o.Count}x {Escape(ItemCatalog.GetDisplayName(o.Item))}</text>");
            }
        }

        sb.Append("</svg>");
        return RenderSvg(sb.ToString());
    }

    /*
     * Builds and rasterizes the 560x132 power distribution diagram (Water Boiler -> Steam Turbine
     * -> Power Pylon -> Optical Laser Relay -> Portal Gate).
     */
    public static ImageTexture? BuildPowerChainSvgTexture()
    {
        const int w = 560;
        const int h = 132;
        var sb = new StringBuilder(2048);

        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>");
        sb.Append($"<polygon points='8,1 {w - 8},1 {w - 1},8 {w - 1},{h - 8} {w - 8},{h - 1} 8,{h - 1} 1,{h - 8} 1,8' fill='#121618' stroke='#c89b3c' stroke-width='1.5'/>");
        sb.Append("<text x='14' y='19' font-family='sans-serif' font-size='11' font-weight='bold' fill='#c89b3c'>POWER DISTRIBUTION PIPELINE (STEAM → PYLONS → OPTICAL LASER RELAYS)</text>");

        AppendMachineThumbnail(sb, MachineKind.WaterBoiler, 16, 32, 82, 58);
        sb.Append("<text x='57' y='105' text-anchor='middle' font-family='sans-serif' font-size='9.5' font-weight='bold' fill='#d6e6dc'>Water Boiler</text>");
        sb.Append("<text x='57' y='118' text-anchor='middle' font-family='sans-serif' font-size='8.5' fill='#74d8e8'>Steam</text>");

        AppendFlowArrow(sb, 102, 61, 140, 61, isFluid: true);

        AppendMachineThumbnail(sb, MachineKind.SteamTurbine, 144, 32, 82, 58);
        sb.Append("<text x='185' y='105' text-anchor='middle' font-family='sans-serif' font-size='9.5' font-weight='bold' fill='#d6e6dc'>Steam Turbine</text>");
        sb.Append("<text x='185' y='118' text-anchor='middle' font-family='sans-serif' font-size='8.5' fill='#64e888'>+40 MW</text>");

        AppendPowerArrow(sb, 230, 61, 268, 61);

        AppendMachineThumbnail(sb, MachineKind.PowerPylon, 272, 32, 82, 58);
        sb.Append("<text x='313' y='105' text-anchor='middle' font-family='sans-serif' font-size='9.5' font-weight='bold' fill='#d6e6dc'>Power Pylon</text>");
        sb.Append("<text x='313' y='118' text-anchor='middle' font-family='sans-serif' font-size='8.5' fill='#b488ff'>35m Grid</text>");

        AppendPowerArrow(sb, 358, 61, 396, 61);

        AppendMachineThumbnail(sb, MachineKind.LaserRelay, 400, 32, 82, 58);
        sb.Append("<text x='441' y='105' text-anchor='middle' font-family='sans-serif' font-size='9.5' font-weight='bold' fill='#d6e6dc'>Laser Relay</text>");
        sb.Append("<text x='441' y='118' text-anchor='middle' font-family='sans-serif' font-size='8.5' fill='#56f0ff'>250m Beam</text>");

        sb.Append("<text x='522' y='56' text-anchor='middle' font-family='sans-serif' font-size='9' fill='#e6e6e6'>Portal</text>");
        sb.Append("<text x='522' y='70' text-anchor='middle' font-family='sans-serif' font-size='9' font-weight='bold' fill='#b488ff'>50 MW</text>");
        AppendPowerArrow(sb, 484, 61, 502, 61);

        sb.Append("</svg>");
        return RenderSvg(sb.ToString());
    }

    /*
     * Builds and rasterizes the 560x34 legend strip distinguishing conveyor belts, fluid pipes,
     * and MW power arrows.
     */
    public static ImageTexture? BuildLegendSvgTexture()
    {
        const int w = 560;
        const int h = 34;
        var sb = new StringBuilder(1024);

        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>");
        sb.Append($"<rect x='1' y='1' width='{w - 2}' height='{h - 2}' rx='6' fill='#111615' stroke='#2c3733' stroke-width='1'/>");

        AppendFlowArrow(sb, 14, 17, 62, 17, isFluid: false);
        sb.Append("<text x='70' y='21' font-family='sans-serif' font-size='10' fill='#e8d284'>Conveyor Belt (Solids)</text>");

        AppendFlowArrow(sb, 204, 17, 252, 17, isFluid: true);
        sb.Append("<text x='260' y='21' font-family='sans-serif' font-size='10' fill='#66e2f0'>Fluid Pipe (Water / Steam / Gas)</text>");

        AppendPowerArrow(sb, 434, 17, 480, 17);
        sb.Append("<text x='488' y='21' font-family='sans-serif' font-size='10' fill='#c69cff'>Power (MW)</text>");

        sb.Append("</svg>");
        return RenderSvg(sb.ToString());
    }

    /*
     * Builds and rasterizes a 560x114 extraction diagram mapping a natural resource source through
     * its extractor machine thumbnail to the extracted item output.
     */
    public static ImageTexture? BuildExtractionSvgTexture(ItemId item, string sourceLabel, MachineKind extractor)
    {
        const int w = 560;
        const int h = 114;
        bool isFluid = ItemCatalog.IsFluid(item);
        string hex = ItemHex(item);
        var sb = new StringBuilder(1536);

        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>");
        sb.Append($"<polygon points='8,1 {w - 8},1 {w - 1},8 {w - 1},{h - 8} {w - 8},{h - 1} 8,{h - 1} 1,{h - 8} 1,8' fill='#121618' stroke='#8c6820' stroke-width='1.5'/>");
        sb.Append($"<text x='14' y='18' font-family='sans-serif' font-size='11' font-weight='bold' fill='#c89b3c'>EXTRACTION · {Escape(ItemCatalog.GetDisplayName(item).ToUpperInvariant())}</text>");

        sb.Append($"<rect x='14' y='46' width='136' height='32' rx='4' fill='#1b2220' stroke='{hex}' stroke-width='1.5'/>");
        sb.Append($"<text x='82' y='66' text-anchor='middle' font-family='sans-serif' font-size='10' font-weight='bold' fill='#e8f0ec'>{Escape(sourceLabel)}</text>");

        AppendFlowArrow(sb, 154, 62, 226, 62, isFluid);
        AppendMachineThumbnail(sb, extractor, 232, 26, 96, 64);
        sb.Append($"<text x='280' y='104' text-anchor='middle' font-family='sans-serif' font-size='10' font-weight='bold' fill='#d6e6dc'>{Escape(GetMachineShortName(extractor))}</text>");

        AppendFlowArrow(sb, 332, 62, 404, 62, isFluid);
        sb.Append($"<rect x='408' y='48' width='138' height='28' rx='4' fill='#1e2624' stroke='{hex}' stroke-width='1.5'/>");
        sb.Append($"<circle cx='420' cy='62' r='5' fill='{hex}'/>");
        sb.Append($"<text x='431' y='66' font-family='sans-serif' font-size='10' fill='#e8f0ec'>1x {Escape(ItemCatalog.GetDisplayName(item))}</text>");

        sb.Append("</svg>");
        return RenderSvg(sb.ToString());
    }

    /*
     * Generates a square chamfered SVG icon for an ItemId using its ItemMeshKind silhouette
     * (raw ore chunk, ingot, powder, plate/PCB, or canister) tinted by ItemCatalog color.
     */
    public static ImageTexture? BuildItemThumbnailSvgTexture(ItemId item, int size = 48)
    {
        string hex = ItemHex(item);
        ItemMeshKind kind = ItemCatalog.GetMeshKind(item);
        string shape = kind switch
        {
            ItemMeshKind.RawOreChunk =>
                $"<polygon points='24,7 38,14 41,28 31,41 14,39 8,24 14,12' fill='{hex}' stroke='#d4d8d4' stroke-width='1.5'/>" +
                "<polyline points='24,7 22,23 38,14' fill='none' stroke='#121618' stroke-width='1.2'/>" +
                "<polyline points='22,23 14,39' fill='none' stroke='#121618' stroke-width='1.2'/>",
            ItemMeshKind.Ingot =>
                $"<polygon points='9,28 16,15 39,15 34,28' fill='{hex}' stroke='#d4d8d4' stroke-width='1.5'/>" +
                $"<polygon points='9,28 34,28 34,35 9,35' fill='#1e2326' stroke='{hex}' stroke-width='1.4'/>",
            ItemMeshKind.Powder =>
                $"<polygon points='7,36 24,13 41,36' fill='{hex}' stroke='#d4d8d4' stroke-width='1.5'/>" +
                "<line x1='15' y1='31' x2='33' y2='31' stroke='#121618' stroke-width='1.2'/>",
            ItemMeshKind.PlatePcb =>
                $"<rect x='9' y='12' width='30' height='24' fill='{hex}' stroke='#c89b3c' stroke-width='1.6'/>" +
                "<line x1='14' y1='19' x2='28' y2='19' stroke='#c89b3c' stroke-width='1.4'/>" +
                "<line x1='18' y1='27' x2='34' y2='27' stroke='#d4d8d4' stroke-width='1.4'/>" +
                "<circle cx='33' cy='18' r='2.5' fill='#c89b3c'/>",
            _ =>
                $"<rect x='15' y='11' width='18' height='26' fill='{hex}' stroke='#d4d8d4' stroke-width='1.5'/>" +
                "<rect x='13' y='9' width='22' height='4' fill='#c89b3c'/>" +
                "<rect x='13' y='35' width='22' height='4' fill='#c89b3c'/>"
        };

        string svg =
            $"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}' viewBox='0 0 48 48'>" +
            "<polygon points='6,1 42,1 47,6 47,42 42,47 6,47 1,42 1,6' fill='#121618' stroke='#8c6820' stroke-width='1.5'/>" +
            shape +
            "</svg>";
        return RenderSvg(svg);
    }

    /*
     * Generates a 274x54 mineral reference card SVG with ore crystal graphic, chemical symbol badge,
     * uppercase ore name, and native biome tag.
     */
    public static ImageTexture? BuildMineralCardSvgTexture(ItemId ore, string symbol, string biomeTag)
    {
        const int w = 274;
        const int h = 54;
        string hex = ItemHex(ore);
        string name = Escape(ItemCatalog.GetDisplayName(ore).ToUpperInvariant());
        var sb = new StringBuilder(1024);

        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>");
        sb.Append($"<polygon points='6,1 {w - 6},1 {w - 1},6 {w - 1},{h - 6} {w - 6},{h - 1} 6,{h - 1} 1,{h - 6} 1,6' fill='#121618' stroke='#8c6820' stroke-width='1.4'/>");

        sb.Append($"<polygon points='12,38 22,14 34,20 42,38' fill='{hex}' stroke='#d4d8d4' stroke-width='1.2'/>");
        sb.Append($"<polygon points='22,14 28,38 38,38 34,20' fill='#0d1012' opacity='0.28'/>");

        sb.Append($"<rect x='48' y='10' width='40' height='34' fill='#1e2326' stroke='#c89b3c' stroke-width='1.3'/>");
        sb.Append($"<text x='68' y='32' text-anchor='middle' font-family='monospace' font-size='13' font-weight='bold' fill='#c89b3c'>{Escape(symbol)}</text>");

        sb.Append($"<text x='98' y='24' font-family='sans-serif' font-size='11.5' font-weight='bold' fill='#d4d8d4'>{name}</text>");
        sb.Append($"<text x='98' y='41' font-family='monospace' font-size='10' fill='#7f8a8c'>{Escape(biomeTag.ToUpperInvariant())}</text>");
        sb.Append("</svg>");
        return RenderSvg(sb.ToString());
    }

    /*
     * Appends an SVG directional flow arrow styled as a cyan dashed fluid pipe (isFluid=true)
     * or a brass-dashed dark steel conveyor belt (isFluid=false).
     */
    private static void AppendFlowArrow(StringBuilder sb, float x0, float y0, float x1, float y1, bool isFluid)
    {
        float mx = (x0 + x1) * 0.5f;
        float my = (y0 + y1) * 0.5f;
        if (isFluid)
        {
            sb.Append($"<line x1='{x0:F0}' y1='{y0:F0}' x2='{x1 - 7:F0}' y2='{y1:F0}' stroke='#26889a' stroke-width='6' stroke-linecap='round'/>");
            sb.Append($"<line x1='{x0:F0}' y1='{y0:F0}' x2='{x1 - 7:F0}' y2='{y1:F0}' stroke='#5ee4f5' stroke-width='2.2' stroke-dasharray='5,4'/>");
            sb.Append($"<polygon points='{x1:F0},{y1:F0} {x1 - 9:F0},{y1 - 5:F0} {x1 - 9:F0},{y1 + 5:F0}' fill='#5ee4f5'/>");
        }
        else
        {
            sb.Append($"<line x1='{x0:F0}' y1='{y0:F0}' x2='{x1 - 7:F0}' y2='{y1:F0}' stroke='#383e42' stroke-width='6' stroke-linecap='butt'/>");
            sb.Append($"<line x1='{x0:F0}' y1='{y0:F0}' x2='{x1 - 7:F0}' y2='{y1:F0}' stroke='#e4b838' stroke-width='2' stroke-dasharray='4,4'/>");
            sb.Append($"<polygon points='{x1:F0},{y1:F0} {x1 - 9:F0},{y1 - 5:F0} {x1 - 9:F0},{y1 + 5:F0}' fill='#e4b838'/>");
        }
        sb.Append($"<circle cx='{mx:F0}' cy='{my:F0}' r='1.2' fill='#ffffff' opacity='0.35'/>");
    }

    /*
     * Appends a purple dashed SVG power-transfer arrow between electrical nodes.
     */
    private static void AppendPowerArrow(StringBuilder sb, float x0, float y0, float x1, float y1)
    {
        sb.Append($"<line x1='{x0:F0}' y1='{y0:F0}' x2='{x1 - 6:F0}' y2='{y1:F0}' stroke='#9c68ff' stroke-width='2.5' stroke-dasharray='4,3'/>");
        sb.Append($"<polygon points='{x1:F0},{y1:F0} {x1 - 8:F0},{y1 - 4:F0} {x1 - 8:F0},{y1 + 4:F0}' fill='#c69cff'/>");
    }

    /*
     * Appends a framed vector silhouette thumbnail representing the specified MachineKind inside (x, y, w, h).
     */
    private static void AppendMachineThumbnail(StringBuilder sb, MachineKind kind, int x, int y, int w, int h)
    {
        sb.Append($"<rect x='{x}' y='{y}' width='{w}' height='{h}' rx='7' fill='#1c2322' stroke='#4a5c55' stroke-width='1.4'/>");
        int cx = x + w / 2;
        int cy = y + h / 2;

        switch (kind)
        {
            case MachineKind.WaterBoiler:
                sb.Append($"<rect x='{cx - 22}' y='{cy - 8}' width='40' height='22' rx='6' fill='#6d787d' stroke='#c49b46' stroke-width='2'/>");
                sb.Append($"<rect x='{cx + 10}' y='{cy - 22}' width='8' height='16' fill='#464d52'/>");
                sb.Append($"<circle cx='{cx - 12}' cy='{cy + 3}' r='5' fill='#e6e0c8' stroke='#c49b46' stroke-width='1.5'/>");
                break;

            case MachineKind.WaterPump:
                sb.Append($"<rect x='{cx - 10}' y='{cy - 6}' width='20' height='26' rx='3' fill='#667078' stroke='#c49b46' stroke-width='1.5'/>");
                sb.Append($"<line x1='{cx - 16}' y1='{cy - 14}' x2='{cx + 16}' y2='{cy - 14}' stroke='#d8b048' stroke-width='3'/>");
                sb.Append($"<line x1='{cx}' y1='{cy - 14}' x2='{cx}' y2='{cy - 6}' stroke='#a2aeb5' stroke-width='2.5'/>");
                break;

            case MachineKind.WaterTower:
                sb.Append($"<line x1='{cx - 12}' y1='{cy + 2}' x2='{cx - 16}' y2='{cy + 24}' stroke='#78828a' stroke-width='2.5'/>");
                sb.Append($"<line x1='{cx + 12}' y1='{cy + 2}' x2='{cx + 16}' y2='{cy + 24}' stroke='#78828a' stroke-width='2.5'/>");
                sb.Append($"<rect x='{cx - 16}' y='{cy - 18}' width='32' height='22' rx='4' fill='#2d8ca8' stroke='#b89242' stroke-width='1.8'/>");
                break;

            case MachineKind.SteamMiner:
            case MachineKind.ElectricMiner:
            case MachineKind.LaserOpticMiner:
                string headCol = kind == MachineKind.LaserOpticMiner ? "#40e8ff" : kind == MachineKind.ElectricMiner ? "#d89c38" : "#8b9499";
                sb.Append($"<rect x='{cx - 18}' y='{cy - 18}' width='36' height='18' rx='3' fill='#5a6368'/>");
                sb.Append($"<polygon points='{cx - 10},{cy + 2} {cx + 10},{cy + 2} {cx},{cy + 24}' fill='{headCol}'/>");
                break;

            case MachineKind.ManualBloomery:
            case MachineKind.Smelter:
                sb.Append($"<polygon points='{cx - 18},{cy + 20} {cx + 18},{cy + 20} {cx + 12},{cy - 18} {cx - 12},{cy - 18}' fill='#64605c'/>");
                sb.Append($"<rect x='{cx - 9}' y='{cy + 4}' width='18' height='10' rx='2' fill='#ff6e1a'/>");
                break;

            case MachineKind.ChemicalReactor:
                sb.Append($"<rect x='{cx - 22}' y='{cy + 6}' width='44' height='14' rx='2' fill='#556066'/>");
                sb.Append($"<rect x='{cx - 18}' y='{cy - 18}' width='14' height='24' rx='3' fill='#44b878' stroke='#8ca0a8' stroke-width='1.5'/>");
                sb.Append($"<rect x='{cx + 4}' y='{cy - 18}' width='14' height='24' rx='3' fill='#bdd446' stroke='#8ca0a8' stroke-width='1.5'/>");
                break;

            case MachineKind.PcbAssembler:
                sb.Append($"<rect x='{cx - 22}' y='{cy + 2}' width='44' height='16' rx='2' fill='#5a6268'/>");
                sb.Append($"<rect x='{cx - 14}' y='{cy - 2}' width='28' height='6' fill='#288644'/>");
                sb.Append($"<polyline points='{cx - 16},{cy + 2} {cx - 6},{cy - 16} {cx + 8},{cy - 6}' fill='none' stroke='#dfb238' stroke-width='3'/>");
                break;

            case MachineKind.SteamTurbine:
                sb.Append($"<rect x='{cx - 22}' y='{cy - 6}' width='36' height='20' rx='5' fill='#667078'/>");
                sb.Append($"<circle cx='{cx + 14}' cy='{cy + 4}' r='10' fill='#c6783e' stroke='#e6be58' stroke-width='1.5'/>");
                break;

            case MachineKind.PowerPylon:
                sb.Append($"<polygon points='{cx - 10},{cy + 22} {cx + 10},{cy + 22} {cx + 3},{cy - 18} {cx - 3},{cy - 18}' fill='#707a82'/>");
                sb.Append($"<line x1='{cx - 18}' y1='{cy - 10}' x2='{cx + 18}' y2='{cy - 10}' stroke='#a8b4bc' stroke-width='2.5'/>");
                sb.Append($"<circle cx='{cx}' cy='{cy - 20}' r='3.5' fill='#4ce6ff'/>");
                break;

            case MachineKind.LaserRelay:
                sb.Append($"<rect x='{cx - 12}' y='{cy + 14}' width='24' height='8' fill='#4b5258'/>");
                sb.Append($"<rect x='{cx - 5}' y='{cy - 4}' width='10' height='18' fill='#828c96'/>");
                sb.Append($"<circle cx='{cx}' cy='{cy - 10}' r='10' fill='#384048' stroke='#e0b444' stroke-width='2'/>");
                sb.Append($"<circle cx='{cx}' cy='{cy - 10}' r='5' fill='#44f0ff'/>");
                break;

            case MachineKind.PortalGate:
                sb.Append($"<rect x='{cx - 18}' y='{cy - 18}' width='36' height='38' rx='4' fill='none' stroke='#8a72c8' stroke-width='4'/>");
                sb.Append($"<rect x='{cx - 12}' y='{cy - 12}' width='24' height='28' rx='2' fill='#3ec4ff' opacity='0.65'/>");
                break;

            case MachineKind.ConcreteMixer:
                sb.Append($"<rect x='{cx - 18}' y='{cy - 4}' width='36' height='22' rx='3' fill='#5a5c58' stroke='#d6a234' stroke-width='2'/>");
                sb.Append($"<circle cx='{cx}' cy='{cy + 6}' r='9' fill='#d6a234'/>");
                break;

            case MachineKind.Pumpjack:
                sb.Append($"<rect x='{cx - 14}' y='{cy + 14}' width='28' height='6' fill='#3b4044'/>");
                sb.Append($"<line x1='{cx - 8}' y1='{cy + 14}' x2='{cx}' y2='{cy - 8}' stroke='#8c949c' stroke-width='3'/>");
                sb.Append($"<line x1='{cx + 8}' y1='{cy + 14}' x2='{cx}' y2='{cy - 8}' stroke='#8c949c' stroke-width='3'/>");
                sb.Append($"<line x1='{cx - 16}' y1='{cy - 12}' x2='{cx + 16}' y2='{cy - 4}' stroke='#dca028' stroke-width='4'/>");
                break;

            case MachineKind.CrackingTower:
                sb.Append($"<rect x='{cx - 10}' y='{cy - 18}' width='20' height='38' rx='4' fill='#5e6870' stroke='#c87434' stroke-width='2'/>");
                sb.Append($"<line x1='{cx - 10}' y1='{cy - 4}' x2='{cx + 10}' y2='{cy - 4}' stroke='#2a3034' stroke-width='2'/>");
                sb.Append($"<line x1='{cx - 10}' y1='{cy + 8}' x2='{cx + 10}' y2='{cy + 8}' stroke='#2a3034' stroke-width='2'/>");
                break;

            case MachineKind.FlareStack:
                sb.Append($"<rect x='{cx - 4}' y='{cy - 8}' width='8' height='28' fill='#666c72'/>");
                sb.Append($"<polygon points='{cx - 6},{cy - 8} {cx},{cy - 22} {cx + 6},{cy - 8}' fill='#ff8c24'/>");
                break;
        }
    }

    /*
     * Evenly distributes row center Y coordinates between top and bottom for multi-row input/output stacks.
     */
    private static float ComputeRowY(int index, int count, float top, float bottom)
    {
        if (count <= 1) return (top + bottom) * 0.5f;
        float span = bottom - top;
        return top + (index + 0.5f) * (span / count);
    }

    /*
     * Converts an ItemId's ItemCatalog RGB float triplet into an HTML #RRGGBB hex string.
     */
    private static string ItemHex(ItemId item)
    {
        var (r, g, b) = ItemCatalog.GetColorRgb(item);
        int ri = Mathf.Clamp(Mathf.RoundToInt(r * 255), 0, 255);
        int gi = Mathf.Clamp(Mathf.RoundToInt(g * 255), 0, 255);
        int bi = Mathf.Clamp(Mathf.RoundToInt(b * 255), 0, 255);
        return $"#{ri:X2}{gi:X2}{bi:X2}";
    }

    /*
     * Returns a compact machine display name for SVG diagram labels.
     */
    private static string GetMachineShortName(MachineKind k) => k switch
    {
        MachineKind.WaterBoiler => "Water Boiler",
        MachineKind.WaterPump => "Water Pump",
        MachineKind.WaterTower => "Water Tower",
        MachineKind.SteamMiner => "Steam Miner",
        MachineKind.ElectricMiner => "Electric Miner",
        MachineKind.LaserOpticMiner => "Laser Miner",
        MachineKind.ManualBloomery => "Bloomery",
        MachineKind.Smelter => "Smelter",
        MachineKind.ChemicalReactor => "Chem Reactor",
        MachineKind.PcbAssembler => "PCB Assembler",
        MachineKind.SteamTurbine => "Steam Turbine",
        MachineKind.PowerPylon => "Power Pylon",
        MachineKind.LaserRelay => "Laser Relay",
        MachineKind.PortalGate => "Portal Gate",
        MachineKind.ConcreteMixer => "Concrete Mixer",
        MachineKind.Pumpjack => "Pumpjack",
        MachineKind.CrackingTower => "Cracking Tower",
        MachineKind.FlareStack => "Flare Stack",
        _ => k.ToString()
    };

    /*
     * Escapes XML special characters (&, <, >) before interpolating text into SVG markup.
     */
    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /*
     * Rasterizes an SVG markup string at 1.5x scale into a Godot ImageTexture, or null on parse error.
     */
    private static ImageTexture? RenderSvg(string svg)
    {
        // Rasterize at 1.5x scale so diagram text and fine strokes stay sharp on HiDPI displays.
        var img = new Image();
        Error err = img.LoadSvgFromString(svg, 1.5f);
        if (err != Error.Ok) return null;
        return ImageTexture.CreateFromImage(img);
    }
}
