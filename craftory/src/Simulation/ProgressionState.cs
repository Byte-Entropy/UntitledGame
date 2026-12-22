using System.Collections.Generic;

namespace Craftory.Simulation;

public sealed class ProgressionState
{
    public bool SandboxUnlockAll { get; set; } = true;
    public int CurrentEra { get; private set; } = 0;

    private readonly HashSet<string> _unlockedSuitUpgrades = new() { "DoubleJump", "Dash", "SteamVentBoost" };

    public bool IsEraUnlocked(int era) => SandboxUnlockAll || era <= CurrentEra;

    public bool IsStructureUnlocked(StructureType type)
    {
        if (SandboxUnlockAll) return true;
        return GetStructureEra(type) <= CurrentEra;
    }

    public bool HasSuitUpgrade(string upgradeId) => SandboxUnlockAll || _unlockedSuitUpgrades.Contains(upgradeId);

    public void Reset()
    {
        CurrentEra = 0;
        _unlockedSuitUpgrades.Clear();
        _unlockedSuitUpgrades.Add("DoubleJump");
        _unlockedSuitUpgrades.Add("Dash");
        _unlockedSuitUpgrades.Add("SteamVentBoost");
    }

    public void UnlockEra(int era)
    {
        if (era > CurrentEra) CurrentEra = era;
        if (CurrentEra >= 1)
        {
            _unlockedSuitUpgrades.Add("WallRun");
            _unlockedSuitUpgrades.Add("GrappleHook");
        }
        if (CurrentEra >= 2)
        {
            _unlockedSuitUpgrades.Add("MagBoots");
        }
        if (CurrentEra >= 3)
        {
            _unlockedSuitUpgrades.Add("LaserSurf");
            _unlockedSuitUpgrades.Add("RefractionBlink");
        }
        if (CurrentEra >= 4)
        {
            _unlockedSuitUpgrades.Add("PortalGun");
        }
    }

    public static int GetStructureEra(StructureType type) => type switch
    {
        StructureType.Floor or StructureType.Wall or StructureType.Roof or StructureType.Stairs
            or StructureType.Belt or StructureType.FluidPipe or StructureType.SupportPole
            or StructureType.Splitter or StructureType.Merger or StructureType.PipeJunction or StructureType.PipeValve
            or StructureType.ManualBloomery or StructureType.WaterBoiler or StructureType.SteamMiner
            or StructureType.WaterPump or StructureType.WaterTower
            or StructureType.StorageDepot or StructureType.SlagSink => 0,

        StructureType.Smelter or StructureType.ElectricMiner or StructureType.PcbAssembler
            or StructureType.SteamTurbine or StructureType.PowerPylon => 1,

        StructureType.ChemicalReactor => 2,

        StructureType.LaserOpticMiner or StructureType.LaserRelay => 3,

        StructureType.PortalGate => 4,

        _ => 0
    };
}
