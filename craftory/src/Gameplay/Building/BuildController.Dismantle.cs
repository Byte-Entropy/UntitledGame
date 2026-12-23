using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * BuildController.Dismantle.cs
 * Handles dismantle mode ([X]): hold-to-remove progress, [Ctrl] multi-selection,
 * [G] type filtering, highlight overlays, simulation unregistration, and 100% refunds.
 */
public partial class BuildController
{
    /*
     * Leaves dismantle mode, clears the type filter and multi-selection set, resets the hold timer,
     * and strips orange highlight overlays from all previously highlighted structures.
     */
    private void ExitDismantleMode()
    {
        _isDismantleMode = false;
        _dismantleFilter = null;
        _dismantleSelection.Clear();
        _dismantleHoldTimer = 0.0f;
        ClearDismantleHighlights();
    }

    /*
     * Toggles the dismantle type filter ([G]) to match the hovered structure's type (pruning
     * mismatched items from the current multi-selection), or clears the filter if already set.
     */
    private void ToggleDismantleFilter()
    {
        if (_hoveredStructureId > 0 && _placed.TryGetValue(_hoveredStructureId, out var entry))
        {
            if (_dismantleFilter == entry.data.Type)
            {
                _dismantleFilter = null;
                ActionToast?.Invoke("Dismantle Filter: Off");
            }
            else
            {
                _dismantleFilter = entry.data.Type;
                _dismantleSelection.RemoveWhere(id => !_placed.TryGetValue(id, out var e) || e.data.Type != _dismantleFilter.Value);
                ActionToast?.Invoke($"Dismantle Filter: {PlacedStructure.GetDisplayName(_dismantleFilter.Value)}");
            }
        }
        else if (_dismantleFilter.HasValue)
        {
            _dismantleFilter = null;
            ActionToast?.Invoke("Dismantle Filter: Off");
        }
    }

    /*
     * Returns true if structureId exists in _placed and matches the active _dismantleFilter (if any).
     */
    private bool PassesDismantleFilter(int structureId)
    {
        if (!_placed.TryGetValue(structureId, out var entry)) return false;
        return !_dismantleFilter.HasValue || entry.data.Type == _dismantleFilter.Value;
    }

    /*
     * Per-frame dismantle loop: raycasts for hovered structures, adds up to 30 targets when holding Ctrl,
     * updates orange highlight overlays, and triggers ExecuteDismantle after holding LMB for 2.0s.
     */
    private void UpdateDismantleMode(float dt)
    {
        Camera3D cam = _player!.ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * BuildReach;
        var query = PreparePlayerRay(origin, end);

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _hoveredStructureId = -1;
        if (hit.Count > 0 && hit[ColliderKey].AsGodotObject() is Node colNode && colNode.HasMeta(StructureIdMeta))
        {
            int sid = colNode.GetMeta(StructureIdMeta).AsInt32();
            if (_placed.ContainsKey(sid)) _hoveredStructureId = sid;
        }

        if (Input.IsKeyPressed(Key.Ctrl) && _hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId))
        {
            if (_dismantleSelection.Count < 30) _dismantleSelection.Add(_hoveredStructureId);
        }

        var activeHighlights = new HashSet<int>();
        foreach (int id in _dismantleSelection)
        {
            if (_placed.ContainsKey(id)) activeHighlights.Add(id);
        }
        if (_hoveredStructureId > 0 && PassesDismantleFilter(_hoveredStructureId))
        {
            activeHighlights.Add(_hoveredStructureId);
        }

        ApplyDismantleHighlights(activeHighlights);

        if (Input.IsMouseButtonPressed(MouseButton.Left) && activeHighlights.Count > 0)
        {
            _dismantleHoldTimer += dt;
            if (_dismantleHoldTimer >= DismantleDuration)
            {
                ExecuteDismantle(activeHighlights);
                _dismantleHoldTimer = 0.0f;
            }
        }
        else
        {
            _dismantleHoldTimer = 0.0f;
        }
    }

    /*
     * Removes every targeted structure/spline from the scene tree, unregisters its simulation
     * entity & ports from SimulationWorld, and refunds 100% of its build cost to the player.
     */
    private void ExecuteDismantle(HashSet<int> targets)
    {
        int removedCount = 0;

        foreach (int id in targets)
        {
            if (!_placed.TryGetValue(id, out var entry)) continue;
            RefundBuildCost(entry.data.Type);
            UnregisterSimulationEntity(entry.data);
            entry.node.QueueFree();
            _placed.Remove(id);
            removedCount++;
        }

        _dismantleSelection.Clear();
        _highlightedIds.Clear();
        _hoveredStructureId = -1;

        if (removedCount > 0)
        {
            ActionToast?.Invoke($"Dismantled {removedCount} structure{(removedCount == 1 ? "" : "s")}");
        }
    }

    /*
     * Unregisters a dismantled structure's machine/router/spline and ConnectionPorts from
     * SimulationWorld and stops its visual tracking & audio loop in FactoryVisualManager.
     */
    private void UnregisterSimulationEntity(PlacedStructure data)
    {
        if (_simRunner == null) return;

        _simRunner.World.Ports.UnregisterPortsForStructure(data.Id);
        if (data.Type == StructureType.Belt) _simRunner.World.UnregisterSplineBelt(data.Id);
        else if (data.Type == StructureType.FluidPipe)
        {
            _simRunner.World.UnregisterSplinePipe(data.Id);
            _factoryVisuals?.UntrackPipeVisual(data.Id);
        }
        else if (data.Type == StructureType.Splitter || data.Type == StructureType.Merger)
        {
            _simRunner.World.UnregisterRouter(data.Id);
        }
        else if (PlacedStructure.IsMachine(data.Type))
        {
            _simRunner.World.UnregisterMachine(data.Id);
            _factoryVisuals?.UntrackMachineVisual(data.Id);
        }
    }

    /*
     * Diffs desired highlight IDs against _highlightedIds and toggles MaterialOverlay only on changed nodes.
     */
    private void ApplyDismantleHighlights(HashSet<int> desired)
    {
        foreach (int oldId in _highlightedIds)
        {
            if (!desired.Contains(oldId) && _placed.TryGetValue(oldId, out var oldEntry))
                SetNodeHighlight(oldEntry.node, false);
        }
        foreach (int id in desired)
        {
            if (!_highlightedIds.Contains(id) && _placed.TryGetValue(id, out var entry))
                SetNodeHighlight(entry.node, true);
        }
        _highlightedIds.Clear();
        foreach (int id in desired) _highlightedIds.Add(id);
    }

    /*
     * Removes dismantle highlight overlays from every currently highlighted structure and clears _highlightedIds.
     */
    private void ClearDismantleHighlights()
    {
        if (_highlightedIds.Count == 0) return;
        foreach (int id in _highlightedIds)
        {
            if (_placed.TryGetValue(id, out var entry)) SetNodeHighlight(entry.node, false);
        }
        _highlightedIds.Clear();
    }

    /*
     * Applies or clears _dismantleHighlightMaterial as MaterialOverlay on a structure's direct and nested MeshInstance3Ds.
     */
    private void SetNodeHighlight(Node3D structureNode, bool on)
    {
        foreach (Node child in structureNode.GetChildren())
        {
            if (child is MeshInstance3D mesh) mesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
            else if (child is Node3D sub)
            {
                foreach (Node grand in sub.GetChildren())
                {
                    if (grand is MeshInstance3D gMesh) gMesh.MaterialOverlay = on ? _dismantleHighlightMaterial : null;
                }
            }
        }
    }

}
