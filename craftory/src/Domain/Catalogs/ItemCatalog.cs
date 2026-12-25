using System;

namespace Craftory.Simulation;

/*
 * Master catalog of all solid items, fluids, and consumables in Craftory.
 * Note: FreshWater..Chlorine (40..43) are fluids; WildBerry & RawMeat (50..51) are edible solids.
 */
public enum ItemId : byte
{
    None = 0,
    Ilmenite = 1,
    Silicon = 2,
    Coal = 3,
    Copper = 4,
    Sphalerite = 5,
    Galena = 6,
    Molybdenite = 7,
    Halite = 8,
    Lithium = 9,
    Trona = 10,
    Cobalt = 11,
    Cassiterite = 12,
    Tantalite = 13,

    SpongeTitanium = 20,
    TitaniumIngot = 21,
    CopperIngot = 22,
    TinIngot = 23,
    LeadIngot = 24,
    BrassIngot = 25,
    CobaltIngot = 26,
    SiliconWafer = 27,
    SodaAsh = 28,
    FiberglassBoard = 29,
    ThroughHolePcb = 30,
    SmdPcb = 31,
    Slag = 32,
    MolybdenumLube = 33,
    TantalumPowder = 34,
    LiCoCell = 35,
    SodiumHydroxide = 36,
    Wood = 38,
    Charcoal = 39,

    FreshWater = 40,
    Brine = 41,
    Steam = 42,
    Chlorine = 43,
    CrudeOil = 44,
    HeavyOil = 45,
    Fuel = 46,
    NaturalGas = 47,
    Wastewater = 48,

    WildBerry = 50,
    RawMeat = 51,
    CactusFruit = 52,
    CookedMeat = 53,

    PetroleumCoke = 60,
    Polymer = 61,
    SyntheticRubber = 62,
    Concrete = 63,
    Asphalt = 64,
    FluidCanister = 65,

    EngineI2 = 70,
    EngineI3 = 71,
    EngineI4 = 72,
    EngineV6 = 73,
    EngineV8 = 74
}

/*
 * Coarse 3D silhouette category used to pick instanced meshes for belt items and world drops.
 */
public enum ItemMeshKind : byte
{
    RawOreChunk = 0,
    Ingot = 1,
    Powder = 2,
    PlatePcb = 3,
    Canister = 4
}

/*
 * Metadata lookup for ItemId: display names, RGB tint colors, 3D silhouette kind,
 * fluid classification, and consumable heal values.
 */
public static class ItemCatalog
{
    /*
     * Converts a terrain OreType into its corresponding raw solid ItemId (or ItemId.None).
     */
    public static ItemId FromOre(OreType ore) => ore switch
    {
        OreType.Ilmenite => ItemId.Ilmenite,
        OreType.Silicon => ItemId.Silicon,
        OreType.Coal => ItemId.Coal,
        OreType.Copper => ItemId.Copper,
        OreType.Sphalerite => ItemId.Sphalerite,
        OreType.Galena => ItemId.Galena,
        OreType.Molybdenite => ItemId.Molybdenite,
        OreType.Halite => ItemId.Halite,
        OreType.Lithium => ItemId.Lithium,
        OreType.Trona => ItemId.Trona,
        OreType.Cobalt => ItemId.Cobalt,
        OreType.Cassiterite => ItemId.Cassiterite,
        OreType.Tantalite => ItemId.Tantalite,
        OreType.CrudeOil => ItemId.CrudeOil,
        _ => ItemId.None
    };

    /*
     * Converts a raw ore ItemId back to its terrain OreType (or OreType.None for non-ore items).
     */
    public static OreType ToOre(ItemId item) => item switch
    {
        ItemId.Ilmenite => OreType.Ilmenite,
        ItemId.Silicon => OreType.Silicon,
        ItemId.Coal => OreType.Coal,
        ItemId.Copper => OreType.Copper,
        ItemId.Sphalerite => OreType.Sphalerite,
        ItemId.Galena => OreType.Galena,
        ItemId.Molybdenite => OreType.Molybdenite,
        ItemId.Halite => OreType.Halite,
        ItemId.Lithium => OreType.Lithium,
        ItemId.Trona => OreType.Trona,
        ItemId.Cobalt => OreType.Cobalt,
        ItemId.Cassiterite => OreType.Cassiterite,
        ItemId.Tantalite => OreType.Tantalite,
        ItemId.CrudeOil => OreType.CrudeOil,
        _ => OreType.None
    };

    /*
     * Returns true if the item is a fluid/gas routed through SplinePipes.
     */
    public static bool IsFluid(ItemId item) => item is
        ItemId.FreshWater or
        ItemId.Brine or
        ItemId.Steam or
        ItemId.Chlorine or
        ItemId.CrudeOil or
        ItemId.HeavyOil or
        ItemId.Fuel or
        ItemId.NaturalGas or
        ItemId.Wastewater;

    /*
     * Returns the HP restored when the player eats this item, or 0 if not edible.
     */
    public static float GetHealAmount(ItemId item) => item switch
    {
        ItemId.WildBerry => 18.0f,
        ItemId.RawMeat => 35.0f,
        ItemId.CactusFruit => 24.0f,
        ItemId.CookedMeat => 55.0f,
        _ => 0.0f
    };

    /*
     * Returns true if the item can be consumed by the player to restore health.
     */
    public static bool IsConsumable(ItemId item) => GetHealAmount(item) > 0.0f;

    /*
     * Maps an ItemId to its 3D silhouette category for belt and drop rendering.
     */
    public static ItemMeshKind GetMeshKind(ItemId item)
    {
        if (IsFluid(item)) return ItemMeshKind.Canister;
        return item switch
        {
            >= ItemId.Ilmenite and <= ItemId.Tantalite => ItemMeshKind.RawOreChunk,
            ItemId.WildBerry or ItemId.RawMeat or ItemId.CactusFruit or ItemId.CookedMeat or ItemId.Wood or ItemId.SyntheticRubber => ItemMeshKind.RawOreChunk,
            ItemId.TitaniumIngot or ItemId.CopperIngot or ItemId.TinIngot or ItemId.LeadIngot or ItemId.BrassIngot or ItemId.CobaltIngot => ItemMeshKind.Ingot,
            ItemId.SpongeTitanium or ItemId.SodaAsh or ItemId.Slag or ItemId.TantalumPowder or ItemId.SodiumHydroxide or ItemId.Charcoal or ItemId.PetroleumCoke => ItemMeshKind.Powder,
            ItemId.SiliconWafer or ItemId.FiberglassBoard or ItemId.ThroughHolePcb or ItemId.SmdPcb or ItemId.Polymer or ItemId.Concrete or ItemId.Asphalt => ItemMeshKind.PlatePcb,
            ItemId.MolybdenumLube or ItemId.LiCoCell or ItemId.FluidCanister or (>= ItemId.EngineI2 and <= ItemId.EngineV8) => ItemMeshKind.Canister,
            _ => ItemMeshKind.RawOreChunk
        };
    }

    /*
     * Returns the linear-ish RGB tint color tuple (0..1) used to shade this item's mesh and UI icon.
     */
    public static (float r, float g, float b) GetColorRgb(ItemId item) => item switch
    {
        ItemId.Ilmenite => (0.52f, 0.56f, 0.62f),
        ItemId.Silicon => (0.86f, 0.85f, 0.80f),
        ItemId.Coal => (0.14f, 0.14f, 0.16f),
        ItemId.Copper => (0.30f, 0.58f, 0.45f),
        ItemId.Sphalerite => (0.68f, 0.48f, 0.22f),
        ItemId.Galena => (0.48f, 0.54f, 0.62f),
        ItemId.Molybdenite => (0.34f, 0.38f, 0.46f),
        ItemId.Halite => (0.92f, 0.87f, 0.85f),
        ItemId.Lithium => (0.56f, 0.80f, 0.78f),
        ItemId.Trona => (0.86f, 0.81f, 0.62f),
        ItemId.Cobalt => (0.20f, 0.36f, 0.78f),
        ItemId.Cassiterite => (0.50f, 0.36f, 0.24f),
        ItemId.Tantalite => (0.26f, 0.18f, 0.34f),
        ItemId.SpongeTitanium => (0.64f, 0.67f, 0.70f),
        ItemId.TitaniumIngot => (0.76f, 0.80f, 0.84f),
        ItemId.CopperIngot => (0.82f, 0.46f, 0.24f),
        ItemId.TinIngot => (0.78f, 0.80f, 0.78f),
        ItemId.LeadIngot => (0.42f, 0.46f, 0.52f),
        ItemId.BrassIngot => (0.82f, 0.68f, 0.28f),
        ItemId.CobaltIngot => (0.28f, 0.46f, 0.86f),
        ItemId.SiliconWafer => (0.26f, 0.30f, 0.40f),
        ItemId.SodaAsh => (0.90f, 0.88f, 0.76f),
        ItemId.FiberglassBoard => (0.76f, 0.72f, 0.52f),
        ItemId.ThroughHolePcb => (0.20f, 0.52f, 0.26f),
        ItemId.SmdPcb => (0.14f, 0.44f, 0.32f),
        ItemId.Slag => (0.24f, 0.22f, 0.20f),
        ItemId.MolybdenumLube => (0.36f, 0.42f, 0.56f),
        ItemId.TantalumPowder => (0.44f, 0.30f, 0.58f),
        ItemId.LiCoCell => (0.24f, 0.72f, 0.92f),
        ItemId.SodiumHydroxide => (0.94f, 0.92f, 0.86f),
        ItemId.Wood => (0.48f, 0.32f, 0.18f),
        ItemId.Charcoal => (0.18f, 0.16f, 0.15f),
        ItemId.FreshWater => (0.22f, 0.68f, 0.78f),
        ItemId.Brine => (0.18f, 0.74f, 0.52f),
        ItemId.Steam => (0.84f, 0.88f, 0.90f),
        ItemId.Chlorine => (0.76f, 0.86f, 0.26f),
        ItemId.CrudeOil => (0.12f, 0.10f, 0.08f),
        ItemId.HeavyOil => (0.22f, 0.14f, 0.08f),
        ItemId.Fuel => (0.92f, 0.58f, 0.16f),
        ItemId.NaturalGas => (0.78f, 0.92f, 0.96f),
        ItemId.Wastewater => (0.34f, 0.42f, 0.24f),
        ItemId.WildBerry => (0.78f, 0.16f, 0.34f),
        ItemId.RawMeat => (0.76f, 0.28f, 0.24f),
        ItemId.CactusFruit => (0.92f, 0.28f, 0.48f),
        ItemId.CookedMeat => (0.58f, 0.26f, 0.16f),
        ItemId.PetroleumCoke => (0.16f, 0.16f, 0.18f),
        ItemId.Polymer => (0.84f, 0.86f, 0.90f),
        ItemId.SyntheticRubber => (0.22f, 0.22f, 0.25f),
        ItemId.Concrete => (0.64f, 0.64f, 0.62f),
        ItemId.Asphalt => (0.20f, 0.20f, 0.22f),
        ItemId.FluidCanister => (0.58f, 0.66f, 0.70f),
        ItemId.EngineI2 => (0.62f, 0.68f, 0.72f),
        ItemId.EngineI3 => (0.56f, 0.66f, 0.74f),
        ItemId.EngineI4 => (0.50f, 0.64f, 0.78f),
        ItemId.EngineV6 => (0.68f, 0.54f, 0.34f),
        ItemId.EngineV8 => (0.82f, 0.42f, 0.24f),
        _ => (0.8f, 0.8f, 0.8f)
    };

    /*
     * Returns the human-readable display name for UI panels, tooltips, and build prompts.
     */
    public static string GetDisplayName(ItemId item) => item switch
    {
        ItemId.None => "None",
        ItemId.Ilmenite => "Ilmenite Ore",
        ItemId.Silicon => "Quartz Sand",
        ItemId.Coal => "Coal",
        ItemId.Copper => "Copper Ore",
        ItemId.Sphalerite => "Sphalerite Ore",
        ItemId.Galena => "Galena Ore",
        ItemId.Molybdenite => "Molybdenite",
        ItemId.Halite => "Halite Salt",
        ItemId.Lithium => "Lithium Brine",
        ItemId.Trona => "Trona",
        ItemId.Cobalt => "Cobalt Ore",
        ItemId.Cassiterite => "Cassiterite Ore",
        ItemId.Tantalite => "Tantalite Ore",
        ItemId.SpongeTitanium => "Sponge Titanium",
        ItemId.TitaniumIngot => "Titanium Ingot",
        ItemId.CopperIngot => "Copper Ingot",
        ItemId.TinIngot => "Tin Ingot",
        ItemId.LeadIngot => "Lead Ingot",
        ItemId.BrassIngot => "Brass Ingot",
        ItemId.CobaltIngot => "Cobalt Ingot",
        ItemId.SiliconWafer => "Silicon Wafer",
        ItemId.SodaAsh => "Soda Ash",
        ItemId.FiberglassBoard => "Fiberglass Board",
        ItemId.ThroughHolePcb => "Through-Hole PCB",
        ItemId.SmdPcb => "SMD PCB",
        ItemId.Slag => "Slag",
        ItemId.MolybdenumLube => "Mo-Lube",
        ItemId.TantalumPowder => "Tantalum Powder",
        ItemId.LiCoCell => "Li-Co Cell",
        ItemId.SodiumHydroxide => "NaOH",
        ItemId.Wood => "Wood",
        ItemId.Charcoal => "Charcoal",
        ItemId.FreshWater => "Fresh Water",
        ItemId.Brine => "Brine",
        ItemId.Steam => "Steam",
        ItemId.Chlorine => "Chlorine Gas",
        ItemId.CrudeOil => "Crude Oil",
        ItemId.HeavyOil => "Heavy Oil",
        ItemId.Fuel => "Refined Fuel",
        ItemId.NaturalGas => "Natural Gas",
        ItemId.Wastewater => "Wastewater",
        ItemId.WildBerry => "Wild Berry",
        ItemId.RawMeat => "Raw Meat",
        ItemId.CactusFruit => "Cactus Fruit",
        ItemId.CookedMeat => "Cooked Meat",
        ItemId.PetroleumCoke => "Petroleum Coke",
        ItemId.Polymer => "Polymer",
        ItemId.SyntheticRubber => "Synthetic Rubber",
        ItemId.Concrete => "Concrete",
        ItemId.Asphalt => "Asphalt",
        ItemId.FluidCanister => "Fluid Canister",
        ItemId.EngineI2 => "I2 Engine",
        ItemId.EngineI3 => "I3 Engine",
        ItemId.EngineI4 => "I4 Engine",
        ItemId.EngineV6 => "V6 Engine",
        ItemId.EngineV8 => "V8 Engine",
        _ => item.ToString()
    };

    /*
     * Returns the default single-input smelted product for an ore, or ItemId.None if non-smeltable.
     */
    public static ItemId GetSmeltOutput(ItemId input) => input switch
    {
        ItemId.Ilmenite => ItemId.SpongeTitanium,
        ItemId.Copper => ItemId.CopperIngot,
        ItemId.Cassiterite => ItemId.TinIngot,
        ItemId.Galena => ItemId.LeadIngot,
        ItemId.Sphalerite => ItemId.BrassIngot,
        ItemId.Cobalt => ItemId.CobaltIngot,
        ItemId.Silicon => ItemId.SiliconWafer,
        ItemId.Trona => ItemId.SodaAsh,
        ItemId.Molybdenite => ItemId.MolybdenumLube,
        ItemId.Tantalite => ItemId.TantalumPowder,
        ItemId.Wood => ItemId.Charcoal,
        ItemId.RawMeat => ItemId.CookedMeat,
        _ => ItemId.None
    };
}
