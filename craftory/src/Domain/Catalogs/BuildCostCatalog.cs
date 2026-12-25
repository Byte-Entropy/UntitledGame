using System;
using System.Collections.Generic;
using System.Text;

namespace Craftory.Simulation;

/*
 * Static lookup table defining material costs required to construct each structure type.
 * Queried by placement validation, player inventory deduction, and build HUD tooltips.
 */
public static class BuildCostCatalog
{
    /*
     * Returns the array of item ingredients needed to place one instance of the given structure.
     * Returns an empty array for structures with no build cost.
     */
    public static RecipeIngredient[] GetCost(StructureType type) => type switch
    {
        StructureType.Floor => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.Wall => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.Roof => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.Stairs => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.Belt => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.FluidPipe => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.SupportPole => new[] { new RecipeIngredient(ItemId.Ilmenite, 1) },
        StructureType.Splitter => new[] { new RecipeIngredient(ItemId.Ilmenite, 2) },
        StructureType.Merger => new[] { new RecipeIngredient(ItemId.Ilmenite, 2) },
        StructureType.PipeJunction => new[] { new RecipeIngredient(ItemId.Ilmenite, 2) },
        StructureType.PipeValve => new[] { new RecipeIngredient(ItemId.Ilmenite, 2), new RecipeIngredient(ItemId.MolybdenumLube, 1) },

        StructureType.ManualBloomery => new[] { new RecipeIngredient(ItemId.Ilmenite, 4), new RecipeIngredient(ItemId.Coal, 2) },
        StructureType.WaterPump => new[] { new RecipeIngredient(ItemId.Ilmenite, 4) },
        StructureType.WaterTower => new[] { new RecipeIngredient(ItemId.Ilmenite, 6) },
        StructureType.StorageDepot => new[] { new RecipeIngredient(ItemId.Ilmenite, 4) },
        StructureType.SlagSink => new[] { new RecipeIngredient(ItemId.Ilmenite, 4) },
        StructureType.WaterBoiler => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 4), new RecipeIngredient(ItemId.Coal, 2) },
        StructureType.SteamMiner => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 4), new RecipeIngredient(ItemId.Coal, 2) },

        StructureType.SteamTurbine => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 6), new RecipeIngredient(ItemId.CopperIngot, 4), new RecipeIngredient(ItemId.MolybdenumLube, 2) },
        StructureType.PowerPylon => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 2), new RecipeIngredient(ItemId.CopperIngot, 2) },
        StructureType.Smelter => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 6), new RecipeIngredient(ItemId.BrassIngot, 4) },
        StructureType.ElectricMiner => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 6), new RecipeIngredient(ItemId.CopperIngot, 4), new RecipeIngredient(ItemId.MolybdenumLube, 1) },
        StructureType.PcbAssembler => new[] { new RecipeIngredient(ItemId.BrassIngot, 6), new RecipeIngredient(ItemId.CopperIngot, 4), new RecipeIngredient(ItemId.SiliconWafer, 2) },

        StructureType.ChemicalReactor => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 8), new RecipeIngredient(ItemId.BrassIngot, 6), new RecipeIngredient(ItemId.ThroughHolePcb, 4), new RecipeIngredient(ItemId.SodaAsh, 2) },
        StructureType.ConcreteMixer => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 6), new RecipeIngredient(ItemId.BrassIngot, 4), new RecipeIngredient(ItemId.MolybdenumLube, 2), new RecipeIngredient(ItemId.SodaAsh, 2) },
        StructureType.Pumpjack => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 8), new RecipeIngredient(ItemId.CopperIngot, 6), new RecipeIngredient(ItemId.MolybdenumLube, 2), new RecipeIngredient(ItemId.ThroughHolePcb, 2) },
        StructureType.CrackingTower => new[] { new RecipeIngredient(ItemId.TitaniumIngot, 8), new RecipeIngredient(ItemId.BrassIngot, 6), new RecipeIngredient(ItemId.ThroughHolePcb, 4), new RecipeIngredient(ItemId.SodaAsh, 4) },
        StructureType.FlareStack => new[] { new RecipeIngredient(ItemId.SpongeTitanium, 4), new RecipeIngredient(ItemId.CopperIngot, 2) },

        StructureType.LaserOpticMiner => new[] { new RecipeIngredient(ItemId.TitaniumIngot, 8), new RecipeIngredient(ItemId.ThroughHolePcb, 4), new RecipeIngredient(ItemId.MolybdenumLube, 2) },
        StructureType.LaserRelay => new[] { new RecipeIngredient(ItemId.TitaniumIngot, 4), new RecipeIngredient(ItemId.SiliconWafer, 2) },

        StructureType.PortalGate => new[] { new RecipeIngredient(ItemId.TitaniumIngot, 12), new RecipeIngredient(ItemId.SmdPcb, 6), new RecipeIngredient(ItemId.LiCoCell, 4) },
        _ => Array.Empty<RecipeIngredient>()
    };

    /*
     * Formats a structure's build cost as a human-readable string (e.g. "4x ILMENITE + 2x COAL").
     * When haveLookup is provided, prefixes each ingredient with "have/need" counts for HUD display.
     */
    public static string FormatCost(StructureType type, Func<ItemId, int>? haveLookup = null)
    {
        RecipeIngredient[] cost = GetCost(type);
        if (cost.Length == 0) return "FREE";
        var sb = new StringBuilder();
        for (int i = 0; i < cost.Length; i++)
        {
            if (i > 0) sb.Append(" + ");
            string name = ItemCatalog.GetDisplayName(cost[i].Item).ToUpperInvariant();
            if (haveLookup != null)
            {
                int have = haveLookup(cost[i].Item);
                sb.Append($"{have}/{cost[i].Count} {name}");
            }
            else
            {
                sb.Append($"{cost[i].Count}x {name}");
            }
        }
        return sb.ToString();
    }
}
