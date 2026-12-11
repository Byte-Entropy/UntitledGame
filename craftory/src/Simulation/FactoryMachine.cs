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
    PcbAssembler = 7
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

    public int CraftProgressTicks { get; private set; }
    public int CraftDurationTicks { get; }
    public ItemId ExtractionSource { get; }
    public ItemId FluidOutput { get; }
    public float BoilerPressure { get; private set; }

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
            _ => 20
        };

        if (kind == MachineKind.ManualBloomery || kind == MachineKind.WaterBoiler)
        {
            FuelCount = 6;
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

        if (IsMiner || Kind == MachineKind.WaterBoiler) return false;

        if (InputCount >= MaxBuffer) return false;
        if (InputItem != ItemId.None && InputItem != item && InputCount > 0) return false;

        ItemId result = ResolveRecipeOutput(item);
        if (result == ItemId.None) return false;

        InputItem = item;
        InputCount++;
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
        if (Kind == MachineKind.WaterBoiler)
        {
            StepBoiler();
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

    private void StepMiner()
    {
        if (ExtractionSource == ItemId.None)
        {
            State = MachineState.Idle;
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
            State = InputCount > 0 ? MachineState.Idle : MachineState.Idle;
        }
    }

    private ItemId ResolveRecipeOutput(ItemId input) => Kind switch
    {
        MachineKind.ManualBloomery or MachineKind.Smelter => ItemCatalog.GetSmeltOutput(input),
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
