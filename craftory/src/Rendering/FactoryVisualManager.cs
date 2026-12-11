using System.Collections.Generic;
using Craftory.Rendering.Items;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public partial class FactoryVisualManager : Node3D
{
    [Export] public NodePath? SimulationPath { get; set; }
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public float AnimateLodDistance { get; set; } = 55.0f;
    [Export] public float VisualCullDistance { get; set; } = 145.0f;
    [Export] public float BeltItemRenderDistance { get; set; } = 110.0f;

    private const int MaxInstancesPerSilhouette = 2048;

    private SimulationRunner? _simRunner;
    private Node3D? _player;

    private readonly MultiMesh[] _itemMultiMeshes = new MultiMesh[5];
    private readonly List<(Transform3D xform, Color color)>[] _itemScratch = new List<(Transform3D, Color)>[5];

    private readonly Dictionary<int, Node3D> _machineNodes = new();
    private readonly Dictionary<int, Node3D> _pipeNodes = new();
    private float _animTime;

    public override void _Ready()
    {
        if (SimulationPath != null && !SimulationPath.IsEmpty)
            _simRunner = GetNodeOrNull<SimulationRunner>(SimulationPath);
        if (PlayerPath != null && !PlayerPath.IsEmpty)
            _player = GetNodeOrNull<Node3D>(PlayerPath);

        var worldShader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        var sharedItemMat = new ShaderMaterial { Shader = worldShader };

        for (int i = 0; i < 5; i++)
        {
            _itemScratch[i] = new List<(Transform3D, Color)>(256);

            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = ItemMeshFactory.BuildItemMesh((ItemSilhouette)i),
                InstanceCount = MaxInstancesPerSilhouette,
                VisibleInstanceCount = 0
            };
            _itemMultiMeshes[i] = mm;

            AddChild(new MultiMeshInstance3D
            {
                Name = $"BeltItems_{(ItemSilhouette)i}",
                Multimesh = mm,
                MaterialOverride = sharedItemMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    public void TrackMachineVisual(int structureId, Node3D node) => _machineNodes[structureId] = node;

    public void UntrackMachineVisual(int structureId) => _machineNodes.Remove(structureId);

    public void TrackPipeVisual(int structureId, Node3D node) => _pipeNodes[structureId] = node;

    public void UntrackPipeVisual(int structureId) => _pipeNodes.Remove(structureId);

    public override void _Process(double delta)
    {
        if (_simRunner == null) return;

        float dt = (float)delta;
        _animTime += dt;

        Vector3 focus = _player != null ? _player.GlobalPosition : Vector3.Zero;

        UpdateMachineLodAndAnimations(dt, focus);
        UpdatePipeIndicators(focus);
        RenderBeltItems(focus);
    }

    private void UpdateMachineLodAndAnimations(float dt, Vector3 focus)
    {
        float animDistSq = AnimateLodDistance * AnimateLodDistance;
        float cullDistSq = VisualCullDistance * VisualCullDistance;

        foreach (var kvp in _machineNodes)
        {
            if (!_simRunner!.World.Machines.TryGetValue(kvp.Key, out FactoryMachine? m)) continue;
            Node3D node = kvp.Value;
            if (!IsInstanceValid(node)) continue;

            float distSq = node.GlobalPosition.DistanceSquaredTo(focus);
            bool visible = distSq <= cullDistSq;
            if (node.Visible != visible) node.Visible = visible;
            if (!visible) continue;

            if (distSq > animDistSq) continue;

            bool working = m.State == MachineState.Working;
            AnimateMachineNode(node, m, working, dt);
        }
    }

    private void AnimateMachineNode(Node3D root, FactoryMachine m, bool working, float dt)
    {
        Node3D? visual = root.GetNodeOrNull<Node3D>("MachineVisual");
        if (visual == null) return;

        switch (m.Kind)
        {
            case MachineKind.SteamMiner:
                if (working)
                {
                    if (visual.GetNodeOrNull<Node3D>("Piston") is Node3D piston)
                    {
                        Vector3 p = piston.Position;
                        p.Y = 1.50f + Mathf.Sin(_animTime * 9.0f) * 0.16f;
                        piston.Position = p;
                        piston.GetNodeOrNull<Node3D>("DrillHead")?.RotateY(6.0f * dt);
                    }
                    visual.GetNodeOrNull<Node3D>("Flywheel")?.RotateX(5.5f * dt);
                }
                break;

            case MachineKind.ElectricMiner:
                if (working)
                {
                    visual.GetNodeOrNull<Node3D>("RotaryDrill")?.RotateY(9.0f * dt);
                }
                break;

            case MachineKind.LaserOpticMiner:
                if (visual.GetNodeOrNull<MeshInstance3D>("LaserBeam") is MeshInstance3D beam)
                {
                    beam.Visible = working;
                    if (working)
                    {
                        float s = 0.92f + Mathf.Sin(_animTime * 18.0f) * 0.12f;
                        beam.Scale = new Vector3(s, 1.0f, s);
                    }
                }
                break;

            case MachineKind.WaterBoiler:
                if (visual.GetNodeOrNull<Node3D>("PressureNeedle") is Node3D needle)
                {
                    float targetAngle = Mathf.Lerp(0.95f, -0.95f, m.BoilerPressure);
                    needle.Rotation = new Vector3(0.0f, 0.0f, targetAngle);
                }
                break;

            case MachineKind.PcbAssembler:
                if (working && visual.GetNodeOrNull<Node3D>("SolderArm") is Node3D arm)
                {
                    arm.Rotation = new Vector3(0.0f, Mathf.Sin(_animTime * 3.5f) * 0.45f, 0.0f);
                }
                break;

            case MachineKind.ManualBloomery:
            case MachineKind.Smelter:
                if (visual.GetNodeOrNull<MeshInstance3D>("FireboxEmissive") is MeshInstance3D glow)
                {
                    glow.Visible = working || m.FuelCount > 0;
                }
                break;
        }
    }

    private void UpdatePipeIndicators(Vector3 focus)
    {
        float cullDistSq = VisualCullDistance * VisualCullDistance;

        foreach (var kvp in _pipeNodes)
        {
            if (!_simRunner!.World.Pipes.TryGetValue(kvp.Key, out PipeSegment? p)) continue;
            Node3D node = kvp.Value;
            if (!IsInstanceValid(node)) continue;

            float distSq = node.GlobalPosition.DistanceSquaredTo(focus);
            bool visible = distSq <= cullDistSq;
            if (node.Visible != visible) node.Visible = visible;
            if (!visible) continue;

            var indicator = node.GetNodeOrNull<MeshInstance3D>("PipeVisual/FluidLevelMesh");
            if (indicator == null) continue;

            bool hasFluid = p.Fluid != ItemId.None && p.FillRatio > 0.02f;
            indicator.Visible = hasFluid;
            if (hasFluid && indicator.MaterialOverride is StandardMaterial3D mat)
            {
                var (r, g, b) = ItemCatalog.GetColorRgb(p.Fluid);
                mat.AlbedoColor = new Color(r, g, b, 0.45f + p.FillRatio * 0.45f);
                mat.Emission = new Color(r, g, b);
            }
        }
    }

    private void RenderBeltItems(Vector3 focus)
    {
        for (int i = 0; i < 5; i++) _itemScratch[i].Clear();

        float maxDistSq = BeltItemRenderDistance * BeltItemRenderDistance;

        foreach (BeltSegment belt in _simRunner!.World.Belts.Values)
        {
            if (belt.Items.Count == 0) continue;

            Vector3 beltPos = new(belt.WorldX, belt.WorldY, belt.WorldZ);
            if (beltPos.DistanceSquaredTo(focus) > maxDistSq) continue;

            Basis rot = Basis.FromEuler(new Vector3(belt.SlopePitch, belt.YawSteps * Mathf.Pi * 0.5f, 0.0f));

            for (int i = 0; i < belt.Items.Count; i++)
            {
                BeltItemSlot slot = belt.Items[i];
                float t = slot.Progress / 100.0f;
                Vector3 localPos = new(0.0f, 0.24f, Mathf.Lerp(1.15f, -1.15f, t));
                Vector3 worldPos = beltPos + rot * localPos;

                int kindIdx = (int)ItemCatalog.GetMeshKind(slot.Item);
                var (r, g, b) = ItemCatalog.GetColorRgb(slot.Item);
                _itemScratch[kindIdx].Add((new Transform3D(rot, worldPos), new Color(r, g, b)));
            }
        }

        for (int i = 0; i < 5; i++)
        {
            var list = _itemScratch[i];
            int count = Mathf.Min(list.Count, MaxInstancesPerSilhouette);
            MultiMesh mm = _itemMultiMeshes[i];
            mm.VisibleInstanceCount = count;

            for (int j = 0; j < count; j++)
            {
                mm.SetInstanceTransform(j, list[j].xform);
                mm.SetInstanceColor(j, list[j].color);
            }
        }
    }
}
