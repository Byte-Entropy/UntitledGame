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
    PortalGate = 11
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
    public ItemId InputItem { get; private set; } = ItemId.None;
    public int InputCount { get; private set; }
    public int FuelCount { get; private set; }
    public int SlagCount { get; private set; }
    public ItemId OutputItem { get; private set; } = ItemId.None;
    public int OutputCount { get; private set; }

    public ItemId FluidInputItem { get; private set; } = ItemId.None;
    public float FluidInputLevel { get; private set; }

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

        if (kind == MachineKind.ManualBloomery || kind == MachineKind.WaterBoiler)
        {
            FuelCount = 6;
        }
    }

    public void SupplyFluid(ItemId fluid, float amount)
    {
        if (fluid == ItemId.None || amount <= 0.0f) return;
        if (FluidInputItem == ItemId.None || FluidInputLevel <= 0.01f)
        {
            FluidInputItem = fluid;
        }
        if (FluidInputItem == fluid)
        {
            FluidInputLevel = Math.Min(1.0f, FluidInputLevel + amount);
        }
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

        if (IsMiner || Kind is MachineKind.WaterBoiler or MachineKind.SteamTurbine or MachineKind.PowerPylon or MachineKind.LaserRelay)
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
            case MachineKind.WaterBoiler:
                StepBoiler();
                return;
            case MachineKind.SteamTurbine:
                StepTurbine();
                return;
            case MachineKind.PowerPylon:
            case MachineKind.LaserRelay:
                State = IsPowered ? MachineState.Working : MachineState.Idle;
                return;
            case MachineKind.PortalGate:
                State = IsPowered ? MachineState.Working : MachineState.Starved;
                return;
        }

        if (IsMiner)
        {
            StepMiner();
            return;
        }

        StepProcessor();
    }

    private void StepBoiler()
    {
        if (FluidOutput == ItemId.None)
        {
            State = MachineState.Starved;
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.04f);
            return;
        }

        if (FuelCount <= 0)
        {
            State = MachineState.Starved;
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.03f);
            return;
        }

        State = MachineState.Working;
        BoilerPressure = Math.Min(1.0f, BoilerPressure + 0.05f);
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
        }
        else
        {
            BoilerPressure = Math.Max(0.0f, BoilerPressure - 0.05f);
            State = MachineState.Starved;
        }
    }

    private void StepMiner()
    {
        if (ExtractionSource == ItemId.None)
        {
            State = MachineState.Idle;
            return;
        }

        if (Kind == MachineKind.SteamMiner)
        {
            if (FluidInputItem != ItemId.Steam || FluidInputLevel < 0.05f)
            {
                State = MachineState.Starved;
                return;
            }
            FluidInputLevel = Math.Max(0.0f, FluidInputLevel - 0.035f);
        }
        else if (PowerDrawMw > 0.0f && !IsPowered)
        {
            State = MachineState.Starved;
            return;
        }

        if (OutputCount >= MaxBuffer)
        {
            State = MachineState.Blocked;
            return;
        }

        State = MachineState.Working;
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
            return;
        }

        if (Kind == MachineKind.ManualBloomery && FuelCount <= 0)
        {
            State = MachineState.Starved;
            return;
        }

        if (PowerDrawMw > 0.0f && !IsPowered)
        {
            State = MachineState.Starved;
            return;
        }

        if (OutputCount >= MaxBuffer)
        {
            State = MachineState.Blocked;
            return;
        }

        if (State != MachineState.Working)
        {
            if (InputCount <= 0 || InputItem == ItemId.None)
            {
                State = MachineState.Idle;
                return;
            }

            ItemId targetOut = ResolveRecipeOutput(InputItem);
            if (targetOut == ItemId.None)
            {
                State = MachineState.Idle;
                return;
            }

            if (OutputItem != ItemId.None && OutputItem != targetOut && OutputCount > 0)
            {
                State = MachineState.Blocked;
                return;
            }

            InputCount--;
            if (Kind == MachineKind.ManualBloomery) FuelCount = Math.Max(0, FuelCount - 1);
            OutputItem = targetOut;
            CraftProgressTicks = 0;
            State = MachineState.Working;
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
