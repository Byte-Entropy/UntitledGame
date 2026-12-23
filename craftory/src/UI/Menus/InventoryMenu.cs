using System;
using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

/*
 * InventoryMenu.cs
 * [Tab] Inventory & Character screen inheriting from MenuLayerBase.
 * Shows the live 3D Cat Engineer preview + appearance customization, companion dog renaming,
 * SVG-icon inventory rows with EAT healing buttons, and hold/click progress-bar hand-crafting.
 */
public partial class InventoryMenu : MenuLayerBase
{
    /*
     * CraftProgressButton
     * Button subclass that overlays a translucent left-to-right progress fill bar while hand-crafting.
     */
    private sealed partial class CraftProgressButton : Button
    {
        public float FillProgress { get; set; }
        public Color FillAccent { get; set; } = IndustrialTheme.Brass;

        /*
         * Draws the active hand-craft fill bar and bright leading edge over the button surface.
         */
        public override void _Draw()
        {
            if (FillProgress <= 0.001f) return;
            Rect2 r = new(Vector2.Zero, Size);
            float pad = 2.0f;
            float w = Mathf.Clamp(FillProgress, 0.0f, 1.0f) * (r.Size.X - pad * 2.0f);
            Rect2 fillRect = new(pad, pad, w, r.Size.Y - pad * 2.0f);
            DrawRect(fillRect, new Color(FillAccent.R, FillAccent.G, FillAccent.B, 0.42f));
            DrawRect(new Rect2(pad + w - 2.0f, pad, 2.0f, r.Size.Y - pad * 2.0f), FillAccent);
        }
    }

    /*
     * ActiveCraft
     * Tracks an in-progress hand-crafting cycle (target button, recipe inputs/yield, elapsed time,
     * and whether the player is holding the mouse button to auto-chain crafts).
     */
    private sealed class ActiveCraft
    {
        public CraftProgressButton Button = null!;
        public ItemId Output;
        public int YieldCount;
        public (ItemId item, int count)[] Inputs = Array.Empty<(ItemId, int)>();
        public float Elapsed;
        public float Duration = 0.90f;
        public bool Holding;
    }

    [Export] public NodePath? PlayerPath { get; set; }

    private PlayerController? _player;
    private Node3D _previewPivot = null!;
    private VBoxContainer _inventoryList = null!;
    private Label _equippedLabel = null!;
    private Button? _furBtn;
    private Button? _hatStyleBtn;
    private Button? _hatColorBtn;
    private Button? _eyeBtn;
    private Button? _vestBtn;
    private LineEdit? _companionNameEdit;
    private ActiveCraft? _activeCraft;
    private float _previewTime;

    /*
     * Places the inventory menu on Layer 7, subscribes to PlayerController inventory/equipment/appearance
     * events, builds the two-column UI, and starts closed.
     */
    public override void _Ready()
    {
        // Layer 7 sits above gameplay HUD (Layers 4-5) and below modal overlays like Map/Inspector (Layer 9).
        Layer = 7;

        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
            if (_player != null)
            {
                _player.DepositMined += (_, _, _) => RefreshInventoryList();
                _player.InventoryChanged += RefreshInventoryList;
                _player.EquipmentChanged += OnEquipmentChanged;
                _player.AppearanceChanged += RebuildPreviewModel;
            }
        }

        BuildUi();
        SetOpen(false);
    }

    /*
     * Toggles the inventory menu on the Inventory keybind ([Tab]) when unpaused and no other modal
     * menu is open on UiMenuStack.
     */
    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && KeybindConfig.Matches(key, GameAction.Inventory))
        {
            if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;
            SetOpen(!_isOpen);
            GetViewport().SetInputAsHandled();
        }
    }

    /*
     * While open, rotates and idles the 3D Cat Engineer preview model and advances any active
     * hand-craft progress bar, consuming ingredients and granting output upon completion.
     */
    public override void _Process(double delta)
    {
        if (!_isOpen) return;
        float dt = (float)delta;

        if (_previewPivot != null)
        {
            _previewTime += dt;
            _previewPivot.RotateY(0.85f * dt);
            PlayerModelFactory.AnimateCatModel(_previewPivot, dt, 0.0f, true, false, false, _previewTime);
        }

        if (_activeCraft != null)
        {
            if (!IsInstanceValid(_activeCraft.Button) || _player == null || !CanAfford(_activeCraft.Inputs))
            {
                CancelActiveCraft();
                return;
            }

            _activeCraft.Elapsed += dt;
            float frac = Mathf.Clamp(_activeCraft.Elapsed / _activeCraft.Duration, 0.0f, 1.0f);
            _activeCraft.Button.FillProgress = frac;
            _activeCraft.Button.QueueRedraw();

            if (frac >= 1.0f)
            {
                ActiveCraft done = _activeCraft;
                bool keepHolding = done.Holding && Input.IsMouseButtonPressed(MouseButton.Left);
                if (!ConsumeInputs(done.Inputs))
                {
                    CancelActiveCraft();
                    return;
                }
                _activeCraft = null;
                _player.AddItem(done.Output, done.YieldCount);
                IndustrialAudioManager.PlayUiClick();
                if (keepHolding && CanAfford(done.Inputs))
                {
                    StartCraftForOutput(done.Output, done.YieldCount, done.Inputs, true);
                }
            }
        }
    }

    /*
     * Aborts the active hand-craft cycle and resets its button's progress fill to zero.
     */
    private void CancelActiveCraft()
    {
        if (_activeCraft != null && IsInstanceValid(_activeCraft.Button))
        {
            _activeCraft.Button.FillProgress = 0.0f;
            _activeCraft.Button.QueueRedraw();
        }
        _activeCraft = null;
    }

    /*
     * Returns true if PlayerController's inventory currently holds all required ingredient counts.
     */
    private bool CanAfford((ItemId item, int count)[] inputs)
    {
        if (_player == null) return false;
        for (int i = 0; i < inputs.Length; i++)
        {
            if (_player.GetItemCount(inputs[i].item) < inputs[i].count) return false;
        }
        return true;
    }

    /*
     * Verifies affordability and deducts all listed ingredient counts from PlayerController's inventory.
     */
    private bool ConsumeInputs((ItemId item, int count)[] inputs)
    {
        if (_player == null || !CanAfford(inputs)) return false;
        for (int i = 0; i < inputs.Length; i++)
        {
            _player.TryConsumeItem(inputs[i].item, inputs[i].count);
        }
        return true;
    }

    /*
     * Looks up the CraftProgressButton matching output ItemId (via "craft_out" metadata) and starts
     * a new ActiveCraft cycle (used for hold-to-repeat chaining after list rebuilds).
     */
    private void StartCraftForOutput(ItemId output, int yieldCount, (ItemId item, int count)[] inputs, bool holding)
    {
        if (!CanAfford(inputs)) return;
        foreach (Node child in _inventoryList.GetChildren())
        {
            if (child is CraftProgressButton btn && btn.HasMeta("craft_out") && (ItemId)btn.GetMeta("craft_out").AsInt32() == output)
            {
                _activeCraft = new ActiveCraft
                {
                    Button = btn,
                    Output = output,
                    YieldCount = yieldCount,
                    Inputs = inputs,
                    Elapsed = 0.0f,
                    Duration = 0.90f,
                    Holding = holding
                };
                return;
            }
        }
    }

    /*
     * Refreshes the 3D cat preview, inventory rows, and companion dog name field
     * whenever the [Tab] menu is opened via MenuLayerBase.SetOpen(true).
     */
    protected override void OnOpened()
    {
        RebuildPreviewModel();
        RefreshInventoryList();
        CompanionDog? dog = GetCompanionDog();
        if (_companionNameEdit != null && dog != null) _companionNameEdit.Text = dog.PetName;
    }

    /*
     * Cancels any active hand-craft progress bar when the menu closes.
     */
    protected override void OnClosed()
    {
        CancelActiveCraft();
    }

    /*
     * Resolves the active CompanionDog instance from sibling FactoryVisualManager, if present.
     */
    private CompanionDog? GetCompanionDog() =>
        GetNodeOrNull<FactoryVisualManager>("../FactoryVisualManager")?.Dog;

    /*
     * Refreshes the 3D preview and inventory rows when equipped tool changes while the menu is open.
     */
    private void OnEquipmentChanged(int slot, ToolType tool)
    {
        if (_isOpen)
        {
            RebuildPreviewModel();
            RefreshInventoryList();
        }
    }

    /*
     * Rebuilds the 3D Cat Engineer preview mesh inside the isolated SubViewport to reflect the
     * player's current tool and PlayerAppearance settings.
     */
    private void RebuildPreviewModel()
    {
        if (_previewPivot == null || _player == null) return;

        foreach (Node child in _previewPivot.GetChildren())
        {
            child.QueueFree();
        }

        Node3D model = PlayerModelFactory.BuildPlayerModel(_player.EquippedTool, _player.CharacterMaterial, _player.Appearance);
        _previewPivot.AddChild(model);

        string toolName = ToolInfo.GetDisplayName(_player.EquippedTool);
        _equippedLabel.Text = string.IsNullOrEmpty(toolName)
            ? "Equipped: None"
            : $"Equipped: {toolName}";
        RefreshAppearanceButtons();
    }

    /*
     * Syncs the fur, hat style, hat color, eye, and safety vest button labels with PlayerAppearance.
     */
    private void RefreshAppearanceButtons()
    {
        if (_player == null) return;
        PlayerAppearance a = _player.Appearance;
        if (_furBtn != null) _furBtn.Text = $"FUR: {a.FurLabel}";
        if (_hatStyleBtn != null) _hatStyleBtn.Text = $"HAT: {a.HatStyleLabel}";
        if (_hatColorBtn != null) _hatColorBtn.Text = $"CAP: {a.HatColorLabel}";
        if (_eyeBtn != null) _eyeBtn.Text = $"EYES: {a.EyeLabel}";
        if (_vestBtn != null) _vestBtn.Text = $"VEST: {(a.HasSafetyVest ? "ON" : "OFF")}";
    }

    /*
     * Rebuilds the scrollable inventory list with the Chisel, all non-zero PlayerController items
     * (with EAT buttons for consumables), and the hand-crafting recipe buttons.
     */
    private void RefreshInventoryList()
    {
        if (_inventoryList == null || _player == null) return;
        if (_activeCraft != null) CancelActiveCraft();

        foreach (Node child in _inventoryList.GetChildren())
        {
            child.QueueFree();
        }

        _inventoryList.AddChild(CreateItemRow(
            "Chisel (Tool)",
            "1",
            IndustrialTheme.GetSvgIcon("chisel", IndustrialTheme.SteelText),
            ItemId.None));

        bool hasItems = false;
        foreach (var kvp in _player.ItemInventory)
        {
            if (kvp.Value <= 0) continue;
            hasItems = true;
            _inventoryList.AddChild(CreateItemRow(
                ItemCatalog.GetDisplayName(kvp.Key),
                kvp.Value.ToString(),
                IndustrialTheme.GetItemIcon(kvp.Key),
                kvp.Key));
        }

        if (!hasItems)
        {
            var empty = IndustrialTheme.CreateMonoLabel("No materials collected yet.", 12, IndustrialTheme.MutedText);
            _inventoryList.AddChild(empty);
        }

        _inventoryList.AddChild(IndustrialTheme.CreateBrassRule());
        var craftHdr = IndustrialTheme.CreateHeaderLabel("HAND-CRAFTING (HOLD / CLICK)", 13, IndustrialTheme.Brass);
        craftHdr.HorizontalAlignment = HorizontalAlignment.Center;
        _inventoryList.AddChild(craftHdr);

        AddHandCraftButton("Sponge Titanium", ItemId.SpongeTitanium, 1, (ItemId.Ilmenite, 2), (ItemId.Coal, 1));
        AddHandCraftButton("Copper Ingot", ItemId.CopperIngot, 1, (ItemId.Copper, 1));
        AddHandCraftButton("Silicon Wafer", ItemId.SiliconWafer, 1, (ItemId.Silicon, 1), (ItemId.Coal, 1));
        AddHandCraftButton("Brass Ingot", ItemId.BrassIngot, 2, (ItemId.Sphalerite, 1), (ItemId.Copper, 1));
        AddHandCraftButton("Lead Ingot", ItemId.LeadIngot, 1, (ItemId.Galena, 1));
    }

    /*
     * Creates a CraftProgressButton for a hand-craft recipe, enabling hold-to-craft and click-to-craft
     * based on current PlayerController inventory affordability.
     */
    private void AddHandCraftButton(string label, ItemId output, int yieldCount, params (ItemId item, int count)[] inputs)
    {
        if (_player == null) return;
        bool canCraft = CanAfford(inputs);
        var reqText = new System.Text.StringBuilder();
        for (int i = 0; i < inputs.Length; i++)
        {
            if (i > 0) reqText.Append(" + ");
            reqText.Append($"{inputs[i].count} {ItemCatalog.GetDisplayName(inputs[i].item)}");
        }

        var btn = new CraftProgressButton
        {
            Text = $" {yieldCount}x {label.ToUpperInvariant()}  ({reqText})",
            Icon = IndustrialTheme.GetItemIcon(output),
            Alignment = HorizontalAlignment.Left,
            Disabled = !canCraft,
            CustomMinimumSize = new Vector2(0, 34),
            FillAccent = canCraft ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass
        };
        btn.SetMeta("craft_out", (int)output);
        IndustrialTheme.StyleIndustrialButton(btn, canCraft ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass);
        btn.ButtonDown += () =>
        {
            if (!CanAfford(inputs)) return;
            _activeCraft = new ActiveCraft
            {
                Button = btn,
                Output = output,
                YieldCount = yieldCount,
                Inputs = inputs,
                Elapsed = 0.0f,
                Duration = 0.90f,
                Holding = true
            };
        };
        btn.ButtonUp += () =>
        {
            if (_activeCraft != null && ReferenceEquals(_activeCraft.Button, btn))
            {
                _activeCraft.Holding = false;
            }
        };
        _inventoryList.AddChild(btn);
    }

    /*
     * Builds a single inventory item row with SVG icon, item name, optional EAT heal button for
     * consumable foods, and right-aligned stack count.
     */
    private Control CreateItemRow(string name, string count, ImageTexture? icon, ItemId itemId)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);

        var iconRect = new TextureRect
        {
            Texture = icon,
            CustomMinimumSize = new Vector2(22, 22),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        row.AddChild(iconRect);

        var nameLbl = IndustrialTheme.CreateMonoLabel(name, 13, IndustrialTheme.SteelText);
        nameLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(nameLbl);

        if (itemId != ItemId.None && ItemCatalog.IsConsumable(itemId))
        {
            float heal = ItemCatalog.GetHealAmount(itemId);
            var eatBtn = new Button
            {
                Text = $"EAT (+{Mathf.RoundToInt(heal)} HP)",
                CustomMinimumSize = new Vector2(96, 24)
            };
            IndustrialTheme.StyleIndustrialButton(eatBtn, IndustrialTheme.SignalOk);
            eatBtn.AddThemeFontSizeOverride("font_size", 11);
            eatBtn.Pressed += () => _player?.TryConsumeFood(itemId);
            row.AddChild(eatBtn);
        }

        var countLbl = IndustrialTheme.CreateMonoLabel($"x{count}", 13, IndustrialTheme.Brass);
        countLbl.HorizontalAlignment = HorizontalAlignment.Right;
        countLbl.CustomMinimumSize = new Vector2(44, 0);
        row.AddChild(countLbl);
        return row;
    }

    /*
     * Builds the full-screen dimmed backdrop, centered CutCornerPanel, and two-column layout
     * (character preview on the left, inventory + hand-crafting on the right).
     */
    private void BuildUi()
    {
        _root = new Control { Name = "InventoryRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var backdrop = new ColorRect
        {
            Color = new Color(0.04f, 0.05f, 0.05f, 0.62f)
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var panel = new CutCornerPanel
        {
            Chamfer = 12.0f,
            FillColor = IndustrialTheme.GunmetalBase,
            BorderColor = IndustrialTheme.Brass,
            ShowRivets = true,
            ShowBrushedLines = true,
            ShowBrassHairline = true,
            PaddingH = 20,
            PaddingV = 18,
            CustomMinimumSize = new Vector2(880, 560)
        };
        center.AddChild(panel);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 20);
        panel.AddContent(hbox);

        BuildCharacterPreviewColumn(hbox);
        BuildInventoryColumn(hbox);
    }

    /*
     * Constructs the left column: isolated 3D SubViewport with camera/lighting for the Cat Engineer
     * preview, appearance cycling buttons, and companion dog rename field.
     */
    private void BuildCharacterPreviewColumn(HBoxContainer parent)
    {
        var col = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(320, 480)
        };
        col.AddThemeConstantOverride("separation", 8);
        parent.AddChild(col);

        var charHdr = IndustrialTheme.CreateHeaderLabel("CHARACTER", 15, IndustrialTheme.Brass);
        charHdr.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(charHdr);

        var viewportContainer = new SubViewportContainer
        {
            Stretch = true,
            CustomMinimumSize = new Vector2(320, 290),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        col.AddChild(viewportContainer);

        var viewport = new SubViewport
        {
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Size = new Vector2I(320, 290)
        };
        viewportContainer.AddChild(viewport);

        var env = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.10f, 0.09f, 1.0f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.68f, 0.72f, 0.70f),
                AmbientLightEnergy = 0.65f
            }
        };
        viewport.AddChild(env);

        var light = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-35.0f, 35.0f, 0.0f),
            LightEnergy = 1.25f
        };
        viewport.AddChild(light);

        var cam = new Camera3D
        {
            Position = new Vector3(0.0f, 1.05f, 3.1f),
            Fov = 42.0f,
            Current = true
        };
        viewport.AddChild(cam);

        _previewPivot = new Node3D { Name = "PreviewPivot" };
        viewport.AddChild(_previewPivot);

        _equippedLabel = IndustrialTheme.CreateMonoLabel("Equipped: Chisel", 12, IndustrialTheme.SteelText);
        _equippedLabel.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(_equippedLabel);

        col.AddChild(IndustrialTheme.CreateBrassRule());

        var customGrid = new GridContainer { Columns = 2 };
        customGrid.AddThemeConstantOverride("h_separation", 6);
        customGrid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(customGrid);

        _furBtn = CreateCustomButton("FUR", () => { _player?.Appearance.CycleFur(); _player?.ApplyAppearance(); });
        _hatStyleBtn = CreateCustomButton("HAT", () => { _player?.Appearance.CycleHatStyle(); _player?.ApplyAppearance(); });
        _hatColorBtn = CreateCustomButton("CAP", () => { _player?.Appearance.CycleHatColor(); _player?.ApplyAppearance(); });
        _eyeBtn = CreateCustomButton("EYES", () => { _player?.Appearance.CycleEyes(); _player?.ApplyAppearance(); });
        _vestBtn = CreateCustomButton("VEST", () => { _player?.Appearance.ToggleVest(); _player?.ApplyAppearance(); });

        customGrid.AddChild(_furBtn);
        customGrid.AddChild(_hatStyleBtn);
        customGrid.AddChild(_hatColorBtn);
        customGrid.AddChild(_eyeBtn);
        col.AddChild(_vestBtn);

        col.AddChild(IndustrialTheme.CreateBrassRule());

        var dogLbl = IndustrialTheme.CreateHeaderLabel("COMPANION", 12, IndustrialTheme.MutedText);
        col.AddChild(dogLbl);

        var dogRow = new HBoxContainer();
        dogRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(dogRow);

        _companionNameEdit = new LineEdit
        {
            Text = "BOLT",
            MaxLength = 18,
            PlaceholderText = "COMPANION NAME",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 28)
        };
        _companionNameEdit.AddThemeStyleboxOverride("normal", IndustrialTheme.CreateButtonStyle(IndustrialTheme.RecessedWell, IndustrialTheme.AgedBrass, 1));
        _companionNameEdit.AddThemeStyleboxOverride("focus", IndustrialTheme.CreateButtonStyle(IndustrialTheme.RecessedWell, IndustrialTheme.Brass, 1));
        _companionNameEdit.AddThemeColorOverride("font_color", IndustrialTheme.SteelText);
        _companionNameEdit.AddThemeFontOverride("font", IndustrialTheme.MonoFont);
        _companionNameEdit.AddThemeFontSizeOverride("font_size", 12);
        dogRow.AddChild(_companionNameEdit);

        var renameBtn = CreateCustomButton("RENAME", ApplyCompanionRename);
        renameBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        renameBtn.CustomMinimumSize = new Vector2(78, 28);
        dogRow.AddChild(renameBtn);

        _companionNameEdit.TextSubmitted += _ => ApplyCompanionRename();

        RefreshAppearanceButtons();
    }

    /*
     * Commits the edited companion dog name to CompanionDog, plays click audio, and posts a HUD toast.
     */
    private void ApplyCompanionRename()
    {
        CompanionDog? dog = GetCompanionDog();
        if (dog == null || _companionNameEdit == null) return;
        dog.SetPetName(_companionNameEdit.Text);
        _companionNameEdit.Text = dog.PetName;
        IndustrialAudioManager.PlayUiClick();
        InteractionHud? hud = GetNodeOrNull<InteractionHud>("../InteractionHud");
        hud?.ShowToast($"COMPANION RENAMED TO {dog.PetName}");
    }

    /*
     * Creates a compact industrial-styled button for appearance customization or companion renaming.
     */
    private static Button CreateCustomButton(string label, Action onClick)
    {
        var btn = new Button
        {
            Text = label,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 26)
        };
        IndustrialTheme.StyleIndustrialButton(btn);
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += onClick;
        return btn;
    }

    /*
     * Constructs the right column containing the scrollable inventory/hand-craft VBoxContainer
     * and the bottom Close button.
     */
    private void BuildInventoryColumn(HBoxContainer parent)
    {
        var col = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        col.AddThemeConstantOverride("separation", 10);
        parent.AddChild(col);

        var invHdr = IndustrialTheme.CreateHeaderLabel("INVENTORY", 15, IndustrialTheme.Brass);
        invHdr.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(invHdr);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        col.AddChild(scroll);

        _inventoryList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _inventoryList.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_inventoryList);

        var closeBtn = new Button { Text = "CLOSE [TAB / ESC]", CustomMinimumSize = new Vector2(0, 32) };
        IndustrialTheme.StyleIndustrialButton(closeBtn);
        closeBtn.Pressed += () => SetOpen(false);
        col.AddChild(closeBtn);
    }
}
