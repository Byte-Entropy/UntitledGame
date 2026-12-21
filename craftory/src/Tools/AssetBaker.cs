using System.Collections.Generic;
using Craftory.Rendering;
using Craftory.Rendering.Items;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Tools;

[Tool]
public partial class AssetBaker : Node
{
    [Export]
    public bool BakeAllNow
    {
        get => false;
        set
        {
            if (!value) return;
            BakeAll();
        }
    }

    public static void BakeAll()
    {
        EnsureDir("res://assets/baked/items");
        EnsureDir("res://assets/baked/structures");
        EnsureDir("res://assets/baked/machines");

        foreach (ItemSilhouette s in System.Enum.GetValues<ItemSilhouette>())
        {
            ArrayMesh mesh = ItemMeshFactory.BuildItemMesh(s);
            ResourceSaver.Save(mesh, $"res://assets/baked/items/{s}.res");
        }

        StructureType[] staticStructures =
        {
            StructureType.Floor,
            StructureType.Wall,
            StructureType.Roof,
            StructureType.Stairs
        };

        foreach (StructureType st in staticStructures)
        {
            ArrayMesh mesh = StructureMeshFactory.BuildStructureMesh(st);
            ResourceSaver.Save(mesh, $"res://assets/baked/structures/{st}.res");
        }

        StructureType[] prefabTypes =
        {
            StructureType.Splitter,
            StructureType.Merger,
            StructureType.PipeJunction,
            StructureType.SupportPole,
            StructureType.ManualBloomery,
            StructureType.WaterBoiler,
            StructureType.SteamMiner,
            StructureType.ElectricMiner,
            StructureType.LaserOpticMiner,
            StructureType.Smelter,
            StructureType.ChemicalReactor,
            StructureType.PcbAssembler
        };

        ShaderMaterial metalMat = MeshBuilderUtil.LoadHeavyMachineMaterial();
        ShaderMaterial worldMat = MeshBuilderUtil.LoadWorldMaterial();

        foreach (StructureType type in prefabTypes)
        {
            Node3D root = PrefabRegistry.BuildPrefabInstance(type, metalMat, worldMat);
            SetOwnerRecursive(root, root);

            var packed = new PackedScene();
            packed.Pack(root);
            ResourceSaver.Save(packed, $"res://assets/baked/machines/{type}.scn");
            root.Free();
        }

        GD.Print("[AssetBaker] Baked all item meshes, structures, and machine/routing prefabs to res://assets/baked/");
    }

    private static void EnsureDir(string resPath)
    {
        string abs = ProjectSettings.GlobalizePath(resPath);
        DirAccess.MakeDirRecursiveAbsolute(abs);
    }

    private static void SetOwnerRecursive(Node node, Node owner)
    {
        foreach (Node child in node.GetChildren())
        {
            child.Owner = owner;
            SetOwnerRecursive(child, owner);
        }
    }
}
