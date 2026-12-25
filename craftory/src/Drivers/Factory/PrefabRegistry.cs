using System.Collections.Generic;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Central cache and fallback factory for item meshes, static structure meshes,
 * and machine prefabs (loading baked .res/.scn assets when present or building procedurally).
 */
public static class PrefabRegistry
{
    private static readonly Dictionary<ItemSilhouette, ArrayMesh> _itemMeshes = new();
    private static readonly Dictionary<StructureType, ArrayMesh> _structureMeshes = new();
    private static readonly Dictionary<StructureType, PackedScene> _prefabScenes = new();

    /*
     * Returns a cached ArrayMesh for the given item silhouette, loading from
     * res://assets/baked/items/ or building procedurally via ItemMeshFactory.
     */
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

    /*
     * Returns a cached ArrayMesh for a static structure type, loading from
     * res://assets/baked/structures/ or building via StructureMeshFactory.
     */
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

    /*
     * Instantiates a machine/routing prefab from a cached baked .scn scene if available,
     * otherwise builds it procedurally via BuildPrefabInstance.
     */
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

    /*
     * Procedurally constructs a machine/routing visual Node3D and attaches its
     * logistics port markers, chimney steam puffs, and status indicator light.
     */
    public static Node3D BuildPrefabInstance(StructureType type, Material? metalMat, Material? worldMat)
    {
        Node3D visual = type switch
        {
            StructureType.Splitter => RoutingStructuresFactory.CreateSplitter(metalMat),
            StructureType.Merger => RoutingStructuresFactory.CreateMerger(metalMat),
            StructureType.PipeJunction => RoutingStructuresFactory.CreatePipeJunction(metalMat),
            StructureType.SupportPole => RoutingStructuresFactory.CreateSupportPole(1.36f, metalMat),
            StructureType.ManualBloomery => ManualBloomeryFactory.CreateManualBloomery(metalMat),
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
            StructureType.StorageDepot => RoutingStructuresFactory.CreateStorageDepot(metalMat),
            StructureType.SlagSink => RoutingStructuresFactory.CreateSlagSink(metalMat),
            StructureType.PipeValve => RoutingStructuresFactory.CreatePipeValve(metalMat),
            StructureType.ConcreteMixer => PetrochemStructuresFactory.CreateConcreteMixer(metalMat),
            StructureType.Pumpjack => PetrochemStructuresFactory.CreatePumpjack(metalMat),
            StructureType.CrackingTower => PetrochemStructuresFactory.CreateCrackingTower(metalMat),
            StructureType.FlareStack => PetrochemStructuresFactory.CreateFlareStack(metalMat),
            _ => RoutingStructuresFactory.CreateSupportPole(1.15f, metalMat)
        };

        visual.Name = "MachineVisual";
        AttachPortMarkers(visual, type);
        AttachChimneySteamPuffs(visual, type);
        AttachStatusLight(visual, type);
        return visual;
    }

    /*
     * Attaches the unshaded StatusLight dome and dark metal collar atop machines
     * so FactoryVisualManager can tint it by operational state (running/starved/stalled).
     */
    private static void AttachStatusLight(Node3D root, StructureType type)
    {
        if (!PlacedStructure.IsMachine(type)) return;

        float y = type switch
        {
            StructureType.WaterTower => 11.65f,
            StructureType.PowerPylon => 8.05f,
            StructureType.LaserRelay => 6.45f,
            StructureType.PortalGate => 6.55f,
            StructureType.ChemicalReactor => 7.65f,
            StructureType.PcbAssembler => 5.75f,
            StructureType.Smelter => 4.45f,
            StructureType.ManualBloomery => 5.25f,
            StructureType.SteamMiner => 5.65f,
            StructureType.ElectricMiner => 5.55f,
            StructureType.LaserOpticMiner => 6.55f,
            StructureType.WaterBoiler => 3.85f,
            StructureType.WaterPump => 3.85f,
            StructureType.SteamTurbine => 3.55f,
            StructureType.StorageDepot => 3.05f,
            StructureType.SlagSink => 3.35f,
            StructureType.PipeValve => 1.85f,
            StructureType.ConcreteMixer => 4.05f,
            StructureType.Pumpjack => 5.05f,
            StructureType.CrackingTower => 9.05f,
            StructureType.FlareStack => 7.65f,
            _ => 3.40f
        };

        Vector3 lightPos = type == StructureType.WaterPump
            ? new Vector3(0.95f, 3.36f, 0.0f)
            : new Vector3(0.0f, y, 0.0f);

        var collarSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(collarSt, Vector3.Zero, 0.14f, 0.28f, 0.24f, 6, new Color(0.22f, 0.25f, 0.28f));
        root.AddChild(new MeshInstance3D
        {
            Name = "StatusCollar",
            Position = lightPos + new Vector3(0.0f, -0.12f, 0.0f),
            Mesh = collarSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadHeavyMachineMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var domeSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddOctaDome(domeSt, Vector3.Zero, 0.21f, 0.26f, Colors.White);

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
            Position = lightPos + new Vector3(0.0f, 0.02f, 0.0f),
            Mesh = domeSt.Commit(),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    /*
     * Attaches a 4-puff rising steam cloud hierarchy ("ChimneySteamPuffs") above
     * combustion/steam machines, hidden until the machine is actively running.
     */
    private static void AttachChimneySteamPuffs(Node3D root, StructureType type)
    {
        Vector3? chimneyTop = type switch
        {
            StructureType.WaterBoiler => new Vector3(0.0f, 6.32f, 1.35f),
            StructureType.ManualBloomery => new Vector3(0.0f, 4.95f, 0.0f),
            StructureType.Smelter => new Vector3(-1.45f, 8.20f, 1.05f),
            StructureType.SteamTurbine => new Vector3(0.0f, 5.25f, -0.85f),
            _ => null
        };
        if (!chimneyTop.HasValue) return;

        var puffs = new Node3D
        {
            Name = "ChimneySteamPuffs",
            Position = chimneyTop.Value,
            Visible = false
        };

        for (int i = 0; i < 4; i++)
        {
            float r = 0.34f + i * 0.08f;
            var st = MeshBuilderUtil.BeginFlatMesh();
            Color sootSteam = new(0.76f - i * 0.04f, 0.78f - i * 0.04f, 0.75f - i * 0.04f);
            MeshBuilderUtil.AddFacetedCloud(st, Vector3.Zero, r, i * 17 + (int)type * 31, sootSteam);
            var puffMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(sootSteam.R, sootSteam.G, sootSteam.B, 0.46f),
                EmissionEnabled = true,
                Emission = sootSteam * 0.28f,
                EmissionEnergyMultiplier = 0.55f,
                Roughness = 0.94f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
            puffs.AddChild(new MeshInstance3D
            {
                Name = $"Puff_{i}",
                Position = new Vector3(0.0f, i * 0.85f, 0.0f),
                Mesh = st.Commit(),
                MaterialOverride = puffMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        root.AddChild(puffs);
    }

    /*
     * Attaches named Marker3D belt/pipe/pole port anchors (e.g., Port_BeltIn_0,
     * Port_PipeOut_0) and directional chevrons at each machine's connection points.
     */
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
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.92f, -2.35f), 0.0f, type);
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 4.65f, 1.48f), Mathf.Pi, type);
                break;

            case StructureType.ElectricMiner:
            case StructureType.LaserOpticMiner:
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.92f, -2.35f), 0.0f, type);
                break;

            case StructureType.WaterBoiler:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.78f, 2.58f), 0.0f, type);
                AddPort(root, "Port_PipeIn_0", new Vector3(1.48f, 0.92f, -2.38f), 0.0f, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 6.26f, 1.35f), 0.0f, type);
                break;

            case StructureType.WaterPump:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 1.15f, 1.72f), Mathf.Pi, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 1.15f, -1.72f), 0.0f, type);
                break;

            case StructureType.WaterTower:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 1.05f, 2.52f), Mathf.Pi, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 1.05f, -2.52f), 0.0f, type);
                break;

            case StructureType.SteamTurbine:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 1.05f, 2.95f), Mathf.Pi, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 5.15f, -0.85f), 0.0f, type);
                break;

            case StructureType.ManualBloomery:
                AddPort(root, "Port_BeltIn_0", new Vector3(-0.82f, 0.72f, 2.25f), 0.0f, type);
                AddPort(root, "Port_BeltIn_1", new Vector3(0.82f, 0.72f, 2.25f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.72f, -2.25f), 0.0f, type);
                AddPort(root, "Port_BeltOut_1", new Vector3(2.25f, 0.72f, 0.0f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 4.86f, 0.0f), 0.0f, type);
                break;

            case StructureType.Smelter:
                AddPort(root, "Port_BeltIn_0", new Vector3(-1.25f, 0.88f, 3.72f), 0.0f, type);
                AddPort(root, "Port_BeltIn_1", new Vector3(1.25f, 0.88f, 3.72f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.88f, -3.72f), 0.0f, type);
                AddPort(root, "Port_BeltOut_1", new Vector3(3.72f, 0.88f, 0.0f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(-1.45f, 8.10f, 1.05f), 0.0f, type);
                break;

            case StructureType.PortalGate:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.78f, 1.85f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.78f, -1.85f), 0.0f, type);
                break;

            case StructureType.ChemicalReactor:
                AddPort(root, "Port_BeltIn_0", new Vector3(-1.85f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltIn_1", new Vector3(0.0f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltIn_2", new Vector3(1.85f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.88f, -5.22f), 0.0f, type);
                AddPort(root, "Port_BeltOut_1", new Vector3(3.65f, 0.88f, -2.35f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_PipeIn_0", new Vector3(3.65f, 1.05f, 2.35f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(-3.65f, 1.05f, -2.35f), Mathf.Pi * 0.5f, type);
                break;

            case StructureType.PcbAssembler:
                AddPort(root, "Port_BeltIn_0", new Vector3(-1.85f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltIn_1", new Vector3(0.0f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltIn_2", new Vector3(1.85f, 0.88f, 5.22f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.88f, -5.22f), 0.0f, type);
                AddPort(root, "Port_PipeIn_0", new Vector3(3.65f, 1.05f, 0.0f), -Mathf.Pi * 0.5f, type);
                break;

            case StructureType.StorageDepot:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.72f, 2.25f), 0.0f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.72f, -2.25f), 0.0f, type);
                break;

            case StructureType.SlagSink:
                AddPort(root, "Port_BeltIn_0", new Vector3(0.0f, 0.72f, 1.75f), 0.0f, type);
                break;

            case StructureType.PipeValve:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 0.72f, 0.92f), Mathf.Pi, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 0.72f, -0.92f), 0.0f, type);
                break;

            case StructureType.ConcreteMixer:
                AddPort(root, "Port_BeltIn_0", new Vector3(-0.92f, 0.85f, 2.85f), 0.0f, type);
                AddPort(root, "Port_BeltIn_1", new Vector3(0.92f, 0.85f, 2.85f), 0.0f, type);
                AddPort(root, "Port_PipeIn_0", new Vector3(2.55f, 0.95f, 0.0f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.85f, -2.85f), 0.0f, type);
                break;

            case StructureType.Pumpjack:
                AddPort(root, "Port_PipeOut_0", new Vector3(0.0f, 1.05f, -3.15f), 0.0f, type);
                break;

            case StructureType.CrackingTower:
                AddPort(root, "Port_PipeIn_0", new Vector3(2.95f, 1.05f, 1.65f), -Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_PipeOut_0", new Vector3(-2.95f, 1.05f, -1.65f), Mathf.Pi * 0.5f, type);
                AddPort(root, "Port_BeltOut_0", new Vector3(0.0f, 0.90f, -3.15f), 0.0f, type);
                break;

            case StructureType.FlareStack:
                AddPort(root, "Port_PipeIn_0", new Vector3(0.0f, 0.88f, 1.65f), Mathf.Pi, type);
                break;
        }
    }

    /*
     * Adds a single Marker3D port anchor and, for belt/pipe I/O ports, a color-coded
     * emissive double-sided directional chevron floating above the socket.
     */
    private static void AddPort(Node3D root, string name, Vector3 pos, float yawRad, StructureType ownerType = StructureType.Floor)
    {
        root.AddChild(new Marker3D
        {
            Name = name,
            Position = pos,
            Rotation = new Vector3(0.0f, yawRad, 0.0f)
        });

        bool isBeltIn = name.StartsWith("Port_BeltIn");
        bool isBeltOut = name.StartsWith("Port_BeltOut");
        bool isPipeIn = name.StartsWith("Port_PipeIn");
        bool isPipeOut = name.StartsWith("Port_PipeOut");
        if (!isBeltIn && !isBeltOut && !isPipeIn && !isPipeOut) return;

        Color col;
        if (isBeltIn) col = new Color(0.84f, 0.48f, 0.22f);
        else if (isBeltOut) col = new Color(0.38f, 0.74f, 0.44f);
        else if (isPipeIn)
        {
            bool steamIn = ownerType is StructureType.SteamMiner or StructureType.SteamTurbine or StructureType.WaterPump;
            col = steamIn ? new Color(0.90f, 0.94f, 0.95f) : new Color(0.20f, 0.68f, 0.88f);
        }
        else
        {
            bool waterOut = ownerType is StructureType.WaterPump or StructureType.WaterTower;
            bool chemOut = ownerType == StructureType.ChemicalReactor;
            col = waterOut ? new Color(0.18f, 0.72f, 0.92f)
                : chemOut ? new Color(0.30f, 0.80f, 0.46f)
                : new Color(0.92f, 0.95f, 0.96f);
        }

        var st = MeshBuilderUtil.BeginFlatMesh();
        float tipZ = (isBeltIn || isPipeIn) ? -0.22f : 0.22f;
        float baseZ = -tipZ * 0.7f;
        MeshBuilderUtil.AddTri(
            st,
            new Vector3(-0.22f, 0.02f, baseZ),
            new Vector3(0.0f, 0.02f, tipZ),
            new Vector3(0.22f, 0.02f, baseZ),
            col);
        MeshBuilderUtil.AddTri(
            st,
            new Vector3(0.22f, 0.02f, baseZ),
            new Vector3(0.0f, 0.02f, tipZ),
            new Vector3(-0.22f, 0.02f, baseZ),
            col);

        root.AddChild(new MeshInstance3D
        {
            Name = $"PortChevron_{name}",
            Position = pos + new Vector3(0.0f, 0.56f, 0.0f),
            Rotation = new Vector3(0.0f, yawRad, 0.0f),
            Mesh = st.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(col, 1.15f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
