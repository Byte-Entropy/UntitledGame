using System;
using System.Collections.Generic;
using System.Text.Json;
using Craftory.Simulation;

namespace Craftory.Suite;

public static class RegressionTests
{
    private sealed class TestFailureException : Exception
    {
        public TestFailureException(string message) : base(message) { }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new TestFailureException(message);
    }

    private static void AssertNear(float actual, float expected, float tol, string message)
    {
        if (MathF.Abs(actual - expected) > tol)
        {
            throw new TestFailureException($"{message} (expected {expected:F4} +- {tol:F4}, got {actual:F4})");
        }
    }

    public static void RunAll(SuiteLogger log)
    {
        log.Banner("CRAFTORY REGRESSION TEST SUITE");

        var tests = new (string Name, Action Body)[]
        {
            ("Progression_NoSoftlocks_Era0To4", TestProgressionNoSoftlocks),
            ("Progression_CampaignGating_And_SandboxToggle", TestProgressionGating),
            ("BuildCostCatalog_ValidNonFluidCosts", TestBuildCostCatalog),
            ("WaterPump_Manual_Steam_Electric", TestWaterPumpModes),
            ("WaterBoiler_CoalAndWater_ProducesSteam", TestWaterBoiler),
            ("ManualBloomery_DualOutput_And_SlagBlock", TestManualBloomery),
            ("ManualBloomery_Era0_SiliconWafer", TestBloomerySiliconWafer),
            ("MultiInput_Smelter_Reactor_PcbAssembler", TestMultiInputMachines),
            ("StorageDepot_256Cap_And_SingleItemLock", TestStorageDepot),
            ("SlagSink_CrushesItems", TestSlagSink),
            ("PipeValve_OpenClose_And_Throttle", TestPipeValve),
            ("ClockScale_ExponentialOverclockCost_And_Power", TestClockScaleOverclock),
            ("SplineBelt_Transport_Backpressure_Reverse_Clear", TestSplineBelt),
            ("BeltRouter_Splitter_RoundRobin", TestBeltRouterSplitter),
            ("CubicHermiteSpline_Lut_And_Validation", TestCubicHermiteSpline),
            ("SplinePipe_Flow_HeadLift_Flush_Isolation", TestSplinePipe),
            ("PowerNetwork_Turbine_Pylons_LaserLOS", TestPowerNetworkAndLaserLos),
            ("PowerNetwork_WaterPump_Electric6MW", TestPowerNetworkWaterPump),
            ("PortalGate_InstantTransfer_WhenPowered", TestPortalGate),
            ("PlayerFsm_RollIFrames_HurtGrace_DeathReset", TestPlayerFsm),
            ("InfiniteWorldGenerator_Deterministic_And_SpawnBasin", TestWorldGenerator),
            ("SaveData_Json_RoundTrip", TestSaveDataRoundTrip),
            ("Milestone1_ItemCatalog_FluidsAndNewItems", TestMilestone1ItemCatalog),
            ("Milestone1_FluidBackpressureStall", TestMilestone1FluidBackpressureStall),
            ("Milestone1_SmelterAndReactor_SlagStall", TestMilestone1SlagStall),
            ("Milestone1_SlagProcessingAndConstruction", TestMilestone1SlagProcessingAndConstruction),
            ("Milestone2_ConcreteMixer_MovedRecipes", TestMilestone2ConcreteMixer),
            ("Milestone2_Pumpjack_ExtractAndBackpressure", TestMilestone2Pumpjack),
            ("Milestone2_CrackingTower_SingleFluidRecipes", TestMilestone2CrackingTower),
            ("Milestone2_FlareStack_GasRelief", TestMilestone2FlareStack)
        };

        int passed = 0;
        int failed = 0;

        foreach (var (name, body) in tests)
        {
            try
            {
                body();
                passed++;
                log.Pass("TEST", name);
            }
            catch (Exception ex)
            {
                failed++;
                log.Error("TEST", $"{name} FAILED: {ex.Message}");
            }
        }

        log.Info("TEST", $"Completed {tests.Length} regression tests: {passed} passed, {failed} failed.");
    }

    private static void TestMilestone1ItemCatalog()
    {
        ItemId[] fluids =
        {
            ItemId.FreshWater, ItemId.Brine, ItemId.Steam, ItemId.Chlorine,
            ItemId.CrudeOil, ItemId.HeavyOil, ItemId.Fuel, ItemId.NaturalGas, ItemId.Wastewater
        };
        foreach (ItemId f in fluids)
        {
            Assert(ItemCatalog.IsFluid(f), $"{f} must be classified as fluid.");
            Assert(ItemCatalog.GetMeshKind(f) == ItemMeshKind.Canister, $"{f} must use Canister silhouette.");
        }

        ItemId[] solids =
        {
            ItemId.Wood, ItemId.Charcoal, ItemId.CookedMeat,
            ItemId.PetroleumCoke, ItemId.Polymer, ItemId.SyntheticRubber,
            ItemId.Concrete, ItemId.Asphalt, ItemId.FluidCanister,
            ItemId.EngineI2, ItemId.EngineI3, ItemId.EngineI4, ItemId.EngineV6, ItemId.EngineV8
        };
        foreach (ItemId s in solids)
        {
            Assert(!ItemCatalog.IsFluid(s), $"{s} must not be classified as fluid.");
        }

        Assert(ItemCatalog.IsConsumable(ItemId.CookedMeat) && ItemCatalog.GetHealAmount(ItemId.CookedMeat) > ItemCatalog.GetHealAmount(ItemId.RawMeat),
            "CookedMeat must be consumable and heal more than RawMeat.");
        Assert(ItemCatalog.GetSmeltOutput(ItemId.Wood) == ItemId.Charcoal, "Wood must smelt to Charcoal.");
        Assert(ItemCatalog.GetSmeltOutput(ItemId.RawMeat) == ItemId.CookedMeat, "RawMeat must smelt to CookedMeat.");
    }

    private static void TestMilestone1FluidBackpressureStall()
    {
        var reactor = new FactoryMachine(910, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        reactor.SetRecipe("chem_slag_wash");
        reactor.TryInsertItem(ItemId.Slag);
        reactor.TryInsertItem(ItemId.Slag);
        Assert(reactor.SupplyFluid(ItemId.FreshWater, 1.0f), "Reactor must accept FreshWater.");

        for (int cycle = 0; cycle < 4; cycle++)
        {
            reactor.TryInsertItem(ItemId.Slag);
            reactor.TryInsertItem(ItemId.Slag);
            reactor.SupplyFluid(ItemId.FreshWater, 0.5f);
            for (int t = 0; t < 30; t++) reactor.StepTick();
        }
        Assert(reactor.StoredFluid == ItemId.Wastewater && reactor.FluidStorageLevel >= 0.99f,
            "Reactor should fill Wastewater buffer to >= 0.99.");

        reactor.TryInsertItem(ItemId.Slag);
        reactor.TryInsertItem(ItemId.Slag);
        reactor.SupplyFluid(ItemId.FreshWater, 0.5f);
        reactor.StepTick();
        Assert(reactor.State == MachineState.Blocked && reactor.StatusNote == "Fluid Output Full",
            "Reactor must stall with 'Fluid Output Full' when fluid output buffer is full.");
    }

    private static void TestMilestone1SlagStall()
    {
        var smelter = new FactoryMachine(911, MachineKind.Smelter, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        smelter.SetRecipe("smelt_copper");
        for (int i = 0; i < 7; i++) smelter.TryInsertItem(ItemId.Copper);
        for (int t = 0; t < 200; t++) smelter.StepTick();
        Assert(smelter.SlagCount >= 6, $"Smelter should accumulate 6 slag (got {smelter.SlagCount}).");
        Assert(smelter.State == MachineState.Blocked, "Smelter must stall when SlagCount >= 6.");
        Assert(smelter.TryPullSlag(), "TryPullSlag must succeed on Smelter.");

        var reactor = new FactoryMachine(912, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        reactor.SetRecipe("chem_kroll_ti");
        for (int i = 0; i < 3; i++)
        {
            reactor.TryInsertItem(ItemId.Ilmenite);
            reactor.TryInsertItem(ItemId.Ilmenite);
            reactor.TryInsertItem(ItemId.Coal);
            reactor.SupplyFluid(ItemId.Chlorine, 0.5f);
            for (int t = 0; t < 40; t++) reactor.StepTick();
        }
        Assert(reactor.SlagCount >= 6, $"ChemicalReactor should accumulate 6 slag from Kroll Ti (got {reactor.SlagCount}).");
        reactor.StepTick();
        Assert(reactor.State == MachineState.Blocked, "ChemicalReactor must stall when SlagCount >= 6.");
    }

    private static void TestMilestone1SlagProcessingAndConstruction()
    {
        var wash = new FactoryMachine(913, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        wash.SetRecipe("chem_slag_wash");
        wash.TryInsertItem(ItemId.Slag);
        wash.TryInsertItem(ItemId.Slag);
        Assert(wash.SupplyFluid(ItemId.FreshWater, 0.5f), "Reactor must accept FreshWater for slag wash.");
        for (int t = 0; t < 32; t++) wash.StepTick();
        Assert(wash.OutputItem == ItemId.Silicon && wash.OutputCount >= 1, "Slag wash must output Silicon.");
        Assert(wash.StoredFluid == ItemId.Wastewater && wash.FluidStorageLevel > 0.1f, "Slag wash must output Wastewater.");

        var leach = new FactoryMachine(914, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        leach.SetRecipe("chem_slag_leach_copper");
        leach.TryInsertItem(ItemId.Slag);
        leach.TryInsertItem(ItemId.Slag);
        leach.TryInsertItem(ItemId.SodiumHydroxide);
        for (int t = 0; t < 38; t++) leach.StepTick();
        Assert(leach.OutputItem == ItemId.Copper && leach.OutputCount >= 1, "Caustic leach (Copper) must output Copper.");

        var asphalt = new FactoryMachine(915, MachineKind.ConcreteMixer, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        asphalt.SetRecipe("chem_asphalt");
        asphalt.TryInsertItem(ItemId.Slag);
        asphalt.TryInsertItem(ItemId.Slag);
        asphalt.TryInsertItem(ItemId.Silicon);
        Assert(asphalt.SupplyFluid(ItemId.HeavyOil, 0.5f), "ConcreteMixer must accept HeavyOil for Asphalt.");
        for (int t = 0; t < 34; t++) asphalt.StepTick();
        Assert(asphalt.OutputItem == ItemId.Asphalt && asphalt.OutputCount >= 2, "Asphalt recipe must output 2x Asphalt.");
    }

    private static void TestMilestone2ConcreteMixer()
    {
        var reactor = new FactoryMachine(920, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0);
        Assert(!reactor.AcceptsFluidInput(ItemId.HeavyOil), "ChemicalReactor must no longer accept HeavyOil after M2 move.");

        var mixer = new FactoryMachine(921, MachineKind.ConcreteMixer, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        mixer.SetRecipe("chem_concrete");
        mixer.TryInsertItem(ItemId.Slag);
        mixer.TryInsertItem(ItemId.Slag);
        mixer.TryInsertItem(ItemId.Silicon);
        Assert(mixer.SupplyFluid(ItemId.FreshWater, 0.5f), "ConcreteMixer must accept FreshWater.");
        for (int t = 0; t < 30; t++) mixer.StepTick();
        Assert(mixer.OutputItem == ItemId.Concrete && mixer.OutputCount >= 2, "ConcreteMixer must craft 2x Concrete.");

        var coke = new FactoryMachine(922, MachineKind.ConcreteMixer, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        coke.SetRecipe("chem_concrete_coke");
        coke.TryInsertItem(ItemId.Slag);
        coke.TryInsertItem(ItemId.Slag);
        coke.TryInsertItem(ItemId.PetroleumCoke);
        Assert(coke.SupplyFluid(ItemId.FreshWater, 0.5f), "ConcreteMixer must accept FreshWater for coke recipe.");
        for (int t = 0; t < 30; t++) coke.StepTick();
        Assert(coke.OutputItem == ItemId.Concrete && coke.OutputCount >= 3, "ConcreteMixer pet-coke recipe must craft 3x Concrete.");
    }

    private static void TestMilestone2Pumpjack()
    {
        Assert(ItemCatalog.FromOre(OreType.CrudeOil) == ItemId.CrudeOil, "OreType.CrudeOil must map to ItemId.CrudeOil.");
        Assert(!System.Array.Exists(MineralDeposit.GetBiomeMinerals(TerrainBiome.SaltFlats), o => o == OreType.CrudeOil),
            "CrudeOil must NOT spawn in SaltFlats.");
        Assert(System.Array.Exists(MineralDeposit.GetBiomeMinerals(TerrainBiome.Volcanic), o => o == OreType.CrudeOil),
            "CrudeOil must spawn in Volcanic.");
        var pumpjack = new FactoryMachine(923, MachineKind.Pumpjack, 0, 0, 0, 0, 0, 0, ItemId.CrudeOil, ItemId.CrudeOil);
        pumpjack.StepTick();
        Assert(pumpjack.State == MachineState.Starved, "Unpowered Pumpjack must be Starved.");

        pumpjack.IsPowered = true;
        for (int t = 0; t < 20; t++) pumpjack.StepTick();
        Assert(pumpjack.StoredFluid == ItemId.CrudeOil && pumpjack.FluidStorageLevel >= 0.99f,
            "Powered Pumpjack must fill CrudeOil to >= 0.99.");
        pumpjack.StepTick();
        Assert(pumpjack.State == MachineState.Blocked && pumpjack.StatusNote == "Fluid Output Full",
            "Pumpjack must stall with 'Fluid Output Full' at capacity.");
    }

    private static void TestMilestone2CrackingTower()
    {
        var tower = new FactoryMachine(924, MachineKind.CrackingTower, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        tower.SetRecipe("crack_heavy_oil");
        Assert(tower.SupplyFluid(ItemId.CrudeOil, 0.5f), "CrackingTower must accept CrudeOil.");
        for (int t = 0; t < 32; t++) tower.StepTick();
        Assert(tower.StoredFluid == ItemId.HeavyOil && tower.FluidStorageLevel > 0.1f, "crack_heavy_oil must emit HeavyOil.");
        Assert(tower.OutputItem == ItemId.PetroleumCoke && tower.OutputCount >= 1, "crack_heavy_oil must emit PetroleumCoke.");

        var gasTower = new FactoryMachine(925, MachineKind.CrackingTower, 0, 0, 0, 0, 0, 0) { IsPowered = true };
        gasTower.SetRecipe("crack_natural_gas");
        gasTower.SupplyFluid(ItemId.CrudeOil, 0.5f);
        for (int t = 0; t < 28; t++) gasTower.StepTick();
        Assert(gasTower.StoredFluid == ItemId.NaturalGas && gasTower.FluidStorageLevel > 0.1f, "crack_natural_gas must emit NaturalGas.");
    }

    private static void TestMilestone2FlareStack()
    {
        var flare = new FactoryMachine(926, MachineKind.FlareStack, 0, 0, 0, 0, 0, 0);
        flare.StepTick();
        Assert(flare.State == MachineState.Idle, "Empty FlareStack must be Idle.");

        Assert(flare.SupplyFluid(ItemId.NaturalGas, 0.5f), "FlareStack must accept NaturalGas.");
        flare.StepTick();
        Assert(flare.State == MachineState.Working && flare.FluidInputLevel < 0.5f, "FlareStack must vent NaturalGas while Working.");
        for (int t = 0; t < 12; t++) flare.StepTick();
        Assert(flare.FluidInputLevel <= 0.01f && flare.State == MachineState.Idle, "FlareStack must return to Idle once empty.");
    }

    private static void TestProgressionNoSoftlocks()
    {
        var producedByEra = new Dictionary<ItemId, int>();
        ItemId[] rawItems =
        {
            ItemId.Ilmenite, ItemId.Silicon, ItemId.Coal, ItemId.FreshWater,
            ItemId.Copper, ItemId.Sphalerite, ItemId.Galena, ItemId.Molybdenite,
            ItemId.Halite, ItemId.Lithium, ItemId.Trona, ItemId.Brine,
            ItemId.Cobalt, ItemId.Cassiterite, ItemId.Tantalite
        };
        foreach (ItemId r in rawItems) producedByEra[r] = 0;

        foreach (RecipeDef recipe in RecipeCatalog.All)
        {
            Assert(recipe.DurationTicks > 0, $"Recipe {recipe.Id} has non-positive duration.");
            foreach (RecipeIngredient output in recipe.Outputs)
            {
                if (!producedByEra.TryGetValue(output.Item, out int existing) || recipe.Era < existing)
                {
                    producedByEra[output.Item] = recipe.Era;
                }
            }
        }

        Assert(producedByEra.TryGetValue(ItemId.SpongeTitanium, out int tiEra) && tiEra == 0, "SpongeTitanium must be producible in Era 0.");
        Assert(producedByEra.TryGetValue(ItemId.SiliconWafer, out int swEra) && swEra == 0, "SiliconWafer must be producible in Era 0 (prevents Era 0->1 softlock).");
        Assert(producedByEra.TryGetValue(ItemId.ThroughHolePcb, out int thEra) && thEra <= 1, "ThroughHolePcb must be producible by Era 1.");
        Assert(producedByEra.TryGetValue(ItemId.TitaniumIngot, out int pureTiEra) && pureTiEra <= 2, "TitaniumIngot must be producible by Era 2.");
        Assert(producedByEra.TryGetValue(ItemId.SmdPcb, out int smdEra) && smdEra <= 3, "SmdPcb must be producible by Era 3.");
        Assert(producedByEra.TryGetValue(ItemId.LiCoCell, out int licoEra) && licoEra <= 3, "LiCoCell must be producible by Era 3.");
    }

    private static void TestProgressionGating()
    {
        var p = new ProgressionState { SandboxUnlockAll = false };
        Assert(p.CurrentEra == 0, "Initial era must be 0.");
        Assert(p.IsStructureUnlocked(StructureType.ManualBloomery), "ManualBloomery must be Era 0.");
        Assert(p.IsStructureUnlocked(StructureType.PipeJunction), "PipeJunction must be Era 0.");
        Assert(p.IsStructureUnlocked(StructureType.PipeValve), "PipeValve must be Era 0.");
        Assert(!p.IsStructureUnlocked(StructureType.Smelter), "Smelter must be locked in Era 0.");
        Assert(!p.HasSuitUpgrade("WallRun"), "WallRun must be locked in Era 0.");

        p.UnlockEra(1);
        Assert(p.IsStructureUnlocked(StructureType.Smelter), "Smelter must unlock in Era 1.");
        Assert(p.HasSuitUpgrade("WallRun") && p.HasSuitUpgrade("GrappleHook"), "Era 1 suit upgrades must unlock.");
        Assert(!p.IsStructureUnlocked(StructureType.ChemicalReactor), "ChemicalReactor must stay locked in Era 1.");

        p.UnlockEra(4);
        Assert(p.IsStructureUnlocked(StructureType.PortalGate), "PortalGate must unlock in Era 4.");
        Assert(p.HasSuitUpgrade("PortalGun"), "PortalGun must unlock in Era 4.");

        p.Reset();
        Assert(p.CurrentEra == 0 && !p.HasSuitUpgrade("PortalGun"), "Reset must return to Era 0.");
        p.SandboxUnlockAll = true;
        Assert(p.IsStructureUnlocked(StructureType.PortalGate), "SandboxUnlockAll must unlock all structures.");
    }

    private static void TestBuildCostCatalog()
    {
        foreach (StructureType type in Enum.GetValues<StructureType>())
        {
            RecipeIngredient[] cost = BuildCostCatalog.GetCost(type);
            Assert(cost.Length > 0, $"Structure {type} has empty build cost.");
            foreach (RecipeIngredient ing in cost)
            {
                Assert(ing.Item != ItemId.None && ing.Count > 0, $"Structure {type} has invalid ingredient.");
                Assert(!ItemCatalog.IsFluid(ing.Item), $"Structure {type} build cost must not require fluid {ing.Item}.");
            }
        }
    }

    private static void TestWaterPumpModes()
    {
        var pump = new FactoryMachine(1, MachineKind.WaterPump, 0, 0, 0, 0, 0, 0, ItemId.None, ItemId.FreshWater);
        Assert(pump.TriggerManualPump(), "Manual pump trigger should succeed.");
        Assert(pump.FluidStorageLevel > 0.1f && pump.StoredFluid == ItemId.FreshWater, "Manual pump should fill FreshWater.");

        var steamPump = new FactoryMachine(2, MachineKind.WaterPump, 0, 0, 0, 0, 0, 0, ItemId.None, ItemId.FreshWater);
        Assert(steamPump.SupplyFluid(ItemId.Steam, 0.8f), "WaterPump must accept Steam input.");
        for (int i = 0; i < 10; i++) steamPump.StepTick();
        Assert(steamPump.State == MachineState.Working && steamPump.FluidStorageLevel > 0.05f, "Steam-driven WaterPump must produce water.");

        var elecPump = new FactoryMachine(3, MachineKind.WaterPump, 0, 0, 0, 0, 0, 0, ItemId.None, ItemId.Brine);
        elecPump.IsPowered = true;
        for (int i = 0; i < 10; i++) elecPump.StepTick();
        Assert(elecPump.State == MachineState.Working && elecPump.StoredFluid == ItemId.Brine, "Electric WaterPump must pump Brine without steam.");
    }

    private static void TestWaterBoiler()
    {
        var boiler = new FactoryMachine(10, MachineKind.WaterBoiler, 0, 0, 0, 0, 0, 0);
        boiler.StepTick();
        Assert(boiler.State == MachineState.Starved, "Empty boiler must be Starved.");

        Assert(boiler.TryInsertItem(ItemId.Coal), "Boiler must accept Coal.");
        Assert(boiler.SupplyFluid(ItemId.FreshWater, 0.8f), "Boiler must accept FreshWater.");
        for (int i = 0; i < 20; i++) boiler.StepTick();
        Assert(boiler.State == MachineState.Working, "Fueled + watered boiler must be Working.");
        Assert(boiler.BoilerPressure > 0.25f, "Working boiler must build steam pressure.");
    }

    private static void TestManualBloomery()
    {
        var bloom = new FactoryMachine(20, MachineKind.ManualBloomery, 0, 0, 0, 0, 0, 0);
        bloom.SetRecipe("bloom_sponge_ti");
        for (int i = 0; i < 6; i++) bloom.TryInsertItem(ItemId.Ilmenite);
        for (int i = 0; i < 6; i++) bloom.TryInsertItem(ItemId.Coal);

        for (int i = 0; i < 45; i++) bloom.StepTick();
        Assert(bloom.OutputItem == ItemId.SpongeTitanium && bloom.OutputCount >= 1, "Bloomery must output SpongeTitanium.");
        Assert(bloom.SlagCount >= 1, "Bloomery must produce Slag byproduct.");
        Assert(bloom.TryPullSlag(), "TryPullSlag must pull slag when SlagCount > 0.");
    }

    private static void TestBloomerySiliconWafer()
    {
        var bloom = new FactoryMachine(21, MachineKind.ManualBloomery, 0, 0, 0, 0, 0, 0);
        bloom.SetRecipe("bloom_silicon_wafer");
        bloom.TryInsertItem(ItemId.Silicon);
        bloom.TryInsertItem(ItemId.Silicon);
        bloom.TryInsertItem(ItemId.Coal);

        for (int i = 0; i < 50; i++) bloom.StepTick();
        Assert(bloom.OutputItem == ItemId.SiliconWafer && bloom.OutputCount >= 1, "Bloomery must craft Era 0 SiliconWafer.");
    }

    private static void TestMultiInputMachines()
    {
        var smelter = new FactoryMachine(30, MachineKind.Smelter, 0, 0, 0, 0, 0, 0);
        smelter.SetRecipe("smelt_brass");
        smelter.IsPowered = true;
        Assert(smelter.TryInsertItem(ItemId.Sphalerite), "Smelter must accept Sphalerite.");
        Assert(smelter.TryInsertItem(ItemId.Copper), "Smelter must accept Copper.");
        for (int i = 0; i < 30; i++) smelter.StepTick();
        Assert(smelter.OutputItem == ItemId.BrassIngot && smelter.OutputCount >= 2, "Smelter must craft 2x BrassIngot.");

        var reactor = new FactoryMachine(31, MachineKind.ChemicalReactor, 0, 0, 0, 0, 0, 0);
        reactor.SetRecipe("chem_kroll_ti");
        reactor.IsPowered = true;
        reactor.TryInsertItem(ItemId.Ilmenite);
        reactor.TryInsertItem(ItemId.Ilmenite);
        reactor.TryInsertItem(ItemId.Coal);
        Assert(reactor.SupplyFluid(ItemId.Chlorine, 0.9f), "ChemicalReactor must accept Chlorine fluid.");
        for (int i = 0; i < 40; i++) reactor.StepTick();
        Assert(reactor.OutputItem == ItemId.TitaniumIngot && reactor.OutputCount >= 2, "ChemicalReactor must craft 2x TitaniumIngot.");

        var pcb = new FactoryMachine(32, MachineKind.PcbAssembler, 0, 0, 0, 0, 0, 0);
        pcb.SetRecipe("pcb_smd");
        pcb.IsPowered = true;
        pcb.TryInsertItem(ItemId.FiberglassBoard);
        pcb.TryInsertItem(ItemId.TinIngot);
        pcb.TryInsertItem(ItemId.TantalumPowder);
        Assert(pcb.SupplyFluid(ItemId.Chlorine, 0.9f), "PcbAssembler must accept Chlorine fluid.");
        for (int i = 0; i < 50; i++) pcb.StepTick();
        Assert(pcb.OutputItem == ItemId.SmdPcb && pcb.OutputCount >= 1, "PcbAssembler must craft SmdPcb.");
    }

    private static void TestStorageDepot()
    {
        var depot = new FactoryMachine(40, MachineKind.StorageDepot, 0, 0, 0, 0, 0, 0);
        for (int i = 0; i < FactoryMachine.StorageMaxBuffer; i++)
        {
            Assert(depot.TryInsertItem(ItemId.CopperIngot), $"StorageDepot should accept item #{i + 1}.");
        }
        Assert(!depot.TryInsertItem(ItemId.CopperIngot), "StorageDepot must reject beyond 256 cap.");
        Assert(depot.TryPullOutput() == ItemId.CopperIngot, "StorageDepot must pull stored item.");
        Assert(!depot.TryInsertItem(ItemId.LeadIngot), "StorageDepot must reject mismatched item while non-empty.");
    }

    private static void TestSlagSink()
    {
        var sink = new FactoryMachine(41, MachineKind.SlagSink, 0, 0, 0, 0, 0, 0);
        for (int i = 0; i < 10; i++) Assert(sink.TryInsertItem(ItemId.Slag), "SlagSink must accept Slag.");
        Assert(sink.TotalCrushed == 10, "SlagSink must track TotalCrushed.");
        sink.StepTick();
        Assert(sink.State == MachineState.Working, "SlagSink must enter Working while crushing.");
    }

    private static void TestPipeValve()
    {
        var valve = new FactoryMachine(42, MachineKind.PipeValve, 0, 0, 0, 0, 0, 0);
        Assert(valve.SupplyFluid(ItemId.FreshWater, 0.8f), "PipeValve must accept fluid.");
        valve.ValveOpen = false;
        Assert(!valve.TryDrawValveFluid(0.1f, out _), "Closed PipeValve must block fluid draw.");
        valve.ValveOpen = true;
        Assert(valve.TryDrawValveFluid(0.1f, out ItemId drawn) && drawn == ItemId.FreshWater, "Open PipeValve must pass fluid.");
    }

    private static void TestClockScaleOverclock()
    {
        var smelter = new FactoryMachine(43, MachineKind.Smelter, 0, 0, 0, 0, 0, 0);
        smelter.SetClockScale(5.0f);
        AssertNear(smelter.ClockScale, 2.0f, 0.001f, "ClockScale must clamp at 2.0.");
        Assert(smelter.OverclockInputMultiplier > 3.0f, "200% overclock must scale input cost exponentially (>3x).");
        Assert(smelter.EffectivePowerDrawMw > smelter.PowerDrawMw * 3.0f, "200% overclock must scale power draw exponentially.");

        smelter.SetClockScale(0.1f);
        AssertNear(smelter.ClockScale, 0.25f, 0.001f, "ClockScale must clamp at 0.25.");
        AssertNear(smelter.OverclockInputMultiplier, 1.0f, 0.001f, "Underclocking must keep input cost at 1.0x.");
    }

    private static void TestSplineBelt()
    {
        var world = new SimulationWorld();
        var depot = new FactoryMachine(100, MachineKind.StorageDepot, 0, 0, 10, 0, 0, 0);
        world.RegisterMachine(depot);

        ConnectionPort fromP = world.Ports.RegisterPort(99, PortType.BeltOut, 0, 1, 0, 1, 0, 0);
        ConnectionPort toP = world.Ports.RegisterPort(100, PortType.BeltIn, 10, 1, 0, -1, 0, 0);
        var spline = CubicHermiteSpline.FromEndpoints(0, 1, 0, 1, 0, 0, 10, 1, 0, 1, 0, 0);
        var belt = new SplineBelt(101, spline, fromP.PortId, toP.PortId);
        world.RegisterSplineBelt(belt);

        Assert(belt.TryInsertAtEntry(ItemId.Ilmenite), "Belt must accept first item.");
        Assert(!belt.TryInsertAtEntry(ItemId.Ilmenite), "Belt must enforce MinSpacingMeters backpressure.");

        for (int t = 0; t < 120; t++) world.Advance(SimulationWorld.FixedTickDelta);
        Assert(depot.OutputCount == 1 && depot.OutputItem == ItemId.Ilmenite, "Belt must deliver item to StorageDepot.");

        Assert(belt.TryInsertAtEntry(ItemId.Coal), "Belt must accept Coal.");
        belt.ReverseInPlace();
        Assert(belt.FromPortId == toP.PortId && belt.ToPortId == fromP.PortId, "ReverseInPlace must swap ports.");
        var cleared = new List<ItemId>();
        int removed = belt.ClearItems(cleared);
        Assert(removed == 1 && cleared[0] == ItemId.Coal && belt.Items.Count == 0, "ClearItems must collect and empty belt.");
    }

    private static void TestBeltRouterSplitter()
    {
        var world = new SimulationWorld();
        var router = new BeltRouter(200, RouterKind.Splitter);
        world.RegisterRouter(router);

        ConnectionPort outA = world.Ports.RegisterPort(200, PortType.BeltOut, 1, 1, 0, 1, 0, 0);
        ConnectionPort outB = world.Ports.RegisterPort(200, PortType.BeltOut, 0, 1, 1, 0, 0, 1);
        ConnectionPort endA = world.Ports.RegisterPort(201, PortType.Pole, 11, 1, 0, 1, 0, 0);
        ConnectionPort endB = world.Ports.RegisterPort(202, PortType.Pole, 0, 1, 11, 0, 0, 1);

        var beltA = new SplineBelt(203, CubicHermiteSpline.FromEndpoints(1, 1, 0, 1, 0, 0, 11, 1, 0, 1, 0, 0), outA.PortId, endA.PortId);
        var beltB = new SplineBelt(204, CubicHermiteSpline.FromEndpoints(0, 1, 1, 0, 0, 1, 0, 1, 11, 0, 0, 1), outB.PortId, endB.PortId);
        world.RegisterSplineBelt(beltA);
        world.RegisterSplineBelt(beltB);

        Assert(router.TryRouteItem(ItemId.Ilmenite, world), "First split must succeed.");
        Assert(router.TryRouteItem(ItemId.Coal, world), "Second split must succeed.");
        Assert(beltA.Items.Count == 1 && beltB.Items.Count == 1, "Splitter must round-robin across both output belts.");
    }

    private static void TestCubicHermiteSpline()
    {
        var s = CubicHermiteSpline.FromEndpoints(0, 0, 0, 1, 0, 0, 10, 0, 0, 1, 0, 0);
        Assert(s.IsValid(), "10m flat spline must be valid.");
        AssertNear(s.TotalLength, 10.0f, 0.05f, "10m straight spline length.");

        SplineSample start = s.SampleAtDistance(0.0f);
        SplineSample end = s.SampleAtDistance(s.TotalLength);
        AssertNear(start.X, 0.0f, 0.02f, "Start sample X.");
        AssertNear(end.X, 10.0f, 0.02f, "End sample X.");

        var tooShort = CubicHermiteSpline.FromEndpoints(0, 0, 0, 1, 0, 0, 0.5f, 0, 0, 1, 0, 0);
        Assert(!tooShort.IsValid(), "Spline shorter than 1.2m must be invalid.");
    }

    private static void TestSplinePipe()
    {
        var world = new SimulationWorld();
        var pump = new FactoryMachine(300, MachineKind.WaterPump, 0, 0, 0, 0, 0, 0, ItemId.None, ItemId.FreshWater);
        var boiler = new FactoryMachine(301, MachineKind.WaterBoiler, 4, 0, 10, 0, 0, 0);
        world.RegisterMachine(pump);
        world.RegisterMachine(boiler);

        ConnectionPort pumpOut = world.Ports.RegisterPort(300, PortType.PipeOut, 1, 1, 0, 1, 0, 0);
        ConnectionPort boilerIn = world.Ports.RegisterPort(301, PortType.PipeIn, 9, 1, 0, -1, 0, 0);
        var pipe = new SplinePipe(302, CubicHermiteSpline.FromEndpoints(1, 1, 0, 1, 0, 0, 9, 1, 0, 1, 0, 0), pumpOut.PortId, boilerIn.PortId);
        world.RegisterSplinePipe(pipe);

        pump.TriggerManualPump();
        pump.TriggerManualPump();
        for (int t = 0; t < 30; t++) world.Advance(SimulationWorld.FixedTickDelta);

        Assert(pipe.Fluid == ItemId.FreshWater && pipe.FillRatio > 0.05f, "Pipe must fill with FreshWater from WaterPump.");
        Assert(boiler.FluidInputItem == ItemId.FreshWater && boiler.FluidInputLevel > 0.05f, "Boiler must receive FreshWater via PipeIn.");

        pipe.Flush();
        Assert(pipe.Fluid == ItemId.None && pipe.FillRatio == 0.0f, "Pipe.Flush() must clear fluid and fill.");
    }

    private static void TestPowerNetworkAndLaserLos()
    {
        var world = new SimulationWorld();
        var turbine = new FactoryMachine(400, MachineKind.SteamTurbine, 0, 0, 0, 0, 0, 0);
        var relayA = new FactoryMachine(401, MachineKind.LaserRelay, 0, 0, 10, 0, 0, 0);
        var relayB = new FactoryMachine(402, MachineKind.LaserRelay, 0, 0, 160, 0, 0, 0);
        var smelter = new FactoryMachine(403, MachineKind.Smelter, 0, 0, 170, 0, 0, 0);

        world.RegisterMachine(turbine);
        world.RegisterMachine(relayA);
        world.RegisterMachine(relayB);
        world.RegisterMachine(smelter);

        turbine.SupplyFluid(ItemId.Steam, 1.0f);
        world.Advance(SimulationWorld.FixedTickDelta);
        world.Advance(SimulationWorld.FixedTickDelta);

        Assert(world.Power.TotalGeneratedMw >= 39.9f, "Working SteamTurbine must generate 40 MW.");
        Assert(world.Power.IsMachinePowered(smelter.StructureId), "Smelter across unobstructed 150m LaserRelay must be powered.");
        Assert(world.Power.ActiveLaserLinks.Count == 1, "Unobstructed laser link must be active.");

        world.Power.SetLaserLinkObstructed(relayA.StructureId, relayB.StructureId, true);
        turbine.SupplyFluid(ItemId.Steam, 1.0f);
        world.Advance(SimulationWorld.FixedTickDelta);

        Assert(!world.Power.IsMachinePowered(smelter.StructureId), "Obstructed LaserRelay must drop downstream sub-grid.");
    }

    private static void TestPowerNetworkWaterPump()
    {
        var world = new SimulationWorld();
        var turbine = new FactoryMachine(410, MachineKind.SteamTurbine, 0, 0, 0, 0, 0, 0);
        var pump = new FactoryMachine(411, MachineKind.WaterPump, 0, 0, 12, 0, 0, 0, ItemId.None, ItemId.Brine);
        world.RegisterMachine(turbine);
        world.RegisterMachine(pump);

        turbine.SupplyFluid(ItemId.Steam, 1.0f);
        world.Advance(SimulationWorld.FixedTickDelta);
        world.Advance(SimulationWorld.FixedTickDelta);

        Assert(world.Power.IsMachinePowered(pump.StructureId), "WaterPump near generator must receive grid power.");
        AssertNear(world.Power.TotalDemandMw, 6.0f, 0.05f, "Electric WaterPump must draw 6 MW.");
    }

    private static void TestPortalGate()
    {
        var world = new SimulationWorld();
        var t1 = new FactoryMachine(500, MachineKind.SteamTurbine, 0, 0, 0, 0, 0, 0);
        var t2 = new FactoryMachine(501, MachineKind.SteamTurbine, 0, 0, 2, 0, 0, 0);
        var t3 = new FactoryMachine(502, MachineKind.SteamTurbine, 0, 0, 4, 0, 0, 0);
        var gateA = new FactoryMachine(503, MachineKind.PortalGate, 0, 0, 6, 0, 0, 0);
        var gateB = new FactoryMachine(504, MachineKind.PortalGate, 0, 0, 8, 0, 0, 0);

        world.RegisterMachine(t1);
        world.RegisterMachine(t2);
        world.RegisterMachine(t3);
        world.RegisterMachine(gateA);
        world.RegisterMachine(gateB);

        t1.SupplyFluid(ItemId.Steam, 1.0f);
        t2.SupplyFluid(ItemId.Steam, 1.0f);
        t3.SupplyFluid(ItemId.Steam, 1.0f);
        gateA.TryInsertItem(ItemId.SmdPcb);

        world.Advance(SimulationWorld.FixedTickDelta);
        world.Advance(SimulationWorld.FixedTickDelta);

        Assert(gateB.OutputItem == ItemId.SmdPcb && gateB.OutputCount >= 1, "Powered PortalGate must teleport item to linked gate.");
    }

    private static void TestPlayerFsm()
    {
        var fsm = new PlayerFsm(100.0f);
        Assert(fsm.TryStartRoll(), "Should start roll from Idle.");
        for (int i = 0; i < PlayerFsm.RollIFrameStartTick; i++) fsm.StepTick(true, true, false);
        Assert(fsm.IsInvulnerable, "Player must have i-frames during roll window.");
        Assert(!fsm.TryApplyDamage(25.0f), "Damage must be negated during roll i-frames.");

        for (int i = 0; i < PlayerFsm.RollDurationTicks; i++) fsm.StepTick(true, false, false);
        Assert(!fsm.IsInvulnerable, "I-frames must expire after roll.");
        Assert(fsm.TryApplyDamage(40.0f), "Damage must apply outside i-frames.");
        AssertNear(fsm.Health, 60.0f, 0.01f, "Health after 40 damage.");
        Assert(!fsm.TryApplyDamage(40.0f), "Post-hurt grace frames must prevent instant double-hit.");

        for (int i = 0; i < PlayerFsm.PostHurtIFrameTicks + 2; i++) fsm.StepTick(true, false, false);
        Assert(fsm.TryApplyDamage(100.0f) && fsm.IsDead, "Lethal damage must transition to Dead.");
        fsm.Reset();
        Assert(!fsm.IsDead && fsm.Health == 100.0f, "Reset must restore full health and Idle state.");
    }

    private static void TestWorldGenerator()
    {
        var genA = new InfiniteWorldGenerator(1337);
        var genB = new InfiniteWorldGenerator(1337);

        BiomeSample spawn = genA.SampleBiome(0.0f, 0.0f);
        Assert(spawn.Biome == TerrainBiome.Plains && spawn.Harshness <= 0.01f, "Origin (0,0) must be safe Plains Spawn Basin.");

        WorldChunkData cA = genA.GenerateChunk(0, 0, 16);
        WorldChunkData cB = genB.GenerateChunk(0, 0, 16);
        Assert(cA.VertexY.GetLength(0) == 17 && cA.Tiles.GetLength(0) == 16, "Chunk dimensions must match chunkSize.");

        for (int z = 0; z <= 16; z++)
        {
            for (int x = 0; x <= 16; x++)
            {
                AssertNear(cA.VertexY[x, z], cB.VertexY[x, z], 0.0001f, $"WorldGen determinism at ({x},{z})");
            }
        }
    }

    private static void TestSaveDataRoundTrip()
    {
        var data = new CraftorySaveData
        {
            SaveVersion = 1,
            WorldSeed = 4242,
            CurrentEra = 2,
            SandboxUnlockAll = false,
            PlayerX = 12.5f,
            PlayerY = 7.25f,
            PlayerZ = -34.0f
        };
        data.Inventory["SpongeTitanium"] = 48;
        data.DiscoveredChunks.Add("0,0");
        data.DiscoveredChunks.Add("1,-2");
        data.Structures.Add(new SavedStructure { Id = 1, Type = "WaterBoiler", X = 4, Y = 2, Z = 6 });
        data.Machines.Add(new SavedMachine { StructureId = 1, FuelCount = 12, BoilerPressure = 0.85f, ClockScale = 1.5f });

        string json = JsonSerializer.Serialize(data);
        CraftorySaveData? loaded = JsonSerializer.Deserialize<CraftorySaveData>(json);
        Assert(loaded != null, "Deserialized save data must not be null.");
        Assert(loaded!.WorldSeed == 4242 && loaded.CurrentEra == 2 && !loaded.SandboxUnlockAll, "Core save fields must round-trip.");
        Assert(loaded.Inventory["SpongeTitanium"] == 48 && loaded.DiscoveredChunks.Count == 2, "Inventory and Fog-of-War chunks must round-trip.");
        Assert(loaded.Machines.Count == 1 && loaded.Machines[0].ClockScale == 1.5f, "Machine ClockScale and buffers must round-trip.");
    }
}
