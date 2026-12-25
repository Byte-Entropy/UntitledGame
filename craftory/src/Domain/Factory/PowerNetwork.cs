using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Recomputes electrical power connectivity every simulation tick via BFS from active generators
 * across PowerPylon (45m) and unobstructed LaserRelay (250m) links.
 * Uses pooled scratch collections to stay zero-allocation on the 20 TPS hot path.
 */
public sealed class PowerNetwork
{
    public const float PylonMachineRadius = 35.0f;
    public const float PylonLinkRadius = 45.0f;
    public const float LaserRelayRange = 250.0f;

    public float TotalGeneratedMw { get; private set; }
    public float TotalDemandMw { get; private set; }
    public float SatisfactionRatio { get; private set; } = 1.0f;

    private readonly HashSet<int> _poweredMachineIds = new();
    private readonly List<(int fromId, int toId)> _activeLaserLinks = new();
    private readonly HashSet<long> _obstructedLaserPairs = new();
    private readonly List<FactoryMachine> _pylonsScratch = new(32);
    private readonly List<FactoryMachine> _generatorsScratch = new(16);
    private readonly List<FactoryMachine> _consumersScratch = new(64);
    private readonly HashSet<int> _energizedScratch = new();
    private readonly Queue<FactoryMachine> _bfsScratch = new(32);

    public IReadOnlyList<(int fromId, int toId)> ActiveLaserLinks => _activeLaserLinks;

    /*
     * Returns true if the given structure ID was reached by an active generator during the last tick.
     */
    public bool IsMachinePowered(int structureId) => _poweredMachineIds.Contains(structureId);

    /*
     * Packs two structure IDs into an order-independent 64-bit key for undirected link lookup.
     */
    public static long MakePairKey(int a, int b)
    {
        // Sort (lo, hi) and pack into high/low 32-bit halves so (a,b) and (b,a) hash identically.
        int lo = a < b ? a : b;
        int hi = a < b ? b : a;
        return ((long)lo << 32) | (uint)hi;
    }

    /*
     * Marks or clears line-of-sight obstruction between two LaserRelay structures (updated by raycasts).
     */
    public void SetLaserLinkObstructed(int idA, int idB, bool obstructed)
    {
        long key = MakePairKey(idA, idB);
        if (obstructed) _obstructedLaserPairs.Add(key);
        else _obstructedLaserPairs.Remove(key);
    }

    /*
     * Returns true if the laser beam between the two relay IDs is currently marked obstructed.
     */
    public bool IsLaserLinkObstructed(int idA, int idB) => _obstructedLaserPairs.Contains(MakePairKey(idA, idB));

    /*
     * Evaluates total MW generation, BFS-energized pylons/relays, total MW demand, and SatisfactionRatio.
     */
    public void Step(SimulationWorld world)
    {
        _poweredMachineIds.Clear();
        _activeLaserLinks.Clear();
        _pylonsScratch.Clear();
        _generatorsScratch.Clear();
        _consumersScratch.Clear();
        _energizedScratch.Clear();
        _bfsScratch.Clear();

        // Partition machines into relays/pylons, generators, and consumers for the BFS pass.
        foreach (FactoryMachine m in world.Machines.Values)
        {
            if (m.Kind == MachineKind.PowerPylon || m.Kind == MachineKind.LaserRelay)
            {
                _pylonsScratch.Add(m);
            }
            else if (m.PowerGenerationMw > 0.0f)
            {
                _generatorsScratch.Add(m);
            }
            else if (m.PowerDrawMw > 0.0f || m.Kind == MachineKind.WaterPump)
            {
                _consumersScratch.Add(m);
            }
        }

        // Seed BFS from every working generator and any pylon/relay within PylonMachineRadius.
        float genMw = 0.0f;
        for (int i = 0; i < _generatorsScratch.Count; i++)
        {
            FactoryMachine g = _generatorsScratch[i];
            if (g.State != MachineState.Working) continue;
            genMw += g.PowerGenerationMw;
            _poweredMachineIds.Add(g.StructureId);

            for (int p = 0; p < _pylonsScratch.Count; p++)
            {
                if (DistSq(g, _pylonsScratch[p]) <= PylonMachineRadius * PylonMachineRadius &&
                    _energizedScratch.Add(_pylonsScratch[p].StructureId))
                {
                    _bfsScratch.Enqueue(_pylonsScratch[p]);
                }
            }
        }

        // Propagate power across pylon-to-pylon (45m) and unobstructed laser-to-laser (250m) hops.
        while (_bfsScratch.Count > 0)
        {
            FactoryMachine cur = _bfsScratch.Dequeue();
            _poweredMachineIds.Add(cur.StructureId);

            for (int p = 0; p < _pylonsScratch.Count; p++)
            {
                FactoryMachine other = _pylonsScratch[p];
                if (_energizedScratch.Contains(other.StructureId)) continue;

                bool isLaserPair = cur.Kind == MachineKind.LaserRelay && other.Kind == MachineKind.LaserRelay;
                if (isLaserPair && IsLaserLinkObstructed(cur.StructureId, other.StructureId)) continue;

                float maxDist = isLaserPair ? LaserRelayRange : PylonLinkRadius;

                if (DistSq(cur, other) <= maxDist * maxDist)
                {
                    _energizedScratch.Add(other.StructureId);
                    _bfsScratch.Enqueue(other);
                    if (isLaserPair)
                    {
                        _activeLaserLinks.Add((cur.StructureId, other.StructureId));
                    }
                }
            }
        }

        // Connect consumers within PylonMachineRadius of any working generator or energized pylon.
        float demandMw = 0.0f;
        for (int c = 0; c < _consumersScratch.Count; c++)
        {
            FactoryMachine m = _consumersScratch[c];
            bool nearGrid = false;

            for (int g = 0; g < _generatorsScratch.Count && !nearGrid; g++)
            {
                if (_generatorsScratch[g].State == MachineState.Working &&
                    DistSq(m, _generatorsScratch[g]) <= PylonMachineRadius * PylonMachineRadius)
                {
                    nearGrid = true;
                }
            }

            for (int p = 0; p < _pylonsScratch.Count && !nearGrid; p++)
            {
                if (_energizedScratch.Contains(_pylonsScratch[p].StructureId) &&
                    DistSq(m, _pylonsScratch[p]) <= PylonMachineRadius * PylonMachineRadius)
                {
                    nearGrid = true;
                }
            }

            if (nearGrid)
            {
                // WaterPumps run off grid power at 6 MW when connected (boosting output over manual crank).
                demandMw += m.Kind == MachineKind.WaterPump ? 6.0f : m.EffectivePowerDrawMw;
                _poweredMachineIds.Add(m.StructureId);
            }
        }

        TotalGeneratedMw = genMw;
        TotalDemandMw = demandMw;
        SatisfactionRatio = demandMw <= 0.001f ? 1.0f : Math.Clamp(genMw / demandMw, 0.0f, 1.0f);
    }

    /*
     * Computes squared Euclidean distance between two machines in world space to avoid sqrt overhead.
     */
    private static float DistSq(FactoryMachine a, FactoryMachine b)
    {
        float dx = a.WorldX - b.WorldX;
        float dy = a.WorldY - b.WorldY;
        float dz = a.WorldZ - b.WorldZ;
        return dx * dx + dy * dy + dz * dz;
    }
}
