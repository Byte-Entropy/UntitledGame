using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Distinguishes whether a belt router splits one input across outputs or merges inputs.
 */
public enum RouterKind : byte
{
    Splitter = 0,
    Merger = 1
}

/*
 * Routes items from incoming spline belts onto outgoing belts using round-robin balancing.
 * Registered per Splitter/Merger structure and queried during SplineBelt tick handoffs.
 */
public sealed class BeltRouter
{
    public int StructureId { get; }
    public RouterKind Kind { get; }
    private int _roundRobinIndex;
    private readonly List<SplineBelt> _outBeltsScratch = new(4);

    /*
     * Initializes a belt router bound to a placed structure ID and splitter/merger role.
     */
    public BeltRouter(int structureId, RouterKind kind)
    {
        StructureId = structureId;
        Kind = kind;
    }

    /*
     * Attempts to push an incoming item onto the next available outgoing spline belt.
     * Returns true if accepted, advancing the round-robin cursor to balance load evenly.
     */
    public bool TryRouteItem(ItemId item, SimulationWorld world)
    {
        // Collect all currently connected outgoing belt splines into a reusable scratch buffer.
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

        // Probe outputs starting from _roundRobinIndex so items alternate across connected belts.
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
