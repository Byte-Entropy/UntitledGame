using Craftory.Rendering.Items;
using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Enumeration of high-level machine visual archetypes exposed through AssetCatalog.
 */
public enum MachineArchetype : byte
{
    ManualBloomery = 0,
    WaterBoiler = 1,
    SteamMiner = 2,
    ElectricMiner = 3,
    LaserOpticMiner = 4,
    Smelter = 5,
    ChemicalReactor = 6,
    PcbAssembler = 7,
    FluidPipe = 8
}

/*
 * Central facade for instantiating procedural item meshes and machine visual hierarchies.
 */
public static class AssetCatalog
{
    /*
     * Returns the procedural ArrayMesh for the requested item silhouette.
     */
    public static ArrayMesh CreateItemMesh(ItemSilhouette silhouette)
    {
        return ItemMeshFactory.BuildItemMesh(silhouette);
    }

    /*
     * Builds and returns the 3D visual Node3D hierarchy for the specified machine archetype.
     */
    public static Node3D CreateMachineVisual(MachineArchetype archetype, Material? metalMat = null, Material? worldMat = null) => archetype switch
    {
        MachineArchetype.ManualBloomery => ManualBloomeryFactory.CreateManualBloomery(worldMat),
        MachineArchetype.WaterBoiler => WaterBoilerFactory.CreateWaterBoiler(metalMat),
        MachineArchetype.SteamMiner => MinerMeshFactory.CreateSteamMiner(metalMat),
        MachineArchetype.ElectricMiner => MinerMeshFactory.CreateElectricMiner(metalMat),
        MachineArchetype.LaserOpticMiner => MinerMeshFactory.CreateLaserOpticMiner(metalMat),
        MachineArchetype.Smelter => ProcessingMachineFactory.CreateSmelter(metalMat),
        MachineArchetype.ChemicalReactor => ProcessingMachineFactory.CreateChemicalReactor(metalMat),
        MachineArchetype.PcbAssembler => ProcessingMachineFactory.CreatePcbAssembler(metalMat),
        MachineArchetype.FluidPipe => FluidPipeFactory.CreateStraightPipe(metalMat),
        _ => ManualBloomeryFactory.CreateManualBloomery(worldMat)
    };
}
