using System;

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
    WaterTower = 13
}

public sealed class FactoryMachine
{
    public const int MaxBuffer = 64;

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
    public ItemId InputItem { get; private set; } = ItemId.None;
    public int InputCount { get; private set; }
    public int FuelCount { get; private set; }
    public int SlagCount { get; private set; }
    public ItemId OutputItem { get; private set; } = ItemId.None;
    public int OutputCount { get; private set; }

    public ItemId FluidInputItem { get; private set; } = ItemId.None;
    public float FluidInputLevel { get; private set; }

    public ItemId StoredFluid { get; private set; } = ItemId.None;
    public float FluidStorageLevel { get; private set; }
    public int ManualPumpTicks { get; private set; }

    public int CraftProgressTicks { get; private set; }
    public int CraftDurationTicks { get; }
    public ItemId ExtractionSource { get; }
    public ItemId FluidOutput { get; }
    public float BoilerPressure { get; private set; }

    public float PowerDrawMw { get; }
    public float PowerGenerationMw { get; }
    public bool IsPowered { get; set; }
    public int LinkedPortalId { get; set; } = -1;

    public float CraftProgressRatio => CraftDurationTicks > 0
        ? Math.Clamp(CraftProgressTicks / (float)CraftDurationTicks, 0.0f, 1.0f)
        : 0.0f;

    public bool IsMiner => Kind is MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner;

    public bool HasChimney => Kind is MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter or MachineKind.SteamTurbine;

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

        if (kind == MachineKind.ManualBloomery)
        {
            FuelCount = 4;
        }
    }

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
            _ => false
        };
    }

    public bool SupplyFluid(ItemId fluid, float amount)
    {
        if (!AcceptsFluidInput(fluid) || amount <= 0.0f) return false;

        if (Kind == MachineKind.WaterTower)
        {
            if (StoredFluid != ItemId.None && StoredFluid != fluid && FluidStorageLevel > 0.01f) return false;
            StoredFluid = fluid;
            FluidStorageLevel = Math.Min(1.0f, FluidStorageLevel + amount * 0.25f);
            return true;
        }

        if (FluidInputItem == ItemId.None || FluidInputLevel <= 0.01f)
        {
            FluidInputItem = fluid;
        }
        if (FluidInputItem != fluid) return false;

        FluidInputLevel = Math.Min(1.0f, FluidInputLevel + amount);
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
        if (item == ItemId.None) return false;

        if (item == ItemId.Coal && (Kind == MachineKind.ManualBloomery || Kind == MachineKind.WaterBoiler) && FuelCount < MaxBuffer)
        {
            FuelCount++;
            return true;
        }

        if (Kind == MachineKind.PortalGate)
        {
            if (InputCount >= MaxBuffer) return false;
            if (InputItem != ItemId.None && InputItem != item && InputCount > 0) return false;
            InputItem = item;
            InputCount++;
            return true;
        }

        if (IsMiner || Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine or MachineKind.PowerPylon or MachineKind.LaserRelay or MachineKind.WaterPump or MachineKind.WaterTower)
        {
            return false;
        }

        if (InputCount >= MaxBuffer) return false;
        if (InputItem != ItemId.None && InputItem != item && InputCount > 0) return false;

        ItemId result = ResolveRecipeOutput(item);
        if (result == ItemId.None) return false;

        InputItem = item;
        InputCount++;
        return true;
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
        StatusNote = "Pump Manually [F] or Pipe Steam";
    }

    private void StepWaterTower()
    {
        if (FluidStorageLevel > 0.01f && StoredFluid != ItemId.None)
        {
            State = MachineState.Working;
            StatusNote = $"Gravity Reservoir ({Math.Round(FluidStorageLevel * 200.0f)}/200 L)";
        }
        else
        {
            State = MachineState.Idle;
            StatusNote = "Empty — Pump Water into PipeIn";
        }
    }

    private void StepBoiler()
    {
        if (FluidInputItem != ItemId.FreshWater || FluidInputLevel < 0.03f)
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

        FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.022f);
        State = MachineState.Working;
        BoilerPressure = Math.Min(1.0f, BoilerPressure + 0.05f);
        StatusNote = "Boiling — Steam Exhaust at Chimney";
        CraftProgressTicks++;
        if (CraftProgressTicks >= CraftDurationTicks * 8)
        {
            CraftProgressTicks = 0;
            FuelCount = Math.Max(0, FuelCount - 1);
        }
    }

    private void StepTurbine()
    {
        if (FluidInputItem == ItemId.Steam && FluidInputLevel >= 0.08f)
        {
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.06f);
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
        if (CraftProgressTicks >= CraftDurationTicks)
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

        if (Kind == MachineKind.ManualBloomery && FuelCount <= 0)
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

        if (OutputCount >= MaxBuffer)
        {
            State = MachineState.Blocked;
            StatusNote = "Output Buffer Full";
            return;
        }

        if (State != MachineState.Working)
        {
            if (InputCount <= 0 || InputItem == ItemId.None)
            {
                State = MachineState.Idle;
                StatusNote = "Waiting for Input Material";
                return;
            }

            ItemId targetOut = ResolveRecipeOutput(InputItem);
            if (targetOut == ItemId.None)
            {
                State = MachineState.Idle;
                StatusNote = "Unsupported Input";
                return;
            }

            if (OutputItem != ItemId.None && OutputItem != targetOut && OutputCount > 0)
            {
                State = MachineState.Blocked;
                StatusNote = "Output Slot Mismatch";
                return;
            }

            InputCount--;
            if (Kind == MachineKind.ManualBloomery) FuelCount = Math.Max(0, FuelCount - 1);
            OutputItem = targetOut;
            CraftProgressTicks = 0;
            State = MachineState.Working;
            StatusNote = $"Processing → {ItemCatalog.GetDisplayName(targetOut)}";
        }

        CraftProgressTicks++;
        if (CraftProgressTicks >= CraftDurationTicks)
        {
            CraftProgressTicks = 0;
            OutputCount++;
            if (Kind == MachineKind.ManualBloomery) SlagCount++;
            State = MachineState.Idle;
        }
    }

    public ItemId ResolveRecipeOutput(ItemId input)
    {
        if (Kind is MachineKind.ManualBloomery or MachineKind.Smelter)
        {
            return ItemCatalog.GetSmeltOutput(input);
        }

        RecipeDef? recipe = RecipeCatalog.FindMatchingSingleInput(Kind, input);
        if (recipe != null && recipe.Outputs.Length > 0)
        {
            return recipe.Outputs[0].Item;
        }

        return Kind switch
        {
            MachineKind.ChemicalReactor => input switch
            {
                ItemId.SpongeTitanium => ItemId.TitaniumIngot,
                ItemId.Halite => ItemId.Chlorine,
                _ => ItemId.None
            },
            MachineKind.PcbAssembler => input switch
            {
                ItemId.SiliconWafer => ItemId.ThroughHolePcb,
                ItemId.ThroughHolePcb => ItemId.SmdPcb,
                ItemId.SodaAsh => ItemId.FiberglassBoard,
                _ => ItemId.None
            },
            _ => ItemId.None
        };
    }

    public ItemId TryConsumePortalInput()
    {
        if (InputCount <= 0 || InputItem == ItemId.None) return ItemId.None;
        InputCount--;
        ItemId item = InputItem;
        if (InputCount == 0) InputItem = ItemId.None;
        return item;
    }
}
