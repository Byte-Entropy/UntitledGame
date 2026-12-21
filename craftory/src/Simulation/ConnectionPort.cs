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
    private int _nextPortId = 1;
    private readonly Dictionary<int, ConnectionPort> _ports = new();

    public IReadOnlyDictionary<int, ConnectionPort> AllPorts => _ports;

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
        return port;
    }

    public ConnectionPort? GetPort(int portId) => _ports.GetValueOrDefault(portId);

    public void ClearAll()
    {
        _ports.Clear();
        _nextPortId = 1;
    }

    public void UnregisterPortsForStructure(int ownerStructureId)
    {
        var remove = new List<int>();
        foreach (ConnectionPort p in _ports.Values)
        {
            if (p.OwnerStructureId == ownerStructureId) remove.Add(p.PortId);
        }
        for (int i = 0; i < remove.Count; i++) _ports.Remove(remove[i]);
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
            return lookingForEnd
                ? type == PortType.BeltIn
                : type == PortType.BeltOut;
        }

        return type == PortType.PipeBi ||
               (lookingForEnd ? type == PortType.PipeIn : type == PortType.PipeOut);
    }
}
