using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Immutable item-and-quantity pair used in crafting recipe inputs, outputs, and build costs.
 */
public readonly struct RecipeIngredient
{
    public readonly ItemId Item;
    public readonly int Count;

    /*
     * Creates a recipe ingredient requiring count units of the specified item.
     */
    public RecipeIngredient(ItemId item, int count = 1)
    {
        Item = item;
        Count = count;
    }
}

/*
 * Static definition of a machine processing recipe (inputs, outputs, duration in 20 TPS ticks, and MW).
 * Note: negative PowerMw indicates power generation (e.g. SteamTurbine).
 */
public sealed class RecipeDef
{
    public string Id { get; }
    public string Title { get; }
    public int Era { get; }
    public MachineKind Machine { get; }
    public RecipeIngredient[] Inputs { get; }
    public RecipeIngredient[] Outputs { get; }
    public int DurationTicks { get; }
    public float PowerMw { get; }

    /*
     * Constructs a recipe definition bound to a MachineKind, tech era, duration, and power draw/output.
     */
    public RecipeDef(
        string id,
        string title,
        int era,
        MachineKind machine,
        RecipeIngredient[] inputs,
        RecipeIngredient[] outputs,
        int durationTicks,
        float powerMw = 0.0f)
    {
        Id = id;
        Title = title;
        Era = era;
        Machine = machine;
        Inputs = inputs;
        Outputs = outputs;
        DurationTicks = durationTicks;
        PowerMw = powerMw;
    }
}

/*
 * Master registry of all Era 0–4 factory recipes queried by FactoryMachine and recipe UI selectors.
 */
public static class RecipeCatalog
{
    public static readonly IReadOnlyList<RecipeDef> All = new[]
    {
        new RecipeDef(
            "water_pump", "Water Extraction (Manual / Steam)", 0, MachineKind.WaterPump,
            new[] { new RecipeIngredient(ItemId.Steam, 1) },
            new[] { new RecipeIngredient(ItemId.FreshWater, 1) },
            16, 0.0f),

        new RecipeDef(
            "water_tower", "Elevated Water Storage", 0, MachineKind.WaterTower,
            new[] { new RecipeIngredient(ItemId.FreshWater, 1) },
            new[] { new RecipeIngredient(ItemId.FreshWater, 1) },
            10, 0.0f),

        new RecipeDef(
            "steam_boil", "Pressurized Steam (Chimney)", 0, MachineKind.WaterBoiler,
            new[] { new RecipeIngredient(ItemId.FreshWater, 1), new RecipeIngredient(ItemId.Coal, 1) },
            new[] { new RecipeIngredient(ItemId.Steam, 1) },
            20, 0.0f),

        new RecipeDef(
            "steam_mine", "Steam Ore Extraction", 0, MachineKind.SteamMiner,
            new[] { new RecipeIngredient(ItemId.Steam, 1) },
            new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
            24, 0.0f),

        new RecipeDef(
            "bloom_sponge_ti", "Impure Titanium Sponge", 0, MachineKind.ManualBloomery,
            new[] { new RecipeIngredient(ItemId.Ilmenite, 2), new RecipeIngredient(ItemId.Coal, 1) },
            new[] { new RecipeIngredient(ItemId.SpongeTitanium, 1), new RecipeIngredient(ItemId.Slag, 1) },
            40, 0.0f),

        new RecipeDef(
            "bloom_silicon_wafer", "Crude Silicon Wafer", 0, MachineKind.ManualBloomery,
            new[] { new RecipeIngredient(ItemId.Silicon, 2), new RecipeIngredient(ItemId.Coal, 1) },
            new[] { new RecipeIngredient(ItemId.SiliconWafer, 1), new RecipeIngredient(ItemId.Slag, 1) },
            44, 0.0f),

        new RecipeDef(
            "turbine_power", "Steam Turbine Generation", 1, MachineKind.SteamTurbine,
            new[] { new RecipeIngredient(ItemId.Steam, 1) },
            System.Array.Empty<RecipeIngredient>(),
            20, -40.0f),

        new RecipeDef(
            "smelt_copper", "Copper Smelting", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Copper, 1) },
            new[] { new RecipeIngredient(ItemId.CopperIngot, 1), new RecipeIngredient(ItemId.Slag, 1) },
            20, 4.0f),

        new RecipeDef(
            "smelt_brass", "Brass Alloying", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Sphalerite, 1), new RecipeIngredient(ItemId.Copper, 1) },
            new[] { new RecipeIngredient(ItemId.BrassIngot, 2), new RecipeIngredient(ItemId.Slag, 1) },
            26, 5.0f),

        new RecipeDef(
            "smelt_lead", "Lead Smelting", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Galena, 1) },
            new[] { new RecipeIngredient(ItemId.LeadIngot, 1), new RecipeIngredient(ItemId.Slag, 1) },
            22, 4.0f),

        new RecipeDef(
            "smelt_wafer", "Silicon Wafer", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Silicon, 1), new RecipeIngredient(ItemId.Coal, 1) },
            new[] { new RecipeIngredient(ItemId.SiliconWafer, 1), new RecipeIngredient(ItemId.Slag, 1) },
            28, 6.0f),

        new RecipeDef(
            "smelt_molube", "Molybdenum Lubricant", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Molybdenite, 1) },
            new[] { new RecipeIngredient(ItemId.MolybdenumLube, 1), new RecipeIngredient(ItemId.Slag, 1) },
            24, 5.0f),

        new RecipeDef(
            "smelt_trona", "Trona Calcination (Soda Ash)", 1, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Trona, 1) },
            new[] { new RecipeIngredient(ItemId.SodaAsh, 1), new RecipeIngredient(ItemId.Slag, 1) },
            22, 4.0f),

        new RecipeDef(
            "pcb_through_hole", "Through-Hole PCB", 1, MachineKind.PcbAssembler,
            new[] { new RecipeIngredient(ItemId.CopperIngot, 2), new RecipeIngredient(ItemId.LeadIngot, 1), new RecipeIngredient(ItemId.SiliconWafer, 1) },
            new[] { new RecipeIngredient(ItemId.ThroughHolePcb, 1) },
            36, 10.0f),

        new RecipeDef(
            "chem_brine_elec", "Chlor-Alkali Electrolysis", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Brine, 1) },
            new[] { new RecipeIngredient(ItemId.Chlorine, 1), new RecipeIngredient(ItemId.SodiumHydroxide, 1) },
            30, 14.0f),

        new RecipeDef(
            "chem_kroll_ti", "Kroll Pure Titanium", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Ilmenite, 2), new RecipeIngredient(ItemId.Chlorine, 1), new RecipeIngredient(ItemId.Coal, 1) },
            new[] { new RecipeIngredient(ItemId.TitaniumIngot, 2), new RecipeIngredient(ItemId.Slag, 2) },
            36, 18.0f),

        new RecipeDef(
            "chem_fiberglass", "Fiberglass Substrate", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Silicon, 2), new RecipeIngredient(ItemId.Trona, 1) },
            new[] { new RecipeIngredient(ItemId.FiberglassBoard, 2) },
            30, 12.0f),

        new RecipeDef(
            "chem_fiberglass_soda", "Fiberglass Substrate (Soda Ash)", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Silicon, 2), new RecipeIngredient(ItemId.SodaAsh, 1) },
            new[] { new RecipeIngredient(ItemId.FiberglassBoard, 3) },
            28, 11.0f),

        new RecipeDef(
            "chem_slag_wash", "Slag Water Wash", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.FreshWater, 1) },
            new[] { new RecipeIngredient(ItemId.Silicon, 1), new RecipeIngredient(ItemId.Wastewater, 1) },
            28, 10.0f),

        new RecipeDef(
            "chem_slag_leach_copper", "Slag Caustic Leach (Copper)", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.SodiumHydroxide, 1) },
            new[] { new RecipeIngredient(ItemId.Copper, 1) },
            34, 14.0f),

        new RecipeDef(
            "chem_slag_leach_galena", "Slag Caustic Leach (Galena)", 2, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.SodiumHydroxide, 1) },
            new[] { new RecipeIngredient(ItemId.Galena, 1) },
            34, 14.0f),

        // Moved to ConcreteMixer in M2 (IDs preserved for save compatibility).
        new RecipeDef(
            "chem_concrete", "Concrete Mixing", 2, MachineKind.ConcreteMixer,
            new[] { new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.Silicon, 1), new RecipeIngredient(ItemId.FreshWater, 1) },
            new[] { new RecipeIngredient(ItemId.Concrete, 2) },
            26, 8.0f),

        new RecipeDef(
            "chem_concrete_coke", "Concrete Mixing (Pet-Coke)", 2, MachineKind.ConcreteMixer,
            new[] { new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.PetroleumCoke, 1), new RecipeIngredient(ItemId.FreshWater, 1) },
            new[] { new RecipeIngredient(ItemId.Concrete, 3) },
            26, 8.0f),

        new RecipeDef(
            "chem_asphalt", "Asphalt Blending", 2, MachineKind.ConcreteMixer,
            new[] { new RecipeIngredient(ItemId.HeavyOil, 1), new RecipeIngredient(ItemId.Slag, 2), new RecipeIngredient(ItemId.Silicon, 1) },
            new[] { new RecipeIngredient(ItemId.Asphalt, 2) },
            30, 10.0f),

        // TODO(M3+): Add Steam boost input and simultaneous multi-fluid output once dual FluidInput / multi-PipeOut buffers exist.
        new RecipeDef(
            "crack_heavy_oil", "Cracking (Heavy Oil)", 2, MachineKind.CrackingTower,
            new[] { new RecipeIngredient(ItemId.CrudeOil, 1) },
            new[] { new RecipeIngredient(ItemId.HeavyOil, 1), new RecipeIngredient(ItemId.PetroleumCoke, 1) },
            28, 20.0f),

        new RecipeDef(
            "crack_fuel", "Cracking (Refined Fuel)", 2, MachineKind.CrackingTower,
            new[] { new RecipeIngredient(ItemId.CrudeOil, 1) },
            new[] { new RecipeIngredient(ItemId.Fuel, 1), new RecipeIngredient(ItemId.PetroleumCoke, 1) },
            30, 20.0f),

        new RecipeDef(
            "crack_natural_gas", "Cracking (Natural Gas)", 2, MachineKind.CrackingTower,
            new[] { new RecipeIngredient(ItemId.CrudeOil, 1) },
            new[] { new RecipeIngredient(ItemId.NaturalGas, 1) },
            24, 18.0f),

        new RecipeDef(
            "smelt_tin", "Tin Smelting (RoHS)", 3, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Cassiterite, 1) },
            new[] { new RecipeIngredient(ItemId.TinIngot, 1), new RecipeIngredient(ItemId.Slag, 1) },
            22, 5.0f),

        new RecipeDef(
            "smelt_cobalt", "Cobalt Refining", 3, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Cobalt, 1) },
            new[] { new RecipeIngredient(ItemId.CobaltIngot, 1), new RecipeIngredient(ItemId.Slag, 1) },
            26, 8.0f),

        new RecipeDef(
            "smelt_tantalum", "Tantalum Refining", 3, MachineKind.Smelter,
            new[] { new RecipeIngredient(ItemId.Tantalite, 1) },
            new[] { new RecipeIngredient(ItemId.TantalumPowder, 1), new RecipeIngredient(ItemId.Slag, 1) },
            28, 8.0f),

        new RecipeDef(
            "chem_lico_cell", "Li-Co Power Cell", 3, MachineKind.ChemicalReactor,
            new[] { new RecipeIngredient(ItemId.Lithium, 1), new RecipeIngredient(ItemId.CobaltIngot, 1), new RecipeIngredient(ItemId.CopperIngot, 1) },
            new[] { new RecipeIngredient(ItemId.LiCoCell, 1) },
            40, 22.0f),

        new RecipeDef(
            "pcb_smd", "Acid-Etched SMD PCB", 3, MachineKind.PcbAssembler,
            new[]
            {
                new RecipeIngredient(ItemId.FiberglassBoard, 1),
                new RecipeIngredient(ItemId.TinIngot, 1),
                new RecipeIngredient(ItemId.TantalumPowder, 1),
                new RecipeIngredient(ItemId.Chlorine, 1)
            },
            new[] { new RecipeIngredient(ItemId.SmdPcb, 1) },
            44, 24.0f),

        new RecipeDef(
            "portal_transfer", "Spatial Portal Transfer", 4, MachineKind.PortalGate,
            new[] { new RecipeIngredient(ItemId.SmdPcb, 1) },
            new[] { new RecipeIngredient(ItemId.SmdPcb, 1) },
            4, 50.0f)
    };

    /*
     * Returns a new list containing every RecipeDef executable by the specified MachineKind.
     */
    public static List<RecipeDef> GetForMachine(MachineKind kind)
    {
        var list = new List<RecipeDef>();
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i].Machine == kind) list.Add(All[i]);
        }
        return list;
    }

    /*
     * Finds the first recipe for the given MachineKind that accepts the specified item as an input.
     * Used for auto-selecting a recipe when an item is fed into an unconfigured machine.
     */
    public static RecipeDef? FindMatchingSingleInput(MachineKind kind, ItemId item)
    {
        for (int i = 0; i < All.Count; i++)
        {
            RecipeDef r = All[i];
            if (r.Machine != kind) continue;
            for (int k = 0; k < r.Inputs.Length; k++)
            {
                if (r.Inputs[k].Item == item) return r;
            }
        }
        return null;
    }
}
