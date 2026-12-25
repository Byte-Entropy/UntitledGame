using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * High-level operational state of a FactoryMachine, driving visual animations, lights, and HUD status.
 */
public enum MachineState : byte
{
    Idle = 0,
    Working = 1,
    Blocked = 2,
    Starved = 3
}

/*
 * Functional specialization of a FactoryMachine determining its 20 TPS tick handler, power draw, and I/O rules.
 */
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
    PipeValve = 16,
    ConcreteMixer = 17,
    Pumpjack = 18,
    CrackingTower = 19,
    FlareStack = 20
}

/*
 * FactoryMachine.cs (Core)
 * Pure-C# simulation model for every placed factory building.
 * Split across:
 *   - FactoryMachine.cs      : Identity, buffers, recipe/clock tuning, item/fluid I/O, Save/Load restore
 *   - FactoryMachine.Tick.cs : 20 TPS StepTick() dispatcher and per-machine-kind state machines
 */
public sealed partial class FactoryMachine : ISimulationTickable
{
    public const int MaxBuffer = 64;
    public const int StorageMaxBuffer = 256;

    #region Identity, Buffers & State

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

    // Overclocking past 100% scales input material cost and power draw super-linearly.
    public float OverclockInputMultiplier => ClockScale <= 1.0f ? 1.0f : MathF.Pow(ClockScale, 1.65f);

    public float EffectivePowerDrawMw => PowerDrawMw <= 0.0f
        ? 0.0f
        : PowerDrawMw * (ClockScale <= 1.0f ? MathF.Pow(ClockScale, 1.35f) : MathF.Pow(ClockScale, 1.85f));

    public int EffectiveDurationTicks => Math.Max(2, (int)Math.Round(CraftDurationTicks / ClockScale));

    /*
     * Scales a base recipe ingredient quantity by OverclockInputMultiplier (rounded up, min 1).
     */
    public int GetScaledIngredientCount(int baseCount) => Math.Max(1, (int)Math.Ceiling(baseCount * OverclockInputMultiplier));

    /*
     * Sets the machine's clock speed snapped to 5% increments within [0.25, 2.0] (25%–200%).
     */
    public void SetClockScale(float scale)
    {
        // Quantize to 0.05 steps (1/20) to match UI slider increments and avoid float drift.
        ClockScale = Math.Clamp(MathF.Round(scale * 20.0f) / 20.0f, 0.25f, 2.0f);
    }

    public bool SupportsClockTuning => IsMiner || SupportsRecipeSelection || Kind is MachineKind.WaterPump or MachineKind.WaterBoiler or MachineKind.PipeValve or MachineKind.Pumpjack;

    #endregion

    public float CraftProgressRatio => EffectiveDurationTicks > 0
        ? Math.Clamp(CraftProgressTicks / (float)EffectiveDurationTicks, 0.0f, 1.0f)
        : 0.0f;

    public bool IsMiner => Kind is MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner;

    public bool HasChimney => Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.SteamTurbine;

    public bool SupportsRecipeSelection => Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor or MachineKind.PcbAssembler or MachineKind.ConcreteMixer or MachineKind.CrackingTower;

    /*
     * Constructs a FactoryMachine with default craft durations, power draw/generation,
     * and auto-selects the first catalog recipe for multi-recipe processors.
     */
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
            MachineKind.ConcreteMixer => 26,
            MachineKind.Pumpjack => 16,
            MachineKind.CrackingTower => 28,
            MachineKind.FlareStack => 10,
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
            MachineKind.ConcreteMixer => 10.0f,
            MachineKind.Pumpjack => 12.0f,
            MachineKind.CrackingTower => 20.0f,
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

    /*
     * Resolves the currently selected RecipeDef for this processor, falling back to its first valid recipe.
     * Returns null for non-recipe machines (miners, pumps, boilers, etc.).
     */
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

    /*
     * Switches this processor's active recipe by ID, resetting craft progress and returning Working to Idle.
     */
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

    /*
     * Returns the current solid input buffer count for the specified ItemId (0 if absent).
     */
    public int GetInputBufferCount(ItemId item) => _inputBuffers.GetValueOrDefault(item);

    /*
     * Returns true if this machine's PipeIn port can accept the specified fluid ItemId.
     */
    public bool AcceptsFluidInput(ItemId fluid)
    {
        if (fluid == ItemId.None) return false;
        return Kind switch
        {
            MachineKind.WaterBoiler => fluid == ItemId.FreshWater,
            MachineKind.WaterTower => fluid is ItemId.FreshWater or ItemId.Brine,
            MachineKind.WaterPump or MachineKind.SteamMiner or MachineKind.SteamTurbine => fluid == ItemId.Steam,
            MachineKind.ChemicalReactor => fluid is ItemId.Brine or ItemId.FreshWater or ItemId.Chlorine,
            MachineKind.ConcreteMixer => fluid is ItemId.FreshWater or ItemId.HeavyOil,
            MachineKind.CrackingTower => fluid == ItemId.CrudeOil,
            MachineKind.FlareStack => fluid == ItemId.NaturalGas,
            MachineKind.PcbAssembler => fluid == ItemId.Chlorine,
            MachineKind.PipeValve => ItemCatalog.IsFluid(fluid),
            _ => false
        };
    }

    /*
     * Transfers up to amount of fluid from a connected PipeIn into this machine's fluid buffer.
     * WaterTowers route directly into StoredFluid (scaled by 0.08 for large tank volume).
     */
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

    /*
     * Draws up to amount from StoredFluid (pumps, towers, chemical reactors) into an outgoing pipe.
     * Returns true and outputs the fluid ID if available, clearing StoredFluid when depleted.
     */
    public bool TryDrawStoredFluid(float amount, out ItemId fluid)
    {
        fluid = StoredFluid;
        if (fluid == ItemId.None || FluidStorageLevel <= 0.005f) return false;
        FluidStorageLevel = Math.Max(0.0f, FluidStorageLevel - amount);
        if (FluidStorageLevel <= 0.001f) StoredFluid = ItemId.None;
        return true;
    }

    /*
     * Draws up to amount through an open PipeValve from its FluidInputLevel into an outgoing pipe.
     * Returns false if the valve is closed or empty.
     */
    public bool TryDrawValveFluid(float amount, out ItemId fluid)
    {
        fluid = FluidInputItem;
        if (!ValveOpen || fluid == ItemId.None || FluidInputLevel <= 0.005f) return false;
        FluidInputLevel = Math.Max(0.0f, FluidInputLevel - amount);
        if (FluidInputLevel <= 0.001f) FluidInputItem = ItemId.None;
        return true;
    }

    /*
     * Hand-cranks a WaterPump (via player interact), adding 24 ticks of manual pumping (capped at 60)
     * and immediately priming StoredFluid so pipes can start filling.
     */
    public bool TriggerManualPump()
    {
        if (Kind != MachineKind.WaterPump || FluidOutput == ItemId.None) return false;
        ManualPumpTicks = Math.Min(60, ManualPumpTicks + 24);
        StoredFluid = FluidOutput;
        FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.18f);
        return true;
    }

    /*
     * Attempts to push an incoming solid item from a belt or player transfer into this machine.
     * Routes Coal into FuelCount for fuel-burning machines, or validates against the active recipe
     * for multi-slot processors (Bloomery, Smelter, ChemicalReactor, PcbAssembler).
     */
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

    /*
     * Receives an item teleported from a linked PortalGate into this gate's output buffer.
     * Returns false if the output buffer is full or holds a different item type.
     */
    public bool TryReceivePortalItem(ItemId item)
    {
        if (OutputCount >= MaxBuffer) return false;
        if (OutputItem != ItemId.None && OutputItem != item && OutputCount > 0) return false;
        OutputItem = item;
        OutputCount++;
        return true;
    }

    /*
     * Pops a single item from the output buffer for belt extraction. Returns ItemId.None if empty.
     */
    public ItemId TryPullOutput()
    {
        if (OutputCount <= 0 || OutputItem == ItemId.None) return ItemId.None;
        OutputCount--;
        ItemId taken = OutputItem;
        if (OutputCount == 0) OutputItem = ItemId.None;
        return taken;
    }

    /*
     * Drains the entire output buffer (for player manual collection) and returns the count taken.
     */
    public int CollectAllOutputs(out ItemId item)
    {
        item = OutputItem;
        int count = OutputCount;
        OutputCount = 0;
        OutputItem = ItemId.None;
        return count;
    }

    /*
     * Adds coal fuel directly to FuelCount (manual player loading), clamped to MaxBuffer.
     */
    public void AddFuel(int amount)
    {
        FuelCount = Math.Min(MaxBuffer, FuelCount + Math.Max(0, amount));
    }

    /*
     * Empties accumulated bloomery slag (via player interact) and returns how much was cleared.
     */
    public int ClearSlag()
    {
        int cleared = SlagCount;
        SlagCount = 0;
        return cleared;
    }

    /*
     * Pops one unit of Slag for automated extraction onto a bloomery's secondary BeltOut port.
     */
    public bool TryPullSlag()
    {
        if (SlagCount <= 0) return false;
        SlagCount--;
        return true;
    }

    /*
     * Restores persisted machine state (recipe, clock, buffers, fluid levels, pressure) from save data,
     * clamping all numeric fields to valid capacity ranges.
     */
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

}
