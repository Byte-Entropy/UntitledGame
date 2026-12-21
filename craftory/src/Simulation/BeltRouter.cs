using System.Collections.Generic;

namespace Craftory.Simulation;

public enum RouterKind : byte
{
    Splitter = 0,
    Merger = 1
}

public sealed class BeltRouter
{
    public int StructureId { get; }
    public RouterKind Kind { get; }
    private int _roundRobinIndex;

    public BeltRouter(int structureId, RouterKind kind)
    {
        StructureId = structureId;
        Kind = kind;
    }

    public bool TryRouteItem(ItemId item, SimulationWorld world)
    {
        var outBelts = new List<SplineBelt>(3);
        foreach (ConnectionPort port in world.Ports.AllPorts.Values)
        {
            if (port.OwnerStructureId != StructureId || port.Type != PortType.BeltOut) continue;
            if (port.ConnectedSplineId > 0 && world.SplineBelts.TryGetValue(port.ConnectedSplineId, out SplineBelt? belt))
            {
                outBelts.Add(belt);
            }
        }

        if (outBelts.Count == 0) return false;

        for (int attempt = 0; attempt < outBelts.Count; attempt++)
        {
            int idx = (_roundRobinIndex + attempt) % outBelts.Count;
            if (outBelts[idx].TryInsertAtEntry(item))
            {
                _roundRobinIndex = (idx + 1) % outBelts.Count;
                return true;
            }
        }

        return false;
    }
}
