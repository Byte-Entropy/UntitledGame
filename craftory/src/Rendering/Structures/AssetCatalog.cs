using Craftory.Rendering.Items;
using Godot;

namespace Craftory.Rendering.Structures;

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

public static class AssetCatalog
{
    public static ArrayMesh CreateItemMesh(ItemSilhouette silhouette)
    {
        return ItemMeshFactory.BuildItemMesh(silhouette);
    }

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
