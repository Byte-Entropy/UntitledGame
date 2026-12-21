using Craftory.Interaction;
using Godot;

namespace Craftory.UI;

public partial class EncyclopediaMenu : CanvasLayer
{
    private Control _root = null!;
    private Label _chapterTitle = null!;
    private Label _chapterBody = null!;
    private bool _isOpen;

    private readonly (string tab, string title, string body)[] _chapters =
    {
        ("Progression", "PROGRESSION & ERAS", "Field Guide entries for Era 0 (Manual Bloomery), Era 1 (Steam & Boilers), Era 2 (Primitive Electronics), and Era 3 (Automated SMD Factories) will be populated here once recipes and pipelines are finalized."),
        ("Biomes", "BIOMES & FRONTIER", "Radial terrain survey covering the Lush Spawn Valley, the Rite-of-Passage Ridge, Alpine Mountains, Salt Flats, Volcanic Badlands, and rare outer Lush Oases.\n\n(Detailed biome hazard & extraction notes pending.)"),
        ("Minerals", "MINERALS & ORES", "Geological index for Ilmenite, Silicon, Coal, Copper, Sphalerite, Galena, Molybdenite, Halite, Lithium, Trona, Cobalt, Cassiterite, and Tantalite.\n\n(Yields and refining pathways pending.)"),
        ("Machines", "MACHINES & EXTRACTION", "Technical blueprints for Miners (50/100/150), Bloomery, Water Boiler, Smelter, Chemical Reactor, and PCB Assembler.\n\n(Port specs & power draw pending.)"),
        ("Logistics", "LOGISTICS & RECIPES", "Reference for Spline Conveyor Belts, Splitters, Mergers, Fluid Pipes, Head Lift Pressure, and chemical reaction chains.\n\n(Recipe tables pending.)")
    };

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 9;
        BuildUi();
        SelectChapter(0);
        SetOpen(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.Encyclopedia))
        {
            SetOpen(!_isOpen);
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _root.Visible = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void SelectChapter(int index)
    {
        if (index < 0 || index >= _chapters.Length) return;
        _chapterTitle.Text = _chapters[index].title;
        _chapterBody.Text = _chapters[index].body;
    }

    private void BuildUi()
    {
        _root = new Control { Name = "EncyclopediaRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.68f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var book = new PanelContainer { CustomMinimumSize = new Vector2(780, 480) };
        book.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.13f, 0.12f, 0.96f),
            BorderColor = new Color(0.44f, 0.50f, 0.42f, 1.0f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
            ContentMarginLeft = 20,
            ContentMarginRight = 20
        });
        center.AddChild(book);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 20);
        book.AddChild(hbox);

        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(200, 0) };
        leftCol.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(leftCol);

        leftCol.AddChild(new Label
        {
            Text = "FIELD GUIDE [H]",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        for (int i = 0; i < _chapters.Length; i++)
        {
            int captured = i;
            var btn = new Button
            {
                Text = _chapters[i].tab,
                CustomMinimumSize = new Vector2(0, 38)
            };
            btn.Pressed += () => SelectChapter(captured);
            leftCol.AddChild(btn);
        }

        var closeBtn = new Button
        {
            Text = "Close",
            CustomMinimumSize = new Vector2(0, 34)
        };
        closeBtn.Pressed += () => SetOpen(false);
        leftCol.AddChild(closeBtn);

        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 14);
        hbox.AddChild(rightCol);

        _chapterTitle = new Label { Text = "" };
        _chapterTitle.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.78f));
        rightCol.AddChild(_chapterTitle);

        _chapterBody = new Label
        {
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _chapterBody.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.84f));
        rightCol.AddChild(_chapterBody);
    }
}
