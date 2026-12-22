using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public enum MachineState : byte
{
    Idle = 0,
    Working = 1,
    Blocked = 2,
    Starved = 3
}

public enum MachineKind : byte
{
    ManualBloomery = 0,
    WaterBoiler = 1,
    SteamMiner = 2,
    ElectricMiner = 3,
    LaserOpticMiner = 4,
    Smelter = 5,
    ChemicalReactor = 6,
    PcbAssembler = 7,
    SteamTurbine = 8,
    PowerPylon = 9,
    LaserRelay = 10,
    PortalGate = 11,
    WaterPump = 12,
    WaterTower = 13,
    StorageDepot = 14,
    SlagSink = 15,
    PipeValve = 16
}

public sealed class FactoryMachine
{
    public const int MaxBuffer = 64;
    public const int StorageMaxBuffer = 256;

    public int StructureId { get; }
    public MachineKind Kind { get; }
    public int GridX { get; }
    public int GridZ { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public int YawSteps { get; }

    public MachineState State { get; private set; } = MachineState.Idle;
    public string StatusNote { get; private set; } = "Ready";

    private readonly Dictionary<ItemId, int> _inputBuffers = new();
    public IReadOnlyDictionary<ItemId, int> InputBuffers => _inputBuffers;

    public ItemId InputItem
    {
        get
        {
            foreach (var kvp in _inputBuffers)
            {
                if (kvp.Value > 0) return kvp.Key;
            }
            return ItemId.None;
        }
    }

    public int InputCount
    {
        get
        {
            int sum = 0;
            foreach (var kvp in _inputBuffers) sum += kvp.Value;
            return sum;
        }
    }

    public string? SelectedRecipeId { get; private set; }
    public int FuelCount { get; private set; }
    public int SlagCount { get; private set; }
    public int TotalCrushed { get; private set; }
    private int _sinkActiveTicks;
    public ItemId OutputItem { get; private set; } = ItemId.None;
    public int OutputCount { get; private set; }

    public ItemId FluidInputItem { get; private set; } = ItemId.None;
    public float FluidInputLevel { get; private set; }

    public ItemId StoredFluid { get; private set; } = ItemId.None;
    public float FluidStorageLevel { get; private set; }
    public int ManualPumpTicks { get; private set; }

    public int CraftProgressTicks { get; private set; }
    public int CraftDurationTicks { get; private set; }
    public ItemId ExtractionSource { get; }
    public ItemId FluidOutput { get; }
    public float BoilerPressure { get; private set; }

    public float PowerDrawMw { get; }
    public float PowerGenerationMw { get; }
    public bool IsPowered { get; set; }
    public int LinkedPortalId { get; set; } = -1;
    public bool ValveOpen { get; set; } = true;
    public float ClockScale { get; private set; } = 1.0f;

    public float OverclockInputMultiplier => ClockScale <= 1.0f ? 1.0f : MathF.Pow(ClockScale, 1.65f);

    public float EffectivePowerDrawMw => PowerDrawMw <= 0.0f
        ? 0.0f
        : PowerDrawMw * (ClockScale <= 1.0f ? MathF.Pow(ClockScale, 1.35f) : MathF.Pow(ClockScale, 1.85f));

    public int EffectiveDurationTicks => Math.Max(2, (int)Math.Round(CraftDurationTicks / ClockScale));

    public int GetScaledIngredientCount(int baseCount) => Math.Max(1, (int)Math.Ceiling(baseCount * OverclockInputMultiplier));

    public void SetClockScale(float scale)
    {
        ClockScale = Math.Clamp(MathF.Round(scale * 20.0f) / 20.0f, 0.25f, 2.0f);
    }

    public bool SupportsClockTuning => IsMiner || SupportsRecipeSelection || Kind is MachineKind.WaterPump or MachineKind.WaterBoiler or MachineKind.PipeValve;

    public float CraftProgressRatio => EffectiveDurationTicks > 0
        ? Math.Clamp(CraftProgressTicks / (float)EffectiveDurationTicks, 0.0f, 1.0f)
        : 0.0f;

    public bool IsMiner => Kind is MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner;

    public bool HasChimney => Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.SteamTurbine;

    public bool SupportsRecipeSelection => Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor or MachineKind.PcbAssembler;

    public FactoryMachine(
        int structureId,
        MachineKind kind,
        int gridX,
        int gridZ,
        float worldX,
        float worldY,
        float worldZ,
        int yawSteps,
        ItemId extractionSource = ItemId.None,
        ItemId fluidOutput = ItemId.None)
    {
        StructureId = structureId;
        Kind = kind;
        GridX = gridX;
        GridZ = gridZ;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        YawSteps = ((yawSteps % 4) + 4) % 4;
        ExtractionSource = extractionSource;
        FluidOutput = fluidOutput;

        CraftDurationTicks = kind switch
        {
            MachineKind.SteamMiner => 24,
            MachineKind.ElectricMiner => 12,
            MachineKind.LaserOpticMiner => 8,
            MachineKind.ManualBloomery => 40,
            MachineKind.Smelter => 24,
            MachineKind.ChemicalReactor => 30,
            MachineKind.PcbAssembler => 36,
            MachineKind.WaterBoiler => 10,
            MachineKind.SteamTurbine => 10,
            MachineKind.WaterPump => 16,
            MachineKind.WaterTower => 10,
            MachineKind.PortalGate => 4,
            _ => 20
        };

        PowerGenerationMw = kind == MachineKind.SteamTurbine ? 40.0f : 0.0f;
        PowerDrawMw = kind switch
        {
            MachineKind.ElectricMiner => 8.0f,
            MachineKind.LaserOpticMiner => 24.0f,
            MachineKind.Smelter => 5.0f,
            MachineKind.ChemicalReactor => 16.0f,
            MachineKind.PcbAssembler => 14.0f,
            MachineKind.PortalGate => 50.0f,
            _ => 0.0f
        };

        if (SupportsRecipeSelection)
        {
            List<RecipeDef> recipes = RecipeCatalog.GetForMachine(kind);
            if (recipes.Count > 0)
            {
                SelectedRecipeId = recipes[0].Id;
                CraftDurationTicks = recipes[0].DurationTicks;
            }
        }
    }

    public RecipeDef? GetActiveRecipe()
    {
        if (!SupportsRecipeSelection) return null;
        if (!string.IsNullOrEmpty(SelectedRecipeId))
        {
            for (int i = 0; i < RecipeCatalog.All.Count; i++)
            {
                if (RecipeCatalog.All[i].Id == SelectedRecipeId && RecipeCatalog.All[i].Machine == Kind)
                {
                    return RecipeCatalog.All[i];
                }
            }
        }
        List<RecipeDef> list = RecipeCatalog.GetForMachine(Kind);
        return list.Count > 0 ? list[0] : null;
    }

    public void SetRecipe(string? recipeId)
    {
        if (!SupportsRecipeSelection) return;
        SelectedRecipeId = recipeId;
        RecipeDef? r = GetActiveRecipe();
        if (r != null)
        {
            CraftDurationTicks = r.DurationTicks;
            CraftProgressTicks = 0;
            if (State == MachineState.Working) State = MachineState.Idle;
        }
    }

    public int GetInputBufferCount(ItemId item) => _inputBuffers.GetValueOrDefault(item);

    public bool AcceptsFluidInput(ItemId fluid)
    {
        if (fluid == ItemId.None) return false;
        return Kind switch
        {
            MachineKind.WaterBoiler => fluid == ItemId.FreshWater,
            MachineKind.WaterTower => fluid is ItemId.FreshWater or ItemId.Brine,
            MachineKind.WaterPump or MachineKind.SteamMiner or MachineKind.SteamTurbine => fluid == ItemId.Steam,
            MachineKind.ChemicalReactor => fluid is ItemId.Brine or ItemId.FreshWater or ItemId.Chlorine,
            MachineKind.PcbAssembler => fluid == ItemId.Chlorine,
            MachineKind.PipeValve => ItemCatalog.IsFluid(fluid),
            _ => false
        };
    }

    public bool SupplyFluid(ItemId fluid, float amount)
    {
        if (!AcceptsFluidInput(fluid) || amount <= 0.0f) return false;

        if (Kind == MachineKind.WaterTower)
        {
            if (StoredFluid != ItemId.None && StoredFluid != fluid && FluidStorageLevel > 0.005f) return false;
            float room = 1.0f - FluidStorageLevel;
            if (room <= 0.0005f) return false;
            StoredFluid = fluid;
            FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + Math.Min(room, amount * 0.08f));
            return true;
        }

        if (FluidInputItem == ItemId.None || FluidInputLevel <= 0.005f)
        {
            FluidInputItem = fluid;
        }
        if (FluidInputItem != fluid) return false;

        float need = 1.0f - FluidInputLevel;
        if (need <= 0.0005f) return false;

        FluidInputLevel = Math.Min(1.0f, FluidInputLevel + Math.Min(need, amount));
        return true;
    }

    public bool TryDrawStoredFluid(float amount, out ItemId fluid)
    {
        fluid = StoredFluid;
        if (fluid == ItemId.None || FluidStorageLevel <= 0.005f) return false;
        FluidStorageLevel = Math.Max(0.0f, FluidStorageLevel - amount);
        if (FluidStorageLevel <= 0.001f) StoredFluid = ItemId.None;
        return true;
    }

    public bool TryDrawValveFluid(float amount, out ItemId fluid)
    {
        fluid = FluidInputItem;
        if (!ValveOpen || fluid == ItemId.None || FluidInputLevel <= 0.005f) return false;
        FluidInputLevel = Math.Max(0.0f, FluidInputLevel - amount);
        if (FluidInputLevel <= 0.001f) FluidInputItem = ItemId.None;
        return true;
    }

    public bool TriggerManualPump()
    {
        if (Kind != MachineKind.WaterPump || FluidOutput == ItemId.None) return false;
        ManualPumpTicks = Math.Min(60, ManualPumpTicks + 24);
        StoredFluid = FluidOutput;
        FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.18f);
        return true;
    }

    public bool TryInsertItem(ItemId item)
    {
        if (item == ItemId.None || ItemCatalog.IsFluid(item)) return false;

        if (item == ItemId.Coal && (Kind == MachineKind.ManualBloomery || Kind == MachineKind.WaterBoiler) && FuelCount < MaxBuffer)
        {
            FuelCount++;
            return true;
        }

        if (Kind == MachineKind.StorageDepot)
        {
            if (OutputCount >= StorageMaxBuffer) return false;
            if (OutputCount > 0 && OutputItem != ItemId.None && OutputItem != item) return false;
            OutputItem = item;
            OutputCount++;
            return true;
        }

        if (Kind == MachineKind.SlagSink)
        {
            TotalCrushed++;
            _sinkActiveTicks = 24;
            return true;
        }

        if (Kind == MachineKind.PortalGate)
        {
            if (GetInputBufferCount(item) >= MaxBuffer) return false;
            _inputBuffers[item] = GetInputBufferCount(item) + 1;
            return true;
        }

        if (!SupportsRecipeSelection) return false;

        RecipeDef? active = GetActiveRecipe();
        if (active != null && RecipeNeedsSolid(active, item))
        {
            int cur = GetInputBufferCount(item);
            if (cur >= MaxBuffer) return false;
            _inputBuffers[item] = cur + 1;
            return true;
        }

        RecipeDef? matched = RecipeCatalog.FindMatchingSingleInput(Kind, item);
        if (matched != null)
        {
            if (InputCount == 0) SetRecipe(matched.Id);
            int cur = GetInputBufferCount(item);
            if (cur >= MaxBuffer) return false;
            _inputBuffers[item] = cur + 1;
            return true;
        }

        return false;
    }

    public bool TryReceivePortalItem(ItemId item)
    {
        if (OutputCount >= MaxBuffer) return false;
        if (OutputItem != ItemId.None && OutputItem != item && OutputCount > 0) return false;
        OutputItem = item;
        OutputCount++;
        return true;
    }

    public ItemId TryPullOutput()
    {
        if (OutputCount <= 0 || OutputItem == ItemId.None) return ItemId.None;
        OutputCount--;
        ItemId taken = OutputItem;
        if (OutputCount == 0) OutputItem = ItemId.None;
        return taken;
    }

    public int CollectAllOutputs(out ItemId item)
    {
        item = OutputItem;
        int count = OutputCount;
        OutputCount = 0;
        OutputItem = ItemId.None;
        return count;
    }

    public void AddFuel(int amount)
    {
        FuelCount = Math.Min(MaxBuffer, FuelCount + Math.Max(0, amount));
    }

    public int ClearSlag()
    {
        int cleared = SlagCount;
        SlagCount = 0;
        return cleared;
    }

    public bool TryPullSlag()
    {
        if (SlagCount <= 0) return false;
        SlagCount--;
        return true;
    }

    public void RestoreState(
        string? selectedRecipeId,
        Dictionary<ItemId, int>? inputBuffers,
        int fuelCount,
        int slagCount,
        ItemId outputItem,
        int outputCount,
        ItemId fluidInputItem,
        float fluidInputLevel,
        ItemId storedFluid,
        float fluidStorageLevel,
        float boilerPressure,
        float clockScale = 1.0f)
    {
        if (!string.IsNullOrEmpty(selectedRecipeId)) SetRecipe(selectedRecipeId);
        SetClockScale(clockScale <= 0.01f ? 1.0f : clockScale);
        _inputBuffers.Clear();
        if (inputBuffers != null)
        {
            foreach (var kvp in inputBuffers)
            {
                if (kvp.Value > 0) _inputBuffers[kvp.Key] = kvp.Value;
            }
        }
        FuelCount = Math.Clamp(fuelCount, 0, MaxBuffer);
        SlagCount = Math.Max(0, slagCount);
        OutputItem = outputItem;
        int cap = Kind == MachineKind.StorageDepot ? StorageMaxBuffer : MaxBuffer;
        OutputCount = Math.Clamp(outputCount, 0, cap);
        FluidInputItem = fluidInputItem;
        FluidInputLevel = Math.Clamp(fluidInputLevel, 0.0f, 1.0f);
        StoredFluid = storedFluid;
        FluidStorageLevel = Math.Clamp(fluidStorageLevel, 0.0f, 1.0f);
        BoilerPressure = Math.Clamp(boilerPressure, 0.0f, 1.0f);
    }

    public void StepTick()
    {
        switch (Kind)
        {
            case MachineKind.WaterPump:
                StepWaterPump();
                return;
            case MachineKind.WaterTower:
                StepWaterTower();
                return;
            case MachineKind.WaterBoiler:
                StepBoiler();
                return;
            case MachineKind.SteamTurbine:
                StepTurbine();
                return;
            case MachineKind.PowerPylon:
            case MachineKind.LaserRelay:
                State = IsPowered ? MachineState.Working : MachineState.Idle;
                StatusNote = IsPowered ? "Grid Energized" : "No Power Source";
                return;
            case MachineKind.PortalGate:
                State = IsPowered ? MachineState.Working : MachineState.Starved;
                StatusNote = IsPowered ? "Rift Linked (50 MW)" : "Needs 50 MW Power";
                return;
            case MachineKind.StorageDepot:
                State = OutputCount > 0 ? MachineState.Working : MachineState.Idle;
                StatusNote = OutputCount > 0
                    ? $"Storing {OutputCount}/{StorageMaxBuffer} {ItemCatalog.GetDisplayName(OutputItem)}"
                    : $"Empty Depot (0/{StorageMaxBuffer})";
                return;
            case MachineKind.SlagSink:
                if (_sinkActiveTicks > 0)
                {
                    _sinkActiveTicks--;
                    State = MachineState.Working;
                    StatusNote = $"Crushing Waste (Total: {TotalCrushed})";
                }
                else
                {
                    State = MachineState.Idle;
                    StatusNote = $"Ready — Disposal Sink (Total: {TotalCrushed})";
                }
                return;
            case MachineKind.PipeValve:
                if (!ValveOpen)
                {
                    State = MachineState.Blocked;
                    StatusNote = "Valve CLOSED — Flow Halted";
                }
                else if (FluidInputLevel > 0.01f && FluidInputItem != ItemId.None)
                {
                    State = MachineState.Working;
                    StatusNote = $"One-Way Flow OPEN ({Math.Round(Math.Min(ClockScale, 1.0f) * 100.0f)}%)";
                }
                else
                {
                    State = MachineState.Idle;
                    StatusNote = $"Valve OPEN — Awaiting Fluid ({Math.Round(Math.Min(ClockScale, 1.0f) * 100.0f)}%)";
                }
                return;
        }

        if (IsMiner)
        {
            StepMiner();
            return;
        }

        StepProcessor();
    }

    private void StepWaterPump()
    {
        if (FluidOutput == ItemId.None)
        {
            State = MachineState.Starved;
            StatusNote = "Place on Water Shoreline";
            return;
        }

        bool steamDriven = FluidInputItem == ItemId.Steam && FluidInputLevel >= 0.04f;
        if (steamDriven)
        {
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.025f);
            StoredFluid = FluidOutput;
            FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.08f);
            State = MachineState.Working;
            StatusNote = "Steam-Driven Pumping (+14m Lift)";
            return;
        }

        if (IsPowered)
        {
            StoredFluid = FluidOutput;
            FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.09f);
            State = MachineState.Working;
            StatusNote = "Electric Pumping (6 MW, +14m Lift)";
            return;
        }

        if (ManualPumpTicks > 0)
        {
            ManualPumpTicks--;
            StoredFluid = FluidOutput;
            FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.03f);
            State = MachineState.Working;
            StatusNote = "Manual Hand-Crank Pumping";
            return;
        }

        State = MachineState.Starved;
        StatusNote = "Crank [F], Pipe Steam, or Power (6 MW)";
    }

    private void StepWaterTower()
    {
        if (FluidStorageLevel > 0.005f && StoredFluid != ItemId.None)
        {
            State = MachineState.Working;
            StatusNote = $"Gravity Reservoir ({Math.Round(FluidStorageLevel * 1000.0f)}/1000 L)";
        }
        else
        {
            State = MachineState.Idle;
            StatusNote = "Empty — Pump Water into PipeIn";
        }
    }

    private void StepBoiler()
    {
        if (FluidInputItem != ItemId.FreshWater || FluidInputLevel < 0.02f)
        {
            State = MachineState.Starved;
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.04f);
            StatusNote = "Needs Fresh Water (PipeIn)";
            return;
        }

        if (FuelCount <= 0)
        {
            State = MachineState.Starved;
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.03f);
            StatusNote = "Needs Coal (BeltIn or Manual)";
            return;
        }

        FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.005f);
        State = MachineState.Working;
        BoilerPressure = Math.Min(1.0f, BoilerPressure + 0.04f);
        StatusNote = "Boiling — Steam Exhaust at Chimney";
        CraftProgressTicks++;
        if (CraftProgressTicks >= CraftDurationTicks * 12)
        {
            CraftProgressTicks = 0;
            FuelCount = Math.Max(0, FuelCount - 1);
        }
    }

    private void StepTurbine()
    {
        float threshold = State == MachineState.Working ? 0.012f : 0.05f;
        if (FluidInputItem == ItemId.Steam && FluidInputLevel >= threshold)
        {
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.022f);
            BoilerPressure = Math.Min(1.0f, BoilerPressure + 0.08f);
            State = MachineState.Working;
            StatusNote = "Generating +40 MW";
        }
        else
        {
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.05f);
            State = MachineState.Starved;
            StatusNote = "Needs Chimney Steam (PipeIn)";
        }
    }

    private void StepMiner()
    {
        if (ExtractionSource == ItemId.None)
        {
            State = MachineState.Idle;
            StatusNote = "Place on Mineral Deposit";
            return;
        }

        if (Kind == MachineKind.SteamMiner)
        {
            if (FluidInputItem != ItemId.Steam || FluidInputLevel < 0.05f)
            {
                State = MachineState.Starved;
                StatusNote = "Needs Chimney Steam (PipeIn)";
                return;
            }
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.032f);
        }
        else if (PowerDrawMw > 0.0f && !IsPowered)
        {
            State = MachineState.Starved;
            StatusNote = $"Needs {PowerDrawMw:F0} MW Power";
            return;
        }

        if (OutputCount >= MaxBuffer)
        {
            State = MachineState.Blocked;
            StatusNote = "Output Buffer Full";
            return;
        }

        State = MachineState.Working;
        StatusNote = $"Extracting {ItemCatalog.GetDisplayName(ExtractionSource)}";
        CraftProgressTicks++;
        if (CraftProgressTicks >= EffectiveDurationTicks)
        {
            CraftProgressTicks = 0;
            OutputItem = ExtractionSource;
            OutputCount++;
        }
    }

    private void StepProcessor()
    {
        if (Kind == MachineKind.ManualBloomery && SlagCount >= 6)
        {
            State = MachineState.Blocked;
            StatusNote = "Slag Full — Clear via [F]";
            return;
        }

        if (Kind == MachineKind.ManualBloomery && State != MachineState.Working && FuelCount <= 0)
        {
            State = MachineState.Starved;
            StatusNote = "Needs Coal (BeltIn or Manual)";
            return;
        }

        if (PowerDrawMw > 0.0f && !IsPowered)
        {
            State = MachineState.Starved;
            StatusNote = $"Needs {PowerDrawMw:F0} MW Power";
            return;
        }

        RecipeDef? recipe = GetActiveRecipe();
        if (recipe == null || recipe.Outputs.Length == 0)
        {
            State = MachineState.Idle;
            StatusNote = "Select a Recipe [F]";
            return;
        }

        ItemId primaryOut = recipe.Outputs[0].Item;
        int outYield = recipe.Outputs[0].Count;
        for (int i = 0; i < recipe.Outputs.Length; i++)
        {
            if (!ItemCatalog.IsFluid(recipe.Outputs[i].Item) && recipe.Outputs[i].Item != ItemId.Slag)
            {
                primaryOut = recipe.Outputs[i].Item;
                outYield = recipe.Outputs[i].Count;
                break;
            }
        }

        if (OutputCount + outYield > MaxBuffer)
        {
            State = MachineState.Blocked;
            StatusNote = "Output Buffer Full";
            return;
        }

        if (State != MachineState.Working)
        {
            if (!HasAllIngredients(recipe, out string missing))
            {
                State = MachineState.Idle;
                StatusNote = missing;
                return;
            }

            if (OutputItem != ItemId.None && OutputItem != primaryOut && OutputCount > 0)
            {
                State = MachineState.Blocked;
                StatusNote = "Output Slot Mismatch";
                return;
            }

            ConsumeIngredients(recipe);
            if (Kind == MachineKind.ManualBloomery) FuelCount = Math.Max(0, FuelCount - 1);
            CraftDurationTicks = recipe.DurationTicks;
            CraftProgressTicks = 0;
            State = MachineState.Working;
            StatusNote = $"Crafting {recipe.Title}";
        }

        CraftProgressTicks++;
        if (CraftProgressTicks >= EffectiveDurationTicks)
        {
            CraftProgressTicks = 0;
            for (int i = 0; i < recipe.Outputs.Length; i++)
            {
                RecipeIngredient o = recipe.Outputs[i];
                if (o.Item == ItemId.Slag)
                {
                    SlagCount += o.Count;
                }
                else if (ItemCatalog.IsFluid(o.Item))
                {
                    StoredFluid = o.Item;
                    FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.25f * o.Count);
                }
                else
                {
                    OutputItem = o.Item;
                    OutputCount = Math.Min(MaxBuffer, OutputCount + o.Count);
                }
            }
            State = MachineState.Idle;
        }
    }

    private bool HasAllIngredients(RecipeDef recipe, out string missing)
    {
        for (int i = 0; i < recipe.Inputs.Length; i++)
        {
            RecipeIngredient ing = recipe.Inputs[i];
            if (Kind == MachineKind.ManualBloomery && ing.Item == ItemId.Coal) continue;

            if (ItemCatalog.IsFluid(ing.Item))
            {
                float needFluid = 0.12f * OverclockInputMultiplier;
                if (FluidInputItem != ing.Item || FluidInputLevel < needFluid)
                {
                    missing = $"Needs {ItemCatalog.GetDisplayName(ing.Item)} (PipeIn)";
                    return false;
                }
            }
            else
            {
                int needed = GetScaledIngredientCount(ing.Count);
                if (GetInputBufferCount(ing.Item) < needed)
                {
                    missing = $"Needs {needed}x {ItemCatalog.GetDisplayName(ing.Item)}";
                    return false;
                }
            }
        }
        missing = "";
        return true;
    }

    private void ConsumeIngredients(RecipeDef recipe)
    {
        for (int i = 0; i < recipe.Inputs.Length; i++)
        {
            RecipeIngredient ing = recipe.Inputs[i];
            if (Kind == MachineKind.ManualBloomery && ing.Item == ItemId.Coal) continue;

            if (ItemCatalog.IsFluid(ing.Item))
            {
                FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.12f * OverclockInputMultiplier);
            }
            else
            {
                int needed = GetScaledIngredientCount(ing.Count);
                int rem = Math.Max(0, GetInputBufferCount(ing.Item) - needed);
                if (rem == 0) _inputBuffers.Remove(ing.Item);
                else _inputBuffers[ing.Item] = rem;
            }
        }
    }

    private static bool RecipeNeedsSolid(RecipeDef recipe, ItemId item)
    {
        for (int i = 0; i < recipe.Inputs.Length; i++)
        {
            if (recipe.Inputs[i].Item == item && !ItemCatalog.IsFluid(item)) return true;
        }
        return false;
    }

    public ItemId TryConsumePortalInput()
    {
        foreach (var kvp in _inputBuffers)
        {
            if (kvp.Value > 0)
            {
                ItemId item = kvp.Key;
                int rem = kvp.Value - 1;
                if (rem == 0) _inputBuffers.Remove(item);
                else _inputBuffers[item] = rem;
                return item;
            }
        }
        return ItemId.None;
    }
}
