using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

/*
 * Represents a single item traveling along a SplineBelt at a given arc-length distance (meters).
 */
public struct SplineBeltItem
{
    public ItemId Item;
    public float Distance;
}

/*
 * Conveyor belt segment moving discrete items along a CubicHermiteSpline at 2.25 m/s.
 * Items are kept ordered front-to-back (index 0 is closest to the exit port) for clean backpressure.
 */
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

    /*
     * Creates a spline belt bound to a structure ID, Hermite curve, and entry/exit ConnectionPort IDs.
     */
    public SplineBelt(int structureId, CubicHermiteSpline spline, int fromPortId, int toPortId)
    {
        StructureId = structureId;
        Spline = spline;
        FromPortId = fromPortId;
        ToPortId = toPortId;
    }

    /*
     * Returns true if the belt entry (distance 0) has at least MinSpacingMeters clearance from the last item.
     */
    public bool CanAcceptAtEntry()
    {
        if (_items.Count == 0) return true;
        return _items[^1].Distance >= MinSpacingMeters;
    }

    /*
     * Inserts an item at distance 0 if the entry is clear. Returns true on success.
     */
    public bool TryInsertAtEntry(ItemId item)
    {
        if (item == ItemId.None || !CanAcceptAtEntry()) return false;
        _items.Add(new SplineBeltItem { Item = item, Distance = 0.0f });
        return true;
    }

    /*
     * Advances all items along the belt by SpeedMetersPerTick while enforcing MinSpacingMeters gaps.
     * Attempts to hand off the leading item (index 0) to ToPortId when it reaches the spline end.
     */
    public void StepTick(SimulationWorld world)
    {
        float len = Spline.TotalLength;

        for (int i = 0; i < _items.Count; i++)
        {
            SplineBeltItem slot = _items[i];
            // Clamp each item behind the item ahead of it so stalled belts queue cleanly without overlap.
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
                // Hold slightly short of the end port when downstream is full.
                nextDist = Math.Max(0.0f, len - 0.05f);
            }

            slot.Distance = nextDist;
            _items[i] = slot;
        }
    }

    /*
     * Empties all items from the belt into the supplied list (e.g. on demolish) and returns the count removed.
     */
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

    /*
     * Reverses belt flow direction in-place: flips the spline, swaps ports, and remaps item distances.
     */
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
