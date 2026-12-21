using System;

namespace Craftory.Simulation;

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

    FreshWater = 40,
    Brine = 41,
    Steam = 42,
    Chlorine = 43
}

public enum ItemMeshKind : byte
{
    RawOreChunk = 0,
    Ingot = 1,
    Powder = 2,
    PlatePcb = 3,
    Canister = 4
}

public static class ItemCatalog
{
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
        _ => ItemId.None
    };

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
        _ => OreType.None
    };

    public static bool IsFluid(ItemId item) => item >= ItemId.FreshWater;

    public static ItemMeshKind GetMeshKind(ItemId item) => item switch
    {
        >= ItemId.Ilmenite and <= ItemId.Tantalite => ItemMeshKind.RawOreChunk,
        ItemId.TitaniumIngot or ItemId.CopperIngot or ItemId.TinIngot or ItemId.LeadIngot or ItemId.BrassIngot or ItemId.CobaltIngot => ItemMeshKind.Ingot,
        ItemId.SpongeTitanium or ItemId.SodaAsh or ItemId.Slag or ItemId.TantalumPowder or ItemId.SodiumHydroxide => ItemMeshKind.Powder,
        ItemId.SiliconWafer or ItemId.FiberglassBoard or ItemId.ThroughHolePcb or ItemId.SmdPcb => ItemMeshKind.PlatePcb,
        ItemId.MolybdenumLube or ItemId.LiCoCell or >= ItemId.FreshWater => ItemMeshKind.Canister,
        _ => ItemMeshKind.RawOreChunk
    };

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
        ItemId.FreshWater => (0.22f, 0.68f, 0.78f),
        ItemId.Brine => (0.18f, 0.74f, 0.52f),
        ItemId.Steam => (0.84f, 0.88f, 0.90f),
        ItemId.Chlorine => (0.76f, 0.86f, 0.26f),
        _ => (0.8f, 0.8f, 0.8f)
    };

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
        ItemId.FreshWater => "Fresh Water",
        ItemId.Brine => "Brine",
        ItemId.Steam => "Steam",
        ItemId.Chlorine => "Chlorine Gas",
        _ => item.ToString()
    };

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
        _ => ItemId.None
    };
}
