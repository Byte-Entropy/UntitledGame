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
    private readonly List<FactoryMachine> _pylonsScratch = new(32);
    private readonly List<FactoryMachine> _generatorsScratch = new(16);
    private readonly List<FactoryMachine> _consumersScratch = new(64);
    private readonly HashSet<int> _energizedScratch = new();
    private readonly Queue<FactoryMachine> _bfsScratch = new(32);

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
        _pylonsScratch.Clear();
        _generatorsScratch.Clear();
        _consumersScratch.Clear();
        _energizedScratch.Clear();
        _bfsScratch.Clear();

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
