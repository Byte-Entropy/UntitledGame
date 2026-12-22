using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public enum PortType : byte
{
    BeltIn = 0,
    BeltOut = 1,
    PipeIn = 2,
    PipeOut = 3,
    PipeBi = 4,
    Pole = 5
}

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

    public IReadOnlyList<ConnectionPort> GetPortsForOwner(int ownerStructureId) =>
        _portsByOwner.TryGetValue(ownerStructureId, out List<ConnectionPort>? list) ? list : EmptyPorts;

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

    public ConnectionPort? GetPort(int portId) => _ports.GetValueOrDefault(portId);

    public void ClearAll()
    {
        _ports.Clear();
        _portsByOwner.Clear();
        _pipeOutPorts.Clear();
        _pipeInPorts.Clear();
        _nextPortId = 1;
    }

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
