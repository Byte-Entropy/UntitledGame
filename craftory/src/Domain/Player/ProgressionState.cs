using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Tracks technology era progression (Eras 0–4), structure unlocks, and suit movement upgrades.
 * Defaults to SandboxUnlockAll=true so all structures/abilities are available unless gated.
 */
public sealed class ProgressionState
{
    public bool SandboxUnlockAll { get; set; } = true;
    public int CurrentEra { get; private set; } = 0;

    private readonly HashSet<string> _unlockedSuitUpgrades = new() { "DoubleJump", "Dash", "SteamVentBoost" };

    /*
     * Returns true if the requested era index has been unlocked (or sandbox mode is active).
     */
    public bool IsEraUnlocked(int era) => SandboxUnlockAll || era <= CurrentEra;

    /*
     * Returns true if the structure's tech era is unlocked (or sandbox mode is active).
     */
    public bool IsStructureUnlocked(StructureType type)
    {
        if (SandboxUnlockAll) return true;
        return GetStructureEra(type) <= CurrentEra;
    }

    /*
     * Returns true if the player has unlocked the named movement/suit upgrade ID.
     */
    public bool HasSuitUpgrade(string upgradeId) => SandboxUnlockAll || _unlockedSuitUpgrades.Contains(upgradeId);

    /*
     * Resets progression back to Era 0 with only the baseline Era 0 suit abilities unlocked.
     */
    public void Reset()
    {
        CurrentEra = 0;
        _unlockedSuitUpgrades.Clear();
        _unlockedSuitUpgrades.Add("DoubleJump");
        _unlockedSuitUpgrades.Add("Dash");
        _unlockedSuitUpgrades.Add("SteamVentBoost");
    }

    /*
     * Advances CurrentEra monotonically to at least the given era and grants cumulative suit upgrades.
     */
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

    /*
     * Maps each StructureType to the tech era (0..4) in which it becomes buildable.
     */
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

        StructureType.ChemicalReactor or StructureType.ConcreteMixer or StructureType.Pumpjack
            or StructureType.CrackingTower or StructureType.FlareStack => 2,

        StructureType.LaserOpticMiner or StructureType.LaserRelay => 3,

        StructureType.PortalGate => 4,

        _ => 0
    };
}
