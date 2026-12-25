using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * BuildController.Persistence.cs
 * Handles clearing placed world objects and serializing/deserializing all structures,
 * spline belts/pipes, and machine states to and from CraftorySaveData.
 */
public partial class BuildController
{
    /*
     * Resets all placed factory structures and simulation state for a clean load or new game:
     * cancels any active build anchor, exits dismantle mode, frees placed scene nodes,
     * resets _nextId to 1, and clears SimulationWorld. Called by SaveManager.
     */
    public void ClearAllPlaced()
    {
        // Abort active placement/dismantle UI states before tearing down scene nodes.
        CancelAnchor();
        ExitDismantleMode();
        // QueueFree every placed 3D structure/spline node and wipe the lookup map.
        foreach (var entry in _placed.Values)
        {
            if (IsInstanceValid(entry.node)) entry.node.QueueFree();
        }
        _placed.Clear();
        // Reset monotonic structure IDs and clear all machines/belts/pipes/ports in SimulationWorld.
        _nextId = 1;
        _simRunner?.World.ClearAllFactoryState();
    }

    /*
     * Serializes every placed structure, spline belt/pipe (with Hermite control points and fluid fill),
     * and FactoryMachine internal buffer/recipe/clock state into CraftorySaveData. Called by SaveManager.
     */
    public void ExportToSave(CraftorySaveData save)
    {
        save.Structures.Clear();
        save.Splines.Clear();
        save.Machines.Clear();

        foreach (var kvp in _placed)
        {
            PlacedStructure ps = kvp.Value.data;
            Node3D node = kvp.Value.node;
            if (!IsInstanceValid(node)) continue;

            if (PlacedStructure.IsSplineType(ps.Type))
            {
                CubicHermiteSpline? sp = null;
                ItemId pFluid = ItemId.None;
                float pFill = 0.0f;

                if (ps.Type == StructureType.Belt && _simRunner != null && _simRunner.World.SplineBelts.TryGetValue(ps.Id, out SplineBelt? b))
                {
                    sp = b.Spline;
                }
                else if (ps.Type == StructureType.FluidPipe && _simRunner != null && _simRunner.World.SplinePipes.TryGetValue(ps.Id, out SplinePipe? p))
                {
                    sp = p.Spline;
                    pFluid = p.Fluid;
                    pFill = p.FillRatio;
                }

                if (sp != null)
                {
                    save.Splines.Add(new SavedSpline
                    {
                        Id = ps.Id,
                        Type = ps.Type.ToString(),
                        P0x = sp.P0x, P0y = sp.P0y, P0z = sp.P0z,
                        P1x = sp.P1x, P1y = sp.P1y, P1z = sp.P1z,
                        T0x = sp.T0x, T0y = sp.T0y, T0z = sp.T0z,
                        T1x = sp.T1x, T1y = sp.T1y, T1z = sp.T1z,
                        PipeFluid = pFluid.ToString(),
                        PipeFill = pFill
                    });
                }
                continue;
            }

            save.Structures.Add(new SavedStructure
            {
                Id = ps.Id,
                Type = ps.Type.ToString(),
                X = node.GlobalPosition.X,
                Y = node.GlobalPosition.Y,
                Z = node.GlobalPosition.Z,
                GridX = ps.GridX,
                GridZ = ps.GridZ,
                YawSteps = ps.YawSteps,
                ExactYaw = node.Rotation.Y
            });
        }

        if (_simRunner != null)
        {
            foreach (FactoryMachine m in _simRunner.World.Machines.Values)
            {
                var sm = new SavedMachine
                {
                    StructureId = m.StructureId,
                    SelectedRecipeId = m.SelectedRecipeId,
                    FuelCount = m.FuelCount,
                    SlagCount = m.SlagCount,
                    OutputItem = m.OutputItem.ToString(),
                    OutputCount = m.OutputCount,
                    FluidInputItem = m.FluidInputItem.ToString(),
                    FluidInputLevel = m.FluidInputLevel,
                    StoredFluid = m.StoredFluid.ToString(),
                    FluidStorageLevel = m.FluidStorageLevel,
                    BoilerPressure = m.BoilerPressure,
                    ClockScale = m.ClockScale
                };
                foreach (var buf in m.InputBuffers)
                {
                    if (buf.Value > 0) sm.InputBuffers[buf.Key.ToString()] = buf.Value;
                }
                save.Machines.Add(sm);
            }
        }
    }

    /*
     * Reconstructs the entire factory from CraftorySaveData: clears existing state, respawns structures
     * (building an old-to-new ID map), reconnects spline curves to nearest ports, and restores machine buffers.
     */
    public void ImportFromSave(CraftorySaveData save)
    {
        ClearAllPlaced();

        var oldToNewId = new Dictionary<int, int>();

        for (int i = 0; i < save.Structures.Count; i++)
        {
            SavedStructure ss = save.Structures[i];
            if (!Enum.TryParse(ss.Type, out StructureType stType)) continue;
            var cand = new PlacementCandidate
            {
                WorldPos = new Vector3(ss.X, ss.Y, ss.Z),
                GridX = ss.GridX,
                GridZ = ss.GridZ,
                BaseY = ss.Y,
                YawSteps = ss.YawSteps,
                Valid = true
            };

            StructureType prev = _selectedType;
            _selectedType = stType;
            int assignedId = _nextId;
            SpawnStructure(cand);
            _selectedType = prev;

            if (_placed.TryGetValue(assignedId, out var entry))
            {
                entry.node.Rotation = new Vector3(0.0f, ss.ExactYaw, 0.0f);
                oldToNewId[ss.Id] = assignedId;
            }
        }

        for (int i = 0; i < save.Splines.Count; i++)
        {
            SavedSpline sp = save.Splines[i];
            if (!Enum.TryParse(sp.Type, out StructureType stType)) continue;
            var curve = new CubicHermiteSpline(
                sp.P0x, sp.P0y, sp.P0z,
                sp.T0x, sp.T0y, sp.T0z,
                sp.P1x, sp.P1y, sp.P1z,
                sp.T1x, sp.T1y, sp.T1z);

            bool isBelt = stType == StructureType.Belt;
            int p0 = FindClosestPortId(new Vector3(sp.P0x, sp.P0y, sp.P0z), isBelt);
            int p1 = FindClosestPortId(new Vector3(sp.P1x, sp.P1y, sp.P1z), isBelt);
            int assignedId = _nextId;
            SpawnSplineStructure(stType, curve, p0, p1);

            if (!isBelt && _simRunner != null && _simRunner.World.SplinePipes.TryGetValue(assignedId, out SplinePipe? pipe))
            {
                if (Enum.TryParse(sp.PipeFluid, out ItemId fid)) pipe.Fluid = fid;
                pipe.FillRatio = sp.PipeFill;
            }
        }

        if (_simRunner != null)
        {
            for (int i = 0; i < save.Machines.Count; i++)
            {
                SavedMachine sm = save.Machines[i];
                if (!oldToNewId.TryGetValue(sm.StructureId, out int newId)) continue;
                if (!_simRunner.World.Machines.TryGetValue(newId, out FactoryMachine? m)) continue;

                var inBufs = new Dictionary<ItemId, int>();
                foreach (var kvp in sm.InputBuffers)
                {
                    if (Enum.TryParse(kvp.Key, out ItemId id)) inBufs[id] = kvp.Value;
                }

                Enum.TryParse(sm.OutputItem, out ItemId outItem);
                Enum.TryParse(sm.FluidInputItem, out ItemId fluidIn);
                Enum.TryParse(sm.StoredFluid, out ItemId storedFluid);

                m.RestoreState(
                    sm.SelectedRecipeId,
                    inBufs,
                    sm.FuelCount,
                    sm.SlagCount,
                    outItem,
                    sm.OutputCount,
                    fluidIn,
                    sm.FluidInputLevel,
                    storedFluid,
                    sm.FluidStorageLevel,
                    sm.BoilerPressure,
                    sm.ClockScale);
            }
        }
    }

    /*
     * Searches SimulationWorld.Ports for the closest compatible belt or pipe port within 2.25m of pos
     * so loaded spline endpoints reconnect cleanly to their parent machines/poles.
     */
    private int FindClosestPortId(Vector3 pos, bool isBelt)
    {
        if (_simRunner == null) return -1;
        int bestId = -1;
        float bestDistSq = 2.25f * 2.25f;

        foreach (ConnectionPort p in _simRunner.World.Ports.AllPorts.Values)
        {
            bool compat = isBelt
                ? p.Type is PortType.BeltIn or PortType.BeltOut or PortType.Pole
                : p.Type is PortType.PipeIn or PortType.PipeOut or PortType.PipeBi or PortType.Pole;
            if (!compat) continue;

            float dSq = new Vector3(p.X, p.Y, p.Z).DistanceSquaredTo(pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestId = p.PortId;
            }
        }
        return bestId;
    }

}
