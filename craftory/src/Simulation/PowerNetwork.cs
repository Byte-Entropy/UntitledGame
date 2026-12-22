using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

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

    public IReadOnlyList<(int fromId, int toId)> ActiveLaserLinks => _activeLaserLinks;

    public bool IsMachinePowered(int structureId) => _poweredMachineIds.Contains(structureId);

    public static long MakePairKey(int a, int b)
    {
        int lo = a < b ? a : b;
        int hi = a < b ? b : a;
        return ((long)lo << 32) | (uint)hi;
    }

    public void SetLaserLinkObstructed(int idA, int idB, bool obstructed)
    {
        long key = MakePairKey(idA, idB);
        if (obstructed) _obstructedLaserPairs.Add(key);
        else _obstructedLaserPairs.Remove(key);
    }

    public bool IsLaserLinkObstructed(int idA, int idB) => _obstructedLaserPairs.Contains(MakePairKey(idA, idB));

    public void Step(SimulationWorld world)
    {
        _poweredMachineIds.Clear();
        _activeLaserLinks.Clear();

        var pylons = new List<FactoryMachine>();
        var lasers = new List<FactoryMachine>();
        var generators = new List<FactoryMachine>();
        var consumers = new List<FactoryMachine>();

        foreach (FactoryMachine m in world.Machines.Values)
        {
            if (m.Kind == MachineKind.PowerPylon)
            {
                pylons.Add(m);
            }
            else if (m.Kind == MachineKind.LaserRelay)
            {
                lasers.Add(m);
                pylons.Add(m);
            }
            else if (m.PowerGenerationMw > 0.0f)
            {
                generators.Add(m);
            }
            else if (m.PowerDrawMw > 0.0f || m.Kind == MachineKind.WaterPump)
            {
                consumers.Add(m);
            }
        }

        var energizedNodes = new HashSet<int>();
        var queue = new Queue<FactoryMachine>();

        float genMw = 0.0f;
        for (int i = 0; i < generators.Count; i++)
        {
            FactoryMachine g = generators[i];
            if (g.State != MachineState.Working) continue;
            genMw += g.PowerGenerationMw;
            _poweredMachineIds.Add(g.StructureId);

            for (int p = 0; p < pylons.Count; p++)
            {
                if (DistSq(g, pylons[p]) <= PylonMachineRadius * PylonMachineRadius &&
                    energizedNodes.Add(pylons[p].StructureId))
                {
                    queue.Enqueue(pylons[p]);
                }
            }
        }

        while (queue.Count > 0)
        {
            FactoryMachine cur = queue.Dequeue();
            _poweredMachineIds.Add(cur.StructureId);

            for (int p = 0; p < pylons.Count; p++)
            {
                FactoryMachine other = pylons[p];
                if (energizedNodes.Contains(other.StructureId)) continue;

                bool isLaserPair = cur.Kind == MachineKind.LaserRelay && other.Kind == MachineKind.LaserRelay;
                if (isLaserPair && IsLaserLinkObstructed(cur.StructureId, other.StructureId)) continue;

                float maxDist = isLaserPair ? LaserRelayRange : PylonLinkRadius;

                if (DistSq(cur, other) <= maxDist * maxDist)
                {
                    energizedNodes.Add(other.StructureId);
                    queue.Enqueue(other);
                    if (isLaserPair)
                    {
                        _activeLaserLinks.Add((cur.StructureId, other.StructureId));
                    }
                }
            }
        }

        float demandMw = 0.0f;
        for (int c = 0; c < consumers.Count; c++)
        {
            FactoryMachine m = consumers[c];
            bool nearGrid = false;

            for (int g = 0; g < generators.Count && !nearGrid; g++)
            {
                if (generators[g].State == MachineState.Working &&
                    DistSq(m, generators[g]) <= PylonMachineRadius * PylonMachineRadius)
                {
                    nearGrid = true;
                }
            }

            for (int p = 0; p < pylons.Count && !nearGrid; p++)
            {
                if (energizedNodes.Contains(pylons[p].StructureId) &&
                    DistSq(m, pylons[p]) <= PylonMachineRadius * PylonMachineRadius)
                {
                    nearGrid = true;
                }
            }

            if (nearGrid)
            {
                demandMw += m.Kind == MachineKind.WaterPump ? 6.0f : m.EffectivePowerDrawMw;
                _poweredMachineIds.Add(m.StructureId);
            }
        }

        TotalGeneratedMw = genMw;
        TotalDemandMw = demandMw;
        SatisfactionRatio = demandMw <= 0.001f ? 1.0f : Math.Clamp(genMw / demandMw, 0.0f, 1.0f);
    }

    private static float DistSq(FactoryMachine a, FactoryMachine b)
    {
        float dx = a.WorldX - b.WorldX;
        float dy = a.WorldY - b.WorldY;
        float dz = a.WorldZ - b.WorldZ;
        return dx * dx + dy * dy + dz * dz;
    }
}
