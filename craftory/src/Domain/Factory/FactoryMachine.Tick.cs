using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * FactoryMachine.Tick.cs
 * Per-tick (20 TPS) state machine execution for every MachineKind:
 * WaterPump, WaterTower, WaterBoiler, SteamTurbine, Miners, Processors, and PortalGate.
 */
public sealed partial class FactoryMachine
{
    /*
     * Entry point called every 20 TPS tick by SimulationWorld.RunSingleTick().
     * Dispatches to the specialized state-machine handler for this machine's MachineKind.
     */
    public void StepTick()
    {
        switch (Kind)
        {
            case MachineKind.WaterPump:
                StepWaterPump();
                return;
            case MachineKind.Pumpjack:
                StepPumpjack();
                return;
            case MachineKind.FlareStack:
                StepFlareStack();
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
                    StatusNote = $"Ready â€” Disposal Sink (Total: {TotalCrushed})";
                }
                return;
            case MachineKind.PipeValve:
                if (!ValveOpen)
                {
                    State = MachineState.Blocked;
                    StatusNote = "Valve CLOSED â€” Flow Halted";
                }
                else if (FluidInputLevel > 0.01f && FluidInputItem != ItemId.None)
                {
                    State = MachineState.Working;
                    StatusNote = $"One-Way Flow OPEN ({Math.Round(Math.Min(ClockScale, 1.0f) * 100.0f)}%)";
                }
                else
                {
                    State = MachineState.Idle;
                    StatusNote = $"Valve OPEN â€” Awaiting Fluid ({Math.Round(Math.Min(ClockScale, 1.0f) * 100.0f)}%)";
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

    /*
     * Steps a WaterPump: extracts shoreline FreshWater/Brine using Steam, Grid Power (6 MW),
     * or manual hand-crank ticks (in that priority order) into FluidStorageLevel.
     */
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

    /*
     * Steps a Pumpjack: extracts CrudeOil when powered and placed on a CrudeOil seep,
     * stalling cleanly on fluid output backpressure (>= 0.99f).
     */
    private void StepPumpjack()
    {
        if (FluidOutput != ItemId.CrudeOil && ExtractionSource != ItemId.CrudeOil)
        {
            State = MachineState.Starved;
            StatusNote = "Place on Crude Oil Seep";
            return;
        }

        if (PowerDrawMw > 0.0f && !IsPowered)
        {
            State = MachineState.Starved;
            StatusNote = $"Needs {PowerDrawMw:F0} MW Power";
            return;
        }

        if (FluidStorageLevel >= 0.99f)
        {
            State = MachineState.Blocked;
            StatusNote = "Fluid Output Full";
            return;
        }

        StoredFluid = ItemId.CrudeOil;
        FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + 0.06f * ClockScale);
        State = MachineState.Working;
        StatusNote = "Extracting Crude Oil";
    }

    /*
     * Steps a FlareStack: safely vents excess NaturalGas to relieve pipe backpressure.
     */
    private void StepFlareStack()
    {
        if (FluidInputItem == ItemId.NaturalGas && FluidInputLevel > 0.01f)
        {
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.08f);
            if (FluidInputLevel <= 0.005f) FluidInputItem = ItemId.None;
            // TODO(M3): Emit chunk pollution scalar here.
            State = MachineState.Working;
            StatusNote = "Flaring Natural Gas";
            return;
        }

        State = MachineState.Idle;
        StatusNote = "Awaiting Natural Gas (PipeIn)";
    }

    /*
     * Steps a WaterTower gravity reservoir, reporting Working while it holds stored fluid.
     */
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
            StatusNote = "Empty â€” Pump Water into PipeIn";
        }
    }

    /*
     * Steps a WaterBoiler: consumes FreshWater and Coal to build BoilerPressure for chimney Steam exhaust.
     * Each unit of Coal burns for 12x CraftDurationTicks before decrementing FuelCount.
     */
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
        StatusNote = "Boiling â€” Steam Exhaust at Chimney";
        CraftProgressTicks++;
        if (CraftProgressTicks >= CraftDurationTicks * 12)
        {
            CraftProgressTicks = 0;
            FuelCount = Math.Max(0, FuelCount - 1);
        }
    }

    /*
     * Steps a SteamTurbine generator: burns piped Steam to stay Working (+40 MW).
     * Uses hysteresis (0.012 while running vs 0.05 to start) to prevent rapid power-grid flicker.
     */
    private void StepTurbine()
    {
        // Lower steam threshold once running to avoid oscillation when steam flow is borderline.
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

    /*
     * Steps SteamMiner, ElectricMiner, and LaserOpticMiner: verifies deposit, steam/grid power,
     * and output buffer headroom before advancing extraction progress.
     */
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

    /*
     * Runs multi-slot recipe crafting (ManualBloomery, Smelter, ChemicalReactor, PcbAssembler):
     * checks power/fuel/output space/ingredients, advances CraftProgressTicks, and emits output (+ slag).
     */
    private void StepProcessor()
    {
        // Processors that emit Slag stall once 6 slag units pile up, incentivizing slag belts or manual clearing.
        if (Kind is MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.ChemicalReactor && SlagCount >= 6)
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

        // Prevent clamping away excess fluid output (pipe backpressure stall).
        for (int i = 0; i < recipe.Outputs.Length; i++)
        {
            RecipeIngredient o = recipe.Outputs[i];
            if (!ItemCatalog.IsFluid(o.Item)) continue;

            if (StoredFluid != ItemId.None && StoredFluid != o.Item && FluidStorageLevel > 0.005f)
            {
                State = MachineState.Blocked;
                StatusNote = "Fluid Output Mismatch";
                return;
            }
            if (FluidStorageLevel >= 0.99f)
            {
                State = MachineState.Blocked;
                StatusNote = "Fluid Output Full";
                return;
            }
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

    /*
     * Checks whether all solid and fluid ingredients (scaled by OverclockInputMultiplier) are present
     * for the active recipe. Outputs a human-readable missing-ingredient status note on failure.
     */
    private bool HasAllIngredients(RecipeDef recipe, out string missing)
    {
        for (int i = 0; i < recipe.Inputs.Length; i++)
        {
            RecipeIngredient ing = recipe.Inputs[i];
            // Bloomery coal is tracked separately in FuelCount rather than _inputBuffers.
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

    /*
     * Deducts all solid and fluid recipe inputs (scaled by overclock) when starting a craft cycle.
     */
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

    /*
     * Returns true if the given recipe requires the specified non-fluid item as an input.
     */
    private static bool RecipeNeedsSolid(RecipeDef recipe, ItemId item)
    {
        for (int i = 0; i < recipe.Inputs.Length; i++)
        {
            if (recipe.Inputs[i].Item == item && !ItemCatalog.IsFluid(item)) return true;
        }
        return false;
    }

    /*
     * Pops one buffered item from a PortalGate's input buffers for instant teleportation to its partner gate.
     */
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
