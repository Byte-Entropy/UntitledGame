using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Defines the transport medium and flow direction of a structure's attachment port.
 */
public enum PortType : byte
{
    BeltIn = 0,
    BeltOut = 1,
    PipeIn = 2,
    PipeOut = 3,
    PipeBi = 4,
    Pole = 5
}

/*
 * Represents a world-space attachment point on a structure for spline belts, pipes, or poles.
 * Stores position, normalized outward tangent direction, and the currently linked spline ID.
 */
public sealed class ConnectionPort
{
    public int PortId { get; }
    public int OwnerStructureId { get; }
    public PortType Type { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }
    public float DirX { get; }
    public float DirY { get; }
    public float DirZ { get; }
    public int ConnectedSplineId { get; set; } = -1;

    /*
     * Creates a connection port at world coordinates (x, y, z) and normalizes its tangent vector.
     * Falls back to -Z if a zero-length direction is supplied.
     */
    public ConnectionPort(
        int portId,
        int ownerStructureId,
        PortType type,
        float x,
        float y,
        float z,
        float dirX,
        float dirY,
        float dirZ)
    {
        PortId = portId;
        OwnerStructureId = ownerStructureId;
        Type = type;
        X = x;
        Y = y;
        Z = z;
        // Normalize port tangent; default to -Z to avoid degenerate spline tangents.
        float len = MathF.Sqrt(dirX * dirX + dirY * dirY + dirZ * dirZ);
        if (len > 0.0001f)
        {
            DirX = dirX / len;
            DirY = dirY / len;
            DirZ = dirZ / len;
        }
        else
        {
            DirZ = -1.0f;
        }
    }
}

/*
 * Spatial and ownership index for all ConnectionPorts in the simulation world.
 * Supports fast per-structure lookup, pipe port iteration, and nearest-port snapping during placement.
 */
public sealed class PortRegistry
{
    private static readonly IReadOnlyList<ConnectionPort> EmptyPorts = Array.Empty<ConnectionPort>();

    private int _nextPortId = 1;
    private readonly Dictionary<int, ConnectionPort> _ports = new();
    private readonly Dictionary<int, List<ConnectionPort>> _portsByOwner = new();
    private readonly List<ConnectionPort> _pipeOutPorts = new();
    private readonly List<ConnectionPort> _pipeInPorts = new();

    public IReadOnlyDictionary<int, ConnectionPort> AllPorts => _ports;
    public IReadOnlyList<ConnectionPort> PipeOutPorts => _pipeOutPorts;
    public IReadOnlyList<ConnectionPort> PipeInPorts => _pipeInPorts;

    /*
     * Returns all connection ports owned by the specified structure ID, or an empty list if none.
     */
    public IReadOnlyList<ConnectionPort> GetPortsForOwner(int ownerStructureId) =>
        _portsByOwner.TryGetValue(ownerStructureId, out List<ConnectionPort>? list) ? list : EmptyPorts;

    /*
     * Allocates and registers a new ConnectionPort for a structure and indexes pipe ports for fast ticking.
     * Returns the newly created port instance.
     */
    public ConnectionPort RegisterPort(
        int ownerStructureId,
        PortType type,
        float x,
        float y,
        float z,
        float dirX,
        float dirY,
        float dirZ)
    {
        var port = new ConnectionPort(_nextPortId++, ownerStructureId, type, x, y, z, dirX, dirY, dirZ);
        _ports[port.PortId] = port;

        if (!_portsByOwner.TryGetValue(ownerStructureId, out List<ConnectionPort>? ownerList))
        {
            ownerList = new List<ConnectionPort>(4);
            _portsByOwner[ownerStructureId] = ownerList;
        }
        ownerList.Add(port);

        if (type == PortType.PipeOut) _pipeOutPorts.Add(port);
        else if (type == PortType.PipeIn) _pipeInPorts.Add(port);

        return port;
    }

    /*
     * Looks up a registered port by its unique PortId, returning null if not found.
     */
    public ConnectionPort? GetPort(int portId) => _ports.GetValueOrDefault(portId);

    /*
     * Removes all registered ports and resets the ID counter (used on world reset or load).
     */
    public void ClearAll()
    {
        _ports.Clear();
        _portsByOwner.Clear();
        _pipeOutPorts.Clear();
        _pipeInPorts.Clear();
        _nextPortId = 1;
    }

    /*
     * Removes all ports owned by a demolished structure from all lookup tables and cached pipe lists.
     */
    public void UnregisterPortsForStructure(int ownerStructureId)
    {
        if (!_portsByOwner.Remove(ownerStructureId, out List<ConnectionPort>? list)) return;

        for (int i = 0; i < list.Count; i++)
        {
            ConnectionPort p = list[i];
            _ports.Remove(p.PortId);
            if (p.Type == PortType.PipeOut) _pipeOutPorts.Remove(p);
            else if (p.Type == PortType.PipeIn) _pipeInPorts.Remove(p);
        }
    }

    /*
     * Finds the closest free, compatible port within maxRadius meters of (x, y, z).
     * Used by the build tool to snap belt/pipe spline endpoints to nearby machines and poles.
     */
    public ConnectionPort? FindNearestCompatiblePort(
        float x,
        float y,
        float z,
        bool isBelt,
        bool lookingForEnd,
        float maxRadius = 2.6f,
        int excludePortId = -1)
    {
        float bestDistSq = maxRadius * maxRadius;
        ConnectionPort? best = null;

        foreach (ConnectionPort p in _ports.Values)
        {
            if (p.PortId == excludePortId) continue;
            if (!IsPortCompatible(p.Type, isBelt, lookingForEnd)) continue;
            // Poles allow pass-through chaining, whereas machine/router ports accept only one spline.
            if (p.Type != PortType.Pole && p.ConnectedSplineId > 0) continue;

            float dx = p.X - x;
            float dy = p.Y - y;
            float dz = p.Z - z;
            float dSq = dx * dx + dy * dy + dz * dz;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = p;
            }
        }

        return best;
    }

    /*
     * Returns whether a port type can accept a belt (isBelt=true) or pipe (isBelt=false) connection.
     */
    public static bool IsPortCompatible(PortType type, bool isBelt, bool lookingForEnd)
    {
        if (type == PortType.Pole) return true;

        if (isBelt)
        {
            return type is PortType.BeltIn or PortType.BeltOut;
        }

        return type is PortType.PipeBi or PortType.PipeIn or PortType.PipeOut;
    }
}
