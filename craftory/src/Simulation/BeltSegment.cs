using System;
using System.Collections.Generic;

namespace Craftory.Simulation;

public struct BeltItemSlot
{
    public ItemId Item;
    public int Progress;
}

public sealed class BeltSegment
{
    public const int MaxItemsPerTile = 3;
    public const int MinItemSpacing = 34;
    public const int SpeedPerTick = 5;

    public int StructureId { get; }
    public int GridX { get; }
    public int GridZ { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public int YawSteps { get; set; }
    public int BeltTurn { get; set; }
    public float SlopePitch { get; set; }

    public int NextBeltId { get; set; } = -1;
    public int TargetMachineId { get; set; } = -1;

    private readonly List<BeltItemSlot> _items = new(MaxItemsPerTile);
    public IReadOnlyList<BeltItemSlot> Items => _items;

    public BeltSegment(
        int structureId,
        int gridX,
        int gridZ,
        float worldX,
        float worldY,
        float worldZ,
        int yawSteps,
        int beltTurn,
        float slopePitch)
    {
        StructureId = structureId;
        GridX = gridX;
        GridZ = gridZ;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        YawSteps = ((yawSteps % 4) + 4) % 4;
        BeltTurn = beltTurn;
        SlopePitch = slopePitch;
    }

    public bool CanAcceptAtEntry()
    {
        if (_items.Count >= MaxItemsPerTile) return false;
        if (_items.Count == 0) return true;
        return _items[^1].Progress >= MinItemSpacing;
    }

    public bool TryInsertAtEntry(ItemId item)
    {
        if (item == ItemId.None || !CanAcceptAtEntry()) return false;
        _items.Add(new BeltItemSlot { Item = item, Progress = 0 });
        return true;
    }

    public void StepTick(
        Dictionary<int, BeltSegment> allBelts,
        Dictionary<int, FactoryMachine> allMachines)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            BeltItemSlot slot = _items[i];
            int maxAllowed = i == 0 ? 100 : Math.Max(0, _items[i - 1].Progress - MinItemSpacing);
            int nextProg = Math.Min(maxAllowed, slot.Progress + SpeedPerTick);

            if (i == 0 && nextProg >= 100)
            {
                if (TryHandOff(slot.Item, allBelts, allMachines))
                {
                    _items.RemoveAt(0);
                    i--;
                    continue;
                }
                nextProg = 99;
            }

            slot.Progress = nextProg;
            _items[i] = slot;
        }
    }

    private bool TryHandOff(
        ItemId item,
        Dictionary<int, BeltSegment> allBelts,
        Dictionary<int, FactoryMachine> allMachines)
    {
        if (NextBeltId > 0 && allBelts.TryGetValue(NextBeltId, out BeltSegment? nextBelt))
        {
            return nextBelt.TryInsertAtEntry(item);
        }

        if (TargetMachineId > 0 && allMachines.TryGetValue(TargetMachineId, out FactoryMachine? machine))
        {
            return machine.TryInsertItem(item);
        }

        return false;
    }

    public (int dx, int dz) GetOutOffset()
    {
        int outYaw = BeltTurn == 0
            ? YawSteps
            : (YawSteps + (BeltTurn > 0 ? 3 : 1)) % 4;

        return ((outYaw % 4 + 4) % 4) switch
        {
            0 => (0, -1),
            1 => (-1, 0),
            2 => (0, 1),
            3 => (1, 0),
            _ => (0, -1)
        };
    }
}
