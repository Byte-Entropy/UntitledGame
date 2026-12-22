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
    private readonly List<SplineBelt> _outBeltsScratch = new(4);

    public BeltRouter(int structureId, RouterKind kind)
    {
        StructureId = structureId;
        Kind = kind;
    }

    public bool TryRouteItem(ItemId item, SimulationWorld world)
    {
        _outBeltsScratch.Clear();
        IReadOnlyList<ConnectionPort> ownerPorts = world.Ports.GetPortsForOwner(StructureId);
        for (int i = 0; i < ownerPorts.Count; i++)
        {
            ConnectionPort port = ownerPorts[i];
            if (port.Type != PortType.BeltOut) continue;
            if (port.ConnectedSplineId > 0 && world.SplineBelts.TryGetValue(port.ConnectedSplineId, out SplineBelt? belt))
            {
                _outBeltsScratch.Add(belt);
            }
        }

        if (_outBeltsScratch.Count == 0) return false;

        for (int attempt = 0; attempt < _outBeltsScratch.Count; attempt++)
        {
            int idx = (_roundRobinIndex + attempt) % _outBeltsScratch.Count;
            if (_outBeltsScratch[idx].TryInsertAtEntry(item))
            {
                _roundRobinIndex = (idx + 1) % _outBeltsScratch.Count;
                return true;
            }
        }

        return false;
    }
}
