using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public struct SplineBeltItem
{
    public ItemId Item;
    public float Distance;
}

public sealed class SplineBelt
{
    public const float SpeedMetersPerTick = 2.25f / SimulationWorld.TicksPerSecond;
    public const float MinSpacingMeters = 0.65f;

    public int StructureId { get; }
    public CubicHermiteSpline Spline { get; set; }
    public int FromPortId { get; set; }
    public int ToPortId { get; set; }

    private readonly List<SplineBeltItem> _items = new();
    public IReadOnlyList<SplineBeltItem> Items => _items;

    public SplineBelt(int structureId, CubicHermiteSpline spline, int fromPortId, int toPortId)
    {
        StructureId = structureId;
        Spline = spline;
        FromPortId = fromPortId;
        ToPortId = toPortId;
    }

    public bool CanAcceptAtEntry()
    {
        if (_items.Count == 0) return true;
        return _items[^1].Distance >= MinSpacingMeters;
    }

    public bool TryInsertAtEntry(ItemId item)
    {
        if (item == ItemId.None || !CanAcceptAtEntry()) return false;
        _items.Add(new SplineBeltItem { Item = item, Distance = 0.0f });
        return true;
    }

    public void StepTick(SimulationWorld world)
    {
        float len = Spline.TotalLength;

        for (int i = 0; i < _items.Count; i++)
        {
            SplineBeltItem slot = _items[i];
            float maxDist = i == 0 ? len : Math.Max(0.0f, _items[i - 1].Distance - MinSpacingMeters);
            float nextDist = Math.Min(maxDist, slot.Distance + SpeedMetersPerTick);

            if (i == 0 && nextDist >= len - 0.01f)
            {
                if (world.TryDeliverFromPort(ToPortId, StructureId, slot.Item))
                {
                    _items.RemoveAt(0);
                    i--;
                    continue;
                }
                nextDist = Math.Max(0.0f, len - 0.05f);
            }

            slot.Distance = nextDist;
            _items[i] = slot;
        }
    }

    public int ClearItems(List<ItemId> collected)
    {
        int count = _items.Count;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Item != ItemId.None) collected.Add(_items[i].Item);
        }
        _items.Clear();
        return count;
    }

    public void ReverseInPlace()
    {
        float len = Spline.TotalLength;
        Spline = Spline.Reversed();
        (FromPortId, ToPortId) = (ToPortId, FromPortId);

        _items.Reverse();
        for (int i = 0; i < _items.Count; i++)
        {
            SplineBeltItem s = _items[i];
            s.Distance = Math.Clamp(len - s.Distance, 0.0f, len);
            _items[i] = s;
        }
    }
}
