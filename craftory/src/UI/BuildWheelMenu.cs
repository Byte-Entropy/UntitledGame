using Craftory.Audio;
using Craftory.Interaction;
using Craftory.Simulation;
using Godot;

namespace Craftory.UI;

public partial class BuildWheelMenu : CanvasLayer
{
    [Export] public NodePath? BuildControllerPath { get; set; }
    [Export] public NodePath? SimulationPath { get; set; }

    private BuildController? _builder;
    private SimulationRunner? _simRunner;
    private WheelCanvas _wheel = null!;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public override void _Ready()
    {
        Layer = 8;

        if (BuildControllerPath != null && !BuildControllerPath.IsEmpty)
            _builder = GetNodeOrNull<BuildController>(BuildControllerPath);
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);

        _wheel = new WheelCanvas { Name = "WheelCanvas" };
        _wheel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _wheel.IsUnlockedCheck = type => _simRunner == null || _simRunner.World.Progression.IsStructureUnlocked(type);
        _wheel.ItemSelected += OnItemSelected;
        AddChild(_wheel);

        SetOpen(false);
    }

    public override void _Input(InputEvent @event)
    {
        if (GetTree().Paused || _builder == null) return;

        if (@event is InputEventKey key && !key.Echo && KeybindConfig.Matches(key, GameAction.BuildWheel))
        {
            if (key.Pressed)
            {
                if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;

                if (GameSettings.BuildWheelToggleMode)
                {
                    if (_isOpen) OnItemSelected(_wheel.HoveredType);
                    else SetOpen(true);
                }
                else
                {
                    if (!_isOpen) SetOpen(true);
                }
                GetViewport().SetInputAsHandled();
            }
            else if (!GameSettings.BuildWheelToggleMode && _isOpen)
            {
                OnItemSelected(_wheel.HoveredType);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (_isOpen && @event is InputEventKey tabKey && tabKey.Pressed && !tabKey.Echo && tabKey.Keycode == Key.Tab)
        {
            _wheel.StepCategory(tabKey.ShiftPressed ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
    }

    public void SetOpen(bool open)
    {
        _isOpen = open;
        _wheel.Visible = open;
        if (open)
        {
            IndustrialAudioManager.PlayUiClick();
            if (_builder != null) _wheel.SyncToStructure(_builder.SelectedType);
            UiMenuStack.RegisterOpen(this, () => SetOpen(false));
        }
        else
        {
            UiMenuStack.RegisterClosed(this);
        }
    }

    private void OnItemSelected(StructureType type)
    {
        if (_simRunner != null && !_simRunner.World.Progression.IsStructureUnlocked(type))
        {
            SetOpen(false);
            return;
        }
        IndustrialAudioManager.PlayUiClick();
        _builder?.SetBuildMode(true);
        _builder?.SelectStructure(type);
        SetOpen(false);
    }

    private enum WheelCategory
    {
        Structures = 0,
        Conveyors = 1,
        Pipes = 2,
        Extractors = 3,
        Processing = 4,
        Power = 5
    }

    private partial class WheelCanvas : Control
    {
        public event System.Action<StructureType>? ItemSelected;
        public System.Func<StructureType, bool>? IsUnlockedCheck;

        private static readonly StructureType[][] CategoryItems =
        {
            new[] { StructureType.Floor, StructureType.Wall, StructureType.Roof, StructureType.Stairs },
            new[] { StructureType.Belt, StructureType.Splitter, StructureType.Merger, StructureType.SupportPole, StructureType.StorageDepot, StructureType.SlagSink },
            new[] { StructureType.FluidPipe, StructureType.PipeJunction, StructureType.PipeValve, StructureType.WaterPump, StructureType.WaterTower, StructureType.WaterBoiler },
            new[] { StructureType.SteamMiner, StructureType.ElectricMiner, StructureType.LaserOpticMiner },
            new[] { StructureType.ManualBloomery, StructureType.Smelter, StructureType.ChemicalReactor, StructureType.PcbAssembler },
            new[] { StructureType.SteamTurbine, StructureType.PowerPylon, StructureType.LaserRelay, StructureType.PortalGate }
        };

        private static readonly string[] CategoryNames =
        {
            "STRUCTURES", "CONVEYORS", "PIPES", "EXTRACTORS", "PROCESSING", "POWER"
        };

        private readonly Rect2[] _pillRects = new Rect2[6];
        private WheelCategory _category = WheelCategory.Structures;
        public StructureType HoveredType { get; set; } = StructureType.Floor;

        private StructureType[] ActiveItems => GetUnlockedItems(_category);

        private StructureType[] GetUnlockedItems(WheelCategory cat)
        {
            StructureType[] all = CategoryItems[(int)cat];
            if (IsUnlockedCheck == null) return all;
            var list = new System.Collections.Generic.List<StructureType>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (IsUnlockedCheck(all[i])) list.Add(all[i]);
            }
            return list.ToArray();
        }

        public void SyncToStructure(StructureType type)
        {
            _category = type switch
            {
                StructureType.Floor or StructureType.Wall or StructureType.Roof or StructureType.Stairs => WheelCategory.Structures,
                StructureType.Belt or StructureType.Splitter or StructureType.Merger or StructureType.SupportPole or StructureType.StorageDepot or StructureType.SlagSink => WheelCategory.Conveyors,
                StructureType.FluidPipe or StructureType.PipeJunction or StructureType.PipeValve or StructureType.WaterBoiler or StructureType.WaterPump or StructureType.WaterTower => WheelCategory.Pipes,
                StructureType.SteamMiner or StructureType.ElectricMiner or StructureType.LaserOpticMiner => WheelCategory.Extractors,
                StructureType.SteamTurbine or StructureType.PowerPylon or StructureType.LaserRelay or StructureType.PortalGate => WheelCategory.Power,
                _ => WheelCategory.Processing
            };
            HoveredType = type;
            QueueRedraw();
        }

        public void StepCategory(int delta)
        {
            for (int tries = 0; tries < CategoryItems.Length; tries++)
            {
                int next = (((int)_category + delta * (tries + 1)) % CategoryItems.Length + CategoryItems.Length) % CategoryItems.Length;
                if (GetUnlockedItems((WheelCategory)next).Length > 0)
                {
                    SetCategory((WheelCategory)next);
                    return;
                }
            }
        }

        private void SetCategory(WheelCategory cat)
        {
            if (GetUnlockedItems(cat).Length == 0) return;
            _category = cat;
            StructureType[] items = ActiveItems;
            if (items.Length > 0) HoveredType = items[0];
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
                if (mb.ButtonIndex == MouseButton.WheelUp)
                {
                    StepCategory(-1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown || mb.ButtonIndex == MouseButton.Right)
                {
                    StepCategory(1);
                    AcceptEvent();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    for (int i = 0; i < _pillRects.Length; i++)
                    {
                        if (_pillRects[i].HasPoint(mb.Position))
                        {
                            SetCategory((WheelCategory)i);
                            AcceptEvent();
                            return;
                        }
                    }

                    Vector2 delta = mb.Position - Size * 0.5f;
                    if (delta.LengthSquared() < 74.0f * 74.0f) StepCategory(1);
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
            for (int i = 0; i < _pillRects.Length; i++)
            {
                if (_pillRects[i].HasPoint(mousePos)) return;
            }

            Vector2 delta = mousePos - Size * 0.5f;
            if (delta.LengthSquared() < 74.0f * 74.0f) return;

            float angle = Mathf.Atan2(delta.Y, delta.X) + Mathf.Pi * 0.5f;
            if (angle < 0.0f) angle += Mathf.Tau;

            StructureType[] items = ActiveItems;
            if (items.Length == 0) return;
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
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.04f, 0.05f, 0.05f, 0.54f));

            StructureType[] items = ActiveItems;
            if (items.Length == 0) return;
            float outerR = Mathf.Clamp(Mathf.Min(Size.X, Size.Y) * 0.32f, 170.0f, 218.0f);
            float innerR = 76.0f;
            float sector = Mathf.Tau / items.Length;
            Font hdrFont = IndustrialTheme.HeaderFont;
            Font monoFont = IndustrialTheme.MonoFont;

            Color catAccent = GetCategoryAccent(_category);

            for (int i = 0; i < items.Length; i++)
            {
                float midAngle = -Mathf.Pi * 0.5f + i * sector;
                float a0 = midAngle - sector * 0.465f;
                float a1 = midAngle + sector * 0.465f;

                bool unlocked = IsUnlockedCheck == null || IsUnlockedCheck(items[i]);
                bool selected = items[i] == HoveredType && unlocked;

                Color fill = !unlocked
                    ? IndustrialTheme.RecessedWell
                    : selected
                        ? IndustrialTheme.GunmetalRaised.Lerp(catAccent, 0.26f)
                        : IndustrialTheme.GunmetalBase.Lerp(catAccent, 0.07f);
                Color border = !unlocked
                    ? new Color(0.24f, 0.26f, 0.28f)
                    : selected ? IndustrialTheme.Brass : catAccent.Darkened(0.30f);

                DrawWedge(center, innerR, outerR, a0, a1, fill, border);

                Vector2 midPos = center + new Vector2(Mathf.Cos(midAngle), Mathf.Sin(midAngle)) * ((innerR + outerR) * 0.52f);
                ImageTexture? icon = IndustrialTheme.GetStructureIcon(items[i], unlocked ? catAccent : IndustrialTheme.MutedText);
                if (icon != null)
                {
                    DrawTextureRect(icon, new Rect2(midPos - new Vector2(12.0f, 24.0f), new Vector2(24.0f, 24.0f)), false);
                }

                string text = unlocked
                    ? GetShortLabel(items[i]).ToUpperInvariant()
                    : $"{GetShortLabel(items[i]).ToUpperInvariant()} [E{ProgressionState.GetStructureEra(items[i])}]";
                int fSize = unlocked ? 13 : 11;
                Vector2 textSize = hdrFont.GetStringSize(text, HorizontalAlignment.Center, -1, fSize);
                DrawString(hdrFont, midPos + new Vector2(-textSize.X * 0.5f, 14.0f), text, HorizontalAlignment.Left, -1, fSize,
                    unlocked ? IndustrialTheme.SteelText : IndustrialTheme.MutedText);
            }

            DrawCircle(center, innerR - 2.0f, IndustrialTheme.GunmetalRaised);
            DrawCircle(center, innerR - 6.0f, IndustrialTheme.RecessedWell);
            DrawArc(center, innerR - 2.0f, 0.0f, Mathf.Tau, 40, IndustrialTheme.Brass, 1.8f, true);
            DrawArc(center, innerR - 6.0f, 0.0f, Mathf.Tau, 40, IndustrialTheme.AgedBrass, 1.0f, true);

            string catTitle = CategoryNames[(int)_category];
            Vector2 ctSize = hdrFont.GetStringSize(catTitle, HorizontalAlignment.Center, -1, 11);
            DrawString(hdrFont, center - new Vector2(ctSize.X * 0.5f, 12.0f), catTitle, HorizontalAlignment.Left, -1, 11, catAccent);

            string selName = GetShortLabel(HoveredType).ToUpperInvariant();
            Vector2 snSize = hdrFont.GetStringSize(selName, HorizontalAlignment.Center, -1, 14);
            DrawString(hdrFont, center - new Vector2(snSize.X * 0.5f, -10.0f), selName, HorizontalAlignment.Left, -1, 14, IndustrialTheme.SteelText);

            string hint = "[SCROLL / TAB / CLICK TAB] SWITCH CATEGORY";
            Vector2 hSize = monoFont.GetStringSize(hint, HorizontalAlignment.Center, -1, 11);
            DrawString(monoFont, new Vector2(center.X - hSize.X * 0.5f, center.Y + outerR + 30.0f), hint, HorizontalAlignment.Left, -1, 11, IndustrialTheme.MutedText);

            DrawCategoryBar(center - new Vector2(0.0f, outerR + 36.0f), hdrFont);
        }

        private void DrawCategoryBar(Vector2 barCenter, Font font)
        {
            const float pillW = 104.0f;
            const float pillH = 26.0f;
            const float gap = 6.0f;
            float totalW = CategoryNames.Length * pillW + (CategoryNames.Length - 1) * gap;
            float startX = barCenter.X - totalW * 0.5f;

            for (int i = 0; i < CategoryNames.Length; i++)
            {
                WheelCategory cat = (WheelCategory)i;
                bool active = cat == _category;
                Color accent = GetCategoryAccent(cat);

                var rect = new Rect2(startX + i * (pillW + gap), barCenter.Y - pillH * 0.5f, pillW, pillH);
                _pillRects[i] = rect;
                Vector2[] poly = IndustrialTheme.BuildChamferPolygon(rect, 5.0f);
                DrawColoredPolygon(poly, active ? IndustrialTheme.GunmetalRaised.Lerp(accent, 0.22f) : IndustrialTheme.GunmetalBase);

                var closed = new Vector2[poly.Length + 1];
                poly.CopyTo(closed, 0);
                closed[poly.Length] = poly[0];
                DrawPolyline(closed, active ? IndustrialTheme.Brass : IndustrialTheme.AgedBrass, active ? 1.8f : 1.1f);

                string label = CategoryNames[i];
                Vector2 sz = font.GetStringSize(label, HorizontalAlignment.Center, -1, 11);
                DrawString(
                    font,
                    new Vector2(rect.Position.X + (pillW - sz.X) * 0.5f, rect.Position.Y + (pillH + sz.Y * 0.55f) * 0.5f),
                    label,
                    HorizontalAlignment.Left,
                    -1,
                    11,
                    active ? IndustrialTheme.Brass : IndustrialTheme.SteelText);
            }
        }

        private static Color GetCategoryAccent(WheelCategory cat) => cat switch
        {
            WheelCategory.Structures => IndustrialTheme.Brass,
            WheelCategory.Conveyors => IndustrialTheme.SignalSolid,
            WheelCategory.Pipes => IndustrialTheme.SignalFluid,
            WheelCategory.Extractors => IndustrialTheme.SignalOk,
            WheelCategory.Power => new Color(0.68f, 0.54f, 0.82f),
            _ => new Color(0.80f, 0.48f, 0.30f)
        };

        private static string GetIconKey(WheelCategory cat) => cat switch
        {
            WheelCategory.Pipes => "pipe_fluid",
            WheelCategory.Conveyors => "flow_arrow",
            WheelCategory.Extractors => "head_lift",
            WheelCategory.Power => "power_bolt",
            WheelCategory.Processing => "coal_fuel",
            _ => "tank_gauge"
        };

        private static string GetShortLabel(StructureType t) => t switch
        {
            StructureType.FluidPipe => "Pipe",
            StructureType.PipeJunction => "Junction",
            StructureType.SupportPole => "Pole",
            StructureType.ManualBloomery => "Bloomery",
            StructureType.WaterBoiler => "Boiler",
            StructureType.WaterPump => "Water Pump",
            StructureType.WaterTower => "Water Tower",
            StructureType.SteamMiner => "Steam Miner",
            StructureType.ElectricMiner => "Elec Miner",
            StructureType.LaserOpticMiner => "Laser Miner",
            StructureType.ChemicalReactor => "Reactor",
            StructureType.PcbAssembler => "PCB Maker",
            StructureType.SteamTurbine => "Turbine",
            StructureType.PowerPylon => "Pylon",
            StructureType.LaserRelay => "Laser Relay",
            StructureType.PortalGate => "Portal Gate",
            _ => t.ToString()
        };

        private void DrawWedge(Vector2 center, float rIn, float rOut, float a0, float a1, Color fill, Color border)
        {
            const int steps = 14;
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
            DrawPolyline(outline, border, 1.8f, true);
        }
    }
}
