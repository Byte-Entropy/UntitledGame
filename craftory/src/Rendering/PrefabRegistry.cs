using System.Collections.Generic;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class PrefabRegistry
{
    private static readonly Dictionary<ItemSilhouette, ArrayMesh> _itemMeshes = new();
    private static readonly Dictionary<StructureType, ArrayMesh> _structureMeshes = new();
    private static readonly Dictionary<StructureType, PackedScene> _prefabScenes = new();

    public static ArrayMesh GetItemMesh(ItemSilhouette silhouette)
    {
        if (_itemMeshes.TryGetValue(silhouette, out ArrayMesh? cached)) return cached;

        string path = $"res://assets/baked/items/{silhouette}.res";
        ArrayMesh mesh = ResourceLoader.Exists(path)
            ? GD.Load<ArrayMesh>(path)
            : ItemMeshFactory.BuildItemMesh(silhouette);

        _itemMeshes[silhouette] = mesh;
        return mesh;
    }

    public static ArrayMesh GetStructureMesh(StructureType type)
    {
        if (_structureMeshes.TryGetValue(type, out ArrayMesh? cached)) return cached;

        string path = $"res://assets/baked/structures/{type}.res";
        ArrayMesh mesh = ResourceLoader.Exists(path)
            ? GD.Load<ArrayMesh>(path)
            : StructureMeshFactory.BuildStructureMesh(type);

        _structureMeshes[type] = mesh;
        return mesh;
    }

    public static Node3D InstantiatePrefab(StructureType type, Material? metalMat, Material? worldMat)
    {
        string path = $"res://assets/baked/machines/{type}.scn";
        if (!_prefabScenes.TryGetValue(type, out PackedScene? packed) && ResourceLoader.Exists(path))
        {
            packed = GD.Load<PackedScene>(path);
            if (packed != null) _prefabScenes[type] = packed;
        }

        if (packed != null)
        {
            return packed.Instantiate<Node3D>();
        }

        return BuildPrefabInstance(type, metalMat, worldMat);
    }

    public static Node3D BuildPrefabInstance(StructureType type, Material? metalMat, Material? worldMat)
    {
        Node3D visual = type switch
        {
            StructureType.Splitter => RoutingStructuresFactory.CreateSplitter(metalMat),
            StructureType.Merger => RoutingStructuresFactory.CreateMerger(metalMat),
            StructureType.PipeJunction => RoutingStructuresFactory.CreatePipeJunction(metalMat),
            StructureType.SupportPole => RoutingStructuresFactory.CreateSupportPole(1.36f, metalMat),
            StructureType.ManualBloomery => ManualBloomeryFactory.CreateManualBloomery(worldMat),
            StructureType.WaterBoiler => WaterBoilerFactory.CreateWaterBoiler(metalMat),
            StructureType.SteamMiner => MinerMeshFactory.CreateSteamMiner(metalMat),
            StructureType.ElectricMiner => MinerMeshFactory.CreateElectricMiner(metalMat),
            StructureType.LaserOpticMiner => MinerMeshFactory.CreateLaserOpticMiner(metalMat),
            StructureType.Smelter => ProcessingMachineFactory.CreateSmelter(metalMat),
            StructureType.ChemicalReactor => ProcessingMachineFactory.CreateChemicalReactor(metalMat),
            StructureType.PcbAssembler => ProcessingMachineFactory.CreatePcbAssembler(metalMat),
            StructureType.SteamTurbine => PowerStructuresFactory.CreateSteamTurbine(metalMat),
            StructureType.PowerPylon => PowerStructuresFactory.CreatePowerPylon(metalMat),
            StructureType.LaserRelay => PowerStructuresFactory.CreateLaserRelay(metalMat),
            StructureType.PortalGate => PowerStructuresFactory.CreatePortalGate(metalMat),
            StructureType.WaterPump => WaterBoilerFactory.CreateWaterPump(metalMat),
            StructureType.WaterTower => WaterBoilerFactory.CreateWaterTower(metalMat),
            _ => RoutingStructuresFactory.CreateSupportPole(1.15f, metalMat)
        };

        visual.Name = "MachineVisual";
        AttachPortMarkers(visual, type);
        AttachChimneySteamPuffs(visual, type);
        AttachStatusLight(visual, type);
        return visual;
    }

    private static void AttachStatusLight(Node3D root, StructureType type)
    {
        if (!PlacedStructure.IsMachine(type)) return;

        float y = type switch
        {
            StructureType.WaterTower => 8.75f,
            StructureType.PowerPylon => 5.35f,
            StructureType.LaserRelay => 4.25f,
            StructureType.PortalGate => 4.05f,
            StructureType.ChemicalReactor => 4.85f,
            StructureType.SteamMiner or StructureType.ElectricMiner or StructureType.LaserOpticMiner => 3.55f,
            StructureType.WaterBoiler => 2.45f,
            StructureType.WaterPump => 2.45f,
            _ => 2.65f
        };

        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.4f, 0.44f, 0.46f),
            EmissionEnabled = true,
            Emission = new Color(0.4f, 0.44f, 0.46f),
            EmissionEnergyMultiplier = 2.0f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        root.AddChild(new MeshInstance3D
        {
            Name = "StatusLight",
            Position = new Vector3(0.0f, y, 0.0f),
            Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.24f, 0.24f) },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static void AttachChimneySteamPuffs(Node3D root, StructureType type)
    {
        Vector3? chimneyTop = type switch
        {
            StructureType.WaterBoiler => new Vector3(0.0f, 4.22f, 0.82f),
            StructureType.ManualBloomery => new Vector3(0.0f, 3.65f, 0.0f),
            StructureType.Smelter => new Vector3(-0.95f, 5.05f, 0.65f),
            StructureType.SteamTurbine => new Vector3(0.0f, 3.30f, -0.55f),
            _ => null
        };
        if (!chimneyTop.HasValue) return;

        var puffs = new Node3D
        {
            Name = "ChimneySteamPuffs",
            Position = chimneyTop.Value,
            Visible = false
        };
        var mat = MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.86f, 0.90f, 0.92f), 0.75f, 0.52f);

        for (int i = 0; i < 3; i++)
        {
            float r = 0.24f + i * 0.10f;
            var st = MeshBuilderUtil.BeginFlatMesh();
            MeshBuilderUtil.AddBox(st, Vector3.Zero, new Vector3(r * 2.0f, r * 1.5f, r * 2.0f), new Color(0.90f, 0.93f, 0.95f));
            puffs.AddChild(new MeshInstance3D
            {
                Name = $"Puff_{i}",
                Position = new Vector3(0.0f, i * 0.75f, 0.0f),
                Mesh = st.Commit(),
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        root.AddChild(puffs);
    }

    private static void AttachPortMarkers(Node3D root, StructureType type)
    {
        switch (type)
        {
            case StructureType.Splitter:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.34f, 1.05f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.34f, -1.05f), 0.0f);
                AddPort(root, "Port_BeltOut_1", new Vector3(-1.05f, 0.34f, 0.0f), Mathf.Pi * 0.5f);
                AddPort(root, "Port_BeltOut_2", new Vector3(1.05f, 0.34f, 0.0f), -Mathf.Pi * 0.5f);
                break;

            case StructureType.Merger:
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.34f, -1.05f), 0.0f);
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.34f, 1.05f), 0.0f);
                AddPort(root, "Port_BeltIn_1", new Vector3(-1.05f, 0.34f, 0.0f), -Mathf.Pi * 0.5f);
                AddPort(root, "Port_BeltIn_2", new Vector3(1.05f, 0.34f, 0.0f), Mathf.Pi * 0.5f);
                break;

            case StructureType.PipeJunction:
                AddPort(root, "Port_PipeBi_0", new Vector3(0.0f, 0.72f, -0.76f), 0.0f);
                AddPort(root, "Port_PipeBi_1", new Vector3(0.0f, 0.72f, 0.76f), Mathf.Pi);
                AddPort(root, "Port_PipeBi_2", new Vector3(-0.76f, 0.72f, 0.0f), Mathf.Pi * 0.5f);
                AddPort(root, "Port_PipeBi_3", new Vector3(0.76f, 0.72f, 0.0f), -Mathf.Pi * 0.5f);
                break;

            case StructureType.SupportPole:
                AddPort(root, "Port_Pole_0", new Vector3(0.0f, 1.44f, 0.0f), 0.0f);
                break;

            case StructureType.SteamMiner:
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.72f, -1.55f), 0.0f);
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 3.05f, 0.94f), Mathf.Pi);
                break;

            case StructureType.ElectricMiner:
            case StructureType.LaserOpticMiner:
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.72f, -1.55f), 0.0f);
                break;

            case StructureType.WaterBoiler:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.45f, 1.65f), 0.0f);
                AddPort(root, "Port_PipeIn_0", new Vector3(0.95f, 0.62f, -1.45f), 0.0f);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 4.18f, 0.82f), 0.0f);
                break;

            case StructureType.WaterPump:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 0.85f, 1.18f), Mathf.Pi);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 0.85f, -1.18f), 0.0f);
                break;

            case StructureType.WaterTower:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 0.72f, 1.78f), Mathf.Pi);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 0.72f, -1.78f), 0.0f);
                break;

            case StructureType.SteamTurbine:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 0.68f, 1.82f), Mathf.Pi);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 3.25f, -0.55f), 0.0f);
                break;

            case StructureType.ManualBloomery:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.45f, 1.65f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.45f, -1.65f), 0.0f);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 3.55f, 0.0f), 0.0f);
                break;

            case StructureType.Smelter:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.65f, 2.55f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.65f, -2.55f), 0.0f);
                AddPort(root, "Port_PipeOut_0", new Vector3(-0.95f, 4.98f, 0.65f), 0.0f);
                break;

            case StructureType.PortalGate:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.45f, 1.15f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.45f, -1.15f), 0.0f);
                break;

            case StructureType.ChemicalReactor:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.65f, 3.65f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.65f, -3.65f), 0.0f);
                AddPort(root, "Port_PipeIn_0", new Vector3(2.42f, 0.72f, 1.65f), -Mathf.Pi * 0.5f);
                AddPort(root, "Port_PipeOut_0", new Vector3(-2.42f, 0.72f, -1.65f), Mathf.Pi * 0.5f);
                break;

            case StructureType.PcbAssembler:
                AddPort(root, "Port_BeltIn_0", new Vector3(-0.85f, 0.65f, 3.65f), 0.0f);
                AddPort(root, "Port_BeltIn_1", new Vector3(0.85f, 0.65f, 3.65f), 0.0f);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.65f, -3.65f), 0.0f);
                break;
        }
    }

    private static void AddPort(Node3D root, string name, Vector3 pos, float yawRad)
    {
        root.AddChild(new Marker3D
        {
            Name = name,
            Position = pos,
            Rotation = new Vector3(0.0f, yawRad, 0.0f)
        });
    }
}
