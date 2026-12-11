using Godot;

namespace Craftory.Rendering.Structures;

public static class ManualBloomeryFactory
{
    public static Node3D CreateManualBloomery(Material? worldMat = null)
    {
        var root = new Node3D { Name = "ManualBloomery" };
        Material mat = worldMat ?? MeshBuilderUtil.LoadWorldMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color stoneBase = new(0.39f, 0.37f, 0.35f);
        Color stoneDark = new(0.28f, 0.27f, 0.26f);
        Color slagIron = new(0.22f, 0.21f, 0.22f);

        MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, 0.45f, 1.18f, 1.12f, 8, stoneDark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.45f, 0.0f), 2.15f, 1.05f, 0.56f, 8, stoneBase);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.60f, 0.0f), 0.24f, 0.62f, 0.58f, 8, stoneDark);

        MeshBuilderUtil.AddBox(st, new Vector3(-0.34f, 0.58f, -0.96f), new Vector3(0.22f, 0.72f, 0.36f), stoneDark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.34f, 0.58f, -0.96f), new Vector3(0.22f, 0.72f, 0.36f), stoneDark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.96f, -0.96f), new Vector3(0.90f, 0.22f, 0.38f), slagIron);

        root.AddChild(new MeshInstance3D
        {
            Name = "ChimneyBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        var coalSt = MeshBuilderUtil.BeginFlatMesh();
        Color ember = new(1.0f, 0.42f, 0.08f);
        MeshBuilderUtil.AddQuad(
            coalSt,
            new Vector3(-0.26f, 0.24f, -1.06f),
            new Vector3(0.26f, 0.24f, -1.06f),
            new Vector3(0.24f, 0.76f, -0.92f),
            new Vector3(-0.24f, 0.76f, -0.92f),
            ember
        );

        root.AddChild(new MeshInstance3D
        {
            Name = "FireboxEmissive",
            Mesh = coalSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(ember, 2.8f)
        });

        return root;
    }
}
