using System.Collections.Generic;

namespace Craftory.Simulation;

public sealed class CraftorySaveData
{
    public int SaveVersion { get; set; } = 1;
    public int WorldSeed { get; set; } = 1337;
    public int CurrentEra { get; set; }
    public bool SandboxUnlockAll { get; set; } = true;
    public float PlayerX { get; set; }
    public float PlayerY { get; set; } = 6.0f;
    public float PlayerZ { get; set; }
    public float PlayerYaw { get; set; }
    public Dictionary<string, int> Inventory { get; set; } = new();
    public List<SavedStructure> Structures { get; set; } = new();
    public List<SavedSpline> Splines { get; set; } = new();
    public List<SavedMachine> Machines { get; set; } = new();
    public List<string> DiscoveredChunks { get; set; } = new();
}

public sealed class SavedStructure
{
    public int Id { get; set; }
    public string Type { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int GridX { get; set; }
    public int GridZ { get; set; }
    public int YawSteps { get; set; }
    public float ExactYaw { get; set; }
}

public sealed class SavedSpline
{
    public int Id { get; set; }
    public string Type { get; set; } = "";
    public float P0x { get; set; }
    public float P0y { get; set; }
    public float P0z { get; set; }
    public float P1x { get; set; }
    public float P1y { get; set; }
    public float P1z { get; set; }
    public float T0x { get; set; }
    public float T0y { get; set; }
    public float T0z { get; set; }
    public float T1x { get; set; }
    public float T1y { get; set; }
    public float T1z { get; set; }
    public string PipeFluid { get; set; } = "None";
    public float PipeFill { get; set; }
}

public sealed class SavedMachine
{
    public int StructureId { get; set; }
    public string? SelectedRecipeId { get; set; }
    public Dictionary<string, int> InputBuffers { get; set; } = new();
    public int FuelCount { get; set; }
    public int SlagCount { get; set; }
    public string OutputItem { get; set; } = "None";
    public int OutputCount { get; set; }
    public string FluidInputItem { get; set; } = "None";
    public float FluidInputLevel { get; set; }
    public string StoredFluid { get; set; } = "None";
    public float FluidStorageLevel { get; set; }
    public float BoilerPressure { get; set; }
    public float ClockScale { get; set; } = 1.0f;
}
