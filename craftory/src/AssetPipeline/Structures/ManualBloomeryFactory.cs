using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for the early-game stone-and-iron Manual Bloomery furnace.
 */
public static class ManualBloomeryFactory
{
    /*
     * Builds the Manual Bloomery Node3D with a tapered octagonal stone chimney,
     * reinforcing bands/buttresses, four intake/output port housings, and an emissive firebox.
     */
    public static Node3D CreateManualBloomery(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ManualBloomery" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color stoneBase = new(0.36f, 0.34f, 0.32f);
        Color stoneDark = new(0.24f, 0.23f, 0.23f);
        Color slagIron = new(0.18f, 0.19f, 0.20f);
        Color brassBand = new(0.62f, 0.46f, 0.22f);

        // Foundation pad and tapered octagonal chimney stack
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.25f, 0.0f), new Vector3(3.60f, 0.50f, 3.60f), slagIron);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.50f, 0.0f), 0.65f, 1.74f, 1.62f, 8, stoneDark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.15f, 0.0f), 3.30f, 1.54f, 0.86f, 8, stoneBase);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 4.45f, 0.0f), 0.42f, 0.98f, 0.92f, 8, slagIron);

        // Iron and brass tension bands around the stack
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.55f, 0.0f), 0.16f, 1.50f, 1.46f, 8, slagIron);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.65f, 0.0f), 0.16f, 1.28f, 1.24f, 8, brassBand);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 3.75f, 0.0f), 0.16f, 1.06f, 1.02f, 8, slagIron);

        // Four diagonal corner buttress struts
        for (int i = 0; i < 4; i++)
        {
            float a = (i / 4.0f) * Mathf.Tau + Mathf.Pi * 0.25f;
            Vector3 bot = new(Mathf.Cos(a) * 1.62f, 0.50f, Mathf.Sin(a) * 1.62f);
            Vector3 top = new(Mathf.Cos(a) * 1.02f, 4.25f, Mathf.Sin(a) * 1.02f);
            MeshBuilderUtil.AddStrut(st, bot, top, 0.28f, slagIron);
        }

        // Input/output belt port housings (+Z dual inputs, -Z output, +X side port)
        MeshBuilderUtil.AddBox(st, new Vector3(-0.82f, 0.72f, 1.88f), new Vector3(0.96f, 0.84f, 0.72f), slagIron);
        MeshBuilderUtil.AddBox(st, new Vector3(0.82f, 0.72f, 1.88f), new Vector3(0.96f, 0.84f, 0.72f), brassBand);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.72f, -1.88f), new Vector3(1.32f, 0.88f, 0.72f), slagIron);
        MeshBuilderUtil.AddBox(st, new Vector3(1.88f, 0.72f, 0.0f), new Vector3(0.72f, 0.82f, 1.18f), brassBand);

        // Front firebox stone frame and lintel
        MeshBuilderUtil.AddBox(st, new Vector3(-0.56f, 0.98f, -1.52f), new Vector3(0.32f, 1.12f, 0.52f), stoneDark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.56f, 0.98f, -1.52f), new Vector3(0.32f, 1.12f, 0.52f), stoneDark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.58f, -1.52f), new Vector3(1.48f, 0.32f, 0.58f), slagIron);

        root.AddChild(new MeshInstance3D
        {
            Name = "ChimneyBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        // Glowing firebox ember quad
        var coalSt = MeshBuilderUtil.BeginFlatMesh();
        Color ember = new(1.0f, 0.42f, 0.08f);
        MeshBuilderUtil.AddQuad(
            coalSt,
            new Vector3(-0.42f, 0.52f, -1.62f),
            new Vector3(0.42f, 0.52f, -1.62f),
            new Vector3(0.38f, 1.38f, -1.40f),
            new Vector3(-0.38f, 1.38f, -1.40f),
            ember
        );

        root.AddChild(new MeshInstance3D
        {
            Name = "FireboxEmissive",
            Mesh = coalSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(ember, 2.9f)
        });

        return root;
    }
}
