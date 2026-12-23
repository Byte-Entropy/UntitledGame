using System;
using System.Text;
using Craftory.Interaction;
using Craftory.Rendering;
using Godot;

namespace Craftory.UI;

/*
 * Full-screen sector insertion loading overlay. Polls WorldTerrainView.GetChunkLoadProgressAround
 * around the player's target coordinates, then releases PlayerController into the world/cloud-drop.
 */
public partial class LoadingScreen : CanvasLayer
{
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }

    private static readonly string[] FunnyTips =
    {
        "REMINDER: Slag does not disappear if you simply stop looking at it.",
        "OSHA has not yet charted this sector. Avoid stepping off unrailed foundations.",
        "If the boiler stops hissing, either you are out of coal or you should run.",
        "Companion dogs are rated for 0% factory efficiency and 100% morale.",
        "Overclocking past 100% voids your warranty, your power grid, and your coal supply.",
        "Pro tip: Water does not climb uphill out of sheer politeness. Use a pump.",
        "If a laser relay beam turns red, something expensive is standing in the way.",
        "Lead solder builds character. RoHS tin solder builds microchips."
    };

    private static readonly (string Title, string Caption, string Svg)[] PreviewCards =
    {
        (
            "SECTOR 01 Â· SPAWN BASIN",
            "Steam boilers, bloomeries, and timber flats â€” ideal for first-era automation.",
            "<svg xmlns='http://www.w3.org/2000/svg' width='360' height='220' viewBox='0 0 360 220'>"
            + "<rect width='360' height='220' fill='#14191c'/>"
            + "<polygon points='0,145 95,118 185,134 275,112 360,130 360,220 0,220' fill='#28352d'/>"
            + "<polygon points='0,168 120,152 250,164 360,148 360,220 0,220' fill='#1f2924'/>"
            + "<rect x='95' y='110' width='48' height='46' fill='#384044' stroke='#c89b3c' stroke-width='2'/>"
            + "<rect x='112' y='74' width='14' height='36' fill='#2b3236' stroke='#c89b3c' stroke-width='1.5'/>"
            + "<circle cx='120' cy='58' r='10' fill='#d4d8d4' fill-opacity='0.35'/>"
            + "<circle cx='132' cy='44' r='13' fill='#d4d8d4' fill-opacity='0.22'/>"
            + "<line x1='143' y1='138' x2='255' y2='138' stroke='#c9743a' stroke-width='6'/>"
            + "<rect x='235' y='100' width='52' height='54' fill='#2b3236' stroke='#4da3a8' stroke-width='2'/>"
            + "<rect x='247' y='112' width='28' height='20' fill='#4da3a8' fill-opacity='0.55'/>"
            + "</svg>"
        ),
        (
            "SECTOR 02 Â· ALPINE RIDGE",
            "Copper, galena, and sphalerite veins perched above the Rite-of-Passage crags.",
            "<svg xmlns='http://www.w3.org/2000/svg' width='360' height='220' viewBox='0 0 360 220'>"
            + "<rect width='360' height='220' fill='#151a1f'/>"
            + "<polygon points='0,180 70,95 145,148 220,66 305,132 360,90 360,220 0,220' fill='#2d343a'/>"
            + "<polygon points='220,66 196,104 244,104' fill='#cfd6da' fill-opacity='0.75'/>"
            + "<polygon points='70,95 54,122 86,122' fill='#cfd6da' fill-opacity='0.65'/>"
            + "<line x1='70' y1='96' x2='220' y2='68' stroke='#c89b3c' stroke-width='2' stroke-dasharray='6 4'/>"
            + "<circle cx='70' cy='96' r='5' fill='#66a870'/>"
            + "<circle cx='220' cy='68' r='5' fill='#66a870'/>"
            + "</svg>"
        ),
        (
            "ORBITAL DROP PROTOCOL",
            "Atmospheric insertion above cloud deck. Retro-cushion engages automatically.",
            "<svg xmlns='http://www.w3.org/2000/svg' width='360' height='220' viewBox='0 0 360 220'>"
            + "<rect width='360' height='220' fill='#121618'/>"
            + "<ellipse cx='110' cy='158' rx='95' ry='22' fill='#7f8a8c' fill-opacity='0.32'/>"
            + "<ellipse cx='245' cy='166' rx='105' ry='24' fill='#7f8a8c' fill-opacity='0.28'/>"
            + "<line x1='180' y1='22' x2='180' y2='188' stroke='#c89b3c' stroke-width='1.5' stroke-dasharray='5 5'/>"
            + "<polygon points='180,68 164,98 196,98' fill='#c89b3c'/>"
            + "<circle cx='180' cy='188' r='16' fill='none' stroke='#4da3a8' stroke-width='2'/>"
            + "<circle cx='180' cy='188' r='6' fill='#4da3a8'/>"
            + "</svg>"
        )
    };

    private WorldTerrainView? _terrain;
    private PlayerController? _player;
    private Control _root = null!;
    private AnalogBarGauge _progressBar = null!;
    private Label _percentLabel = null!;
    private Label _assetListLabel = null!;
    private Label _tipLabel = null!;
    private TextureRect _previewRect = null!;
    private Label _previewTitle = null!;
    private Label _previewCaption = null!;

    private float _elapsed;
    private float _tipTimer;
    private int _tipIndex;
    private int _previewIndex;
    private bool _finished;
    private float _fadeAlpha = 1.0f;

    /*
     * Places the loading screen on top-most Layer 120, puts WorldTerrainView into burst-load mode,
     * holds PlayerController until chunks finish streaming, and picks initial tip and SVG preview.
     */
    public override void _Ready()
    {
        // Layer 120 guarantees the loading screen covers all HUD, modal menus, and debug consoles.
        Layer = 120;
        ProcessMode = ProcessModeEnum.Always;

        if (TerrainPath != null && !TerrainPath.IsEmpty) _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty) _player = GetNodeOrNull<PlayerController>(PlayerPath);

        _terrain?.BeginBurstLoad();
        _player?.SetHeldByLoadingScreen(true);

        _tipIndex = Random.Shared.Next(FunnyTips.Length);
        _previewIndex = Random.Shared.Next(PreviewCards.Length);

        BuildUi();
        ApplyPreview(_previewIndex);
        _tipLabel.Text = FunnyTips[_tipIndex];
    }

    /*
     * Constructs the full-screen loading layout: top progress bar plate, left chunk/asset status
     * readout, right SVG sector preview card, and bottom rotating tip bar.
     */
    private void BuildUi()
    {
        _root = new Control { Name = "LoadingRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var bg = new ColorRect { Color = new Color(0.08f, 0.10f, 0.11f, 1.0f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(bg);

        var outerMargin = new MarginContainer();
        outerMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", 44);
        outerMargin.AddThemeConstantOverride("margin_right", 44);
        outerMargin.AddThemeConstantOverride("margin_top", 32);
        outerMargin.AddThemeConstantOverride("margin_bottom", 32);
        _root.AddChild(outerMargin);

        var mainVbox = new VBoxContainer();
        mainVbox.AddThemeConstantOverride("separation", 18);
        outerMargin.AddChild(mainVbox);

        var topPlate = new CutCornerPanel { Chamfer = 12.0f, PaddingH = 16, PaddingV = 12, ShowRivets = true };
        mainVbox.AddChild(topPlate);

        var topBox = new VBoxContainer();
        topBox.AddThemeConstantOverride("separation", 8);
        topPlate.AddContent(topBox);

        var topHeader = new HBoxContainer();
        topBox.AddChild(topHeader);

        Label title = IndustrialTheme.CreateHeaderLabel("CRAFTORY // SECTOR INSERTION TELEMETRY", 18);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        topHeader.AddChild(title);

        _percentLabel = IndustrialTheme.CreateMonoLabel("0%", 16, IndustrialTheme.Brass);
        topHeader.AddChild(_percentLabel);

        _progressBar = new AnalogBarGauge
        {
            FillColor = IndustrialTheme.Brass,
            Segments = 24,
            CustomMinimumSize = new Vector2(0, 18)
        };
        topBox.AddChild(_progressBar);

        var middleRow = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        middleRow.AddThemeConstantOverride("separation", 20);
        mainVbox.AddChild(middleRow);

        var leftPlate = new CutCornerPanel
        {
            Chamfer = 10.0f,
            PaddingH = 14,
            PaddingV = 12,
            ShowRivets = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.05f
        };
        middleRow.AddChild(leftPlate);

        var leftVbox = new VBoxContainer();
        leftVbox.AddThemeConstantOverride("separation", 10);
        leftPlate.AddContent(leftVbox);

        leftVbox.AddChild(IndustrialTheme.CreateHeaderLabel("ASSET & CHUNK STREAMER", 14));
        leftVbox.AddChild(IndustrialTheme.CreateBrassRule());

        var leftWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 12,
            PaddingV = 10,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        leftVbox.AddChild(leftWell);

        _assetListLabel = IndustrialTheme.CreateMonoLabel("BOOTING...", 13, IndustrialTheme.SteelText);
        _assetListLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftWell.AddContent(_assetListLabel);

        var rightPlate = new CutCornerPanel
        {
            Chamfer = 10.0f,
            PaddingH = 14,
            PaddingV = 12,
            ShowRivets = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f
        };
        middleRow.AddChild(rightPlate);

        var rightVbox = new VBoxContainer();
        rightVbox.AddThemeConstantOverride("separation", 10);
        rightPlate.AddContent(rightVbox);

        _previewTitle = IndustrialTheme.CreateHeaderLabel("SECTOR PREVIEW", 14);
        rightVbox.AddChild(_previewTitle);
        rightVbox.AddChild(IndustrialTheme.CreateBrassRule());

        var previewWell = new CutCornerPanel
        {
            Chamfer = 6.0f,
            FillColor = IndustrialTheme.RecessedWell,
            BorderColor = IndustrialTheme.AgedBrass,
            ShowRivets = false,
            ShowBrushedLines = false,
            PaddingH = 8,
            PaddingV = 8,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        rightVbox.AddChild(previewWell);

        _previewRect = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        previewWell.AddContent(_previewRect);

        _previewCaption = IndustrialTheme.CreateMonoLabel("", 12, IndustrialTheme.MutedText);
        _previewCaption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rightVbox.AddChild(_previewCaption);

        var tipPlate = new CutCornerPanel { Chamfer = 8.0f, PaddingH = 14, PaddingV = 10, ShowRivets = false };
        mainVbox.AddChild(tipPlate);

        var tipRow = new HBoxContainer();
        tipRow.AddThemeConstantOverride("separation", 12);
        tipPlate.AddContent(tipRow);

        tipRow.AddChild(IndustrialTheme.CreateKeycap("TIP", ""));
        _tipLabel = IndustrialTheme.CreateMonoLabel("", 13, IndustrialTheme.SteelText);
        _tipLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tipLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        tipRow.AddChild(_tipLabel);
    }

    /*
     * Rasterizes the inline SVG string for the selected PreviewCard into an ImageTexture and updates
     * the preview title and caption labels.
     */
    private void ApplyPreview(int idx)
    {
        var card = PreviewCards[idx % PreviewCards.Length];
        _previewTitle.Text = card.Title;
        _previewCaption.Text = card.Caption;
        // Rasterize embedded vector SVG at 1.5x scale for crisp display inside the preview well.
        var img = new Image();
        if (img.LoadSvgFromString(card.Svg, 1.5f) == Error.Ok)
        {
            _previewRect.Texture = ImageTexture.CreateFromImage(img);
        }
    }

    /*
     * Polls terrain chunk-load progress around the player, rotates tips/previews every 3.2s,
     * releases the player into the cloud-drop once chunks and minimum display time complete,
     * then fades out and frees itself.
     */
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_finished)
        {
            _fadeAlpha = Mathf.Max(0.0f, _fadeAlpha - dt * 2.8f);
            _root.Modulate = new Color(1.0f, 1.0f, 1.0f, _fadeAlpha);
            if (_fadeAlpha <= 0.01f)
            {
                Visible = false;
                QueueFree();
            }
            return;
        }

        _elapsed += dt;
        _tipTimer += dt;
        if (_tipTimer >= 3.2f)
        {
            _tipTimer = 0.0f;
            _tipIndex = (_tipIndex + 1) % FunnyTips.Length;
            _previewIndex = (_previewIndex + 1) % PreviewCards.Length;
            _tipLabel.Text = FunnyTips[_tipIndex];
            ApplyPreview(_previewIndex);
        }

        int loaded = 0;
        int total = 9;
        if (_terrain != null)
        {
            float targetX = _player != null ? _player.GlobalPosition.X : 0.0f;
            float targetZ = _player != null ? _player.GlobalPosition.Z : 0.0f;
            _terrain.GetChunkLoadProgressAround(targetX, targetZ, 2, out loaded, out total);
        }
        float chunkFrac = total > 0 ? loaded / (float)total : 1.0f;
        float timeFrac = Mathf.Clamp(_elapsed / 0.85f, 0.0f, 1.0f);
        float progress = Mathf.Min(chunkFrac, timeFrac);

        _progressBar.SetValue(progress);
        _percentLabel.Text = $"{Mathf.RoundToInt(progress * 100.0f)}%";

        var sb = new StringBuilder();
        sb.AppendLine($"[{(chunkFrac >= 0.10f ? " OK " : "LOAD")}]  WORLD SEED & BIOME FIELD");
        sb.AppendLine($"[{(chunkFrac >= 1.00f ? " OK " : "LOAD")}]  TERRAIN CHUNKS ({loaded}/{total})");
        sb.AppendLine($"[{(chunkFrac >= 0.45f ? " OK " : "WAIT")}]  LAGOON WATER & BRINE BASINS");
        sb.AppendLine($"[{(chunkFrac >= 0.65f ? " OK " : "WAIT")}]  PLAINS GRASS & NATURE PROPS");
        sb.AppendLine($"[{(timeFrac >= 0.55f ? " OK " : "LOAD")}]  INDUSTRIAL AUDIO & SFX BANKS");
        sb.AppendLine($"[{(progress >= 0.99f ? " OK " : "WAIT")}]  CLOUD DROP INSERTION VECTOR");
        _assetListLabel.Text = sb.ToString();

        if (chunkFrac >= 1.0f && _elapsed >= 0.85f)
        {
            _finished = true;
            _terrain?.EndBurstLoad();
            _player?.ReleaseFromLoadingIntoCloudDrop();
        }
    }
}
