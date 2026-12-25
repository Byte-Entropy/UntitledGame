using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for Era 2 construction and petrochem machines:
 * ConcreteMixer, Pumpjack, CrackingTower, and FlareStack.
 */
public static class PetrochemStructuresFactory
{
    public static Node3D CreateConcreteMixer(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ConcreteMixer" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color body = new(0.48f, 0.49f, 0.46f);
        Color darkTrim = new(0.24f, 0.25f, 0.27f);
        Color accent = new(0.84f, 0.62f, 0.18f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.28f, 0.0f), new Vector3(5.6f, 0.56f, 5.6f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(-2.0f, 1.55f, 0.0f), new Vector3(0.7f, 2.2f, 3.8f), body);
        MeshBuilderUtil.AddBox(st, new Vector3(2.0f, 1.55f, 0.0f), new Vector3(0.7f, 2.2f, 3.8f), body);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.85f, 2.55f), new Vector3(2.8f, 1.0f, 0.5f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.85f, -2.55f), new Vector3(1.8f, 1.0f, 0.5f), accent);

        root.AddChild(new MeshInstance3D { Name = "ConcreteMixerBase", Mesh = st.Commit(), MaterialOverride = mat });

        var drumSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddCylinderZ(drumSt, Vector3.Zero, 1.38f, 2.8f, 10, accent);
        root.AddChild(new MeshInstance3D
        {
            Name = "MixerDrum",
            Position = new Vector3(0.0f, 2.25f, 0.0f),
            Mesh = drumSt.Commit(),
            MaterialOverride = mat
        });

        return root;
    }

    public static Node3D CreatePumpjack(Material? metalMat = null)
    {
        var root = new Node3D { Name = "Pumpjack" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color darkTrim = new(0.18f, 0.19f, 0.21f);
        Color steel = new(0.42f, 0.45f, 0.48f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.26f, 0.0f), new Vector3(4.6f, 0.52f, 6.2f), darkTrim);
        MeshBuilderUtil.AddStrut(st, new Vector3(-0.9f, 0.52f, -1.2f), new Vector3(0.0f, 4.1f, 0.0f), 0.34f, steel);
        MeshBuilderUtil.AddStrut(st, new Vector3(0.9f, 0.52f, -1.2f), new Vector3(0.0f, 4.1f, 0.0f), 0.34f, steel);
        MeshBuilderUtil.AddStrut(st, new Vector3(-0.9f, 0.52f, 1.2f), new Vector3(0.0f, 4.1f, 0.0f), 0.34f, steel);
        MeshBuilderUtil.AddStrut(st, new Vector3(0.9f, 0.52f, 1.2f), new Vector3(0.0f, 4.1f, 0.0f), 0.34f, steel);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.52f, -2.35f), 1.35f, 0.42f, 0.42f, 8, darkTrim);

        root.AddChild(new MeshInstance3D { Name = "PumpjackFrame", Mesh = st.Commit(), MaterialOverride = mat });

        var arm = new Node3D { Name = "PumpArm", Position = new Vector3(0.0f, 4.1f, 0.0f) };
        var armSt = MeshBuilderUtil.BeginFlatMesh();
        Color hazard = new(0.86f, 0.58f, 0.16f);
        MeshBuilderUtil.AddBox(armSt, new Vector3(0.0f, 0.0f, 0.0f), new Vector3(0.55f, 0.48f, 5.4f), hazard);
        MeshBuilderUtil.AddBox(armSt, new Vector3(0.0f, -0.35f, -2.55f), new Vector3(0.75f, 1.25f, 0.95f), darkTrim);
        MeshBuilderUtil.AddBox(armSt, new Vector3(0.0f, 0.15f, 2.45f), new Vector3(1.1f, 0.95f, 0.95f), steel);
        arm.AddChild(new MeshInstance3D { Name = "PumpBeam", Mesh = armSt.Commit(), MaterialOverride = mat });
        root.AddChild(arm);

        return root;
    }

    public static Node3D CreateCrackingTower(Material? metalMat = null)
    {
        var root = new Node3D { Name = "CrackingTower" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color steel = new(0.52f, 0.56f, 0.60f);
        Color darkTrim = new(0.24f, 0.26f, 0.29f);
        Color band = new(0.78f, 0.46f, 0.20f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.34f, 0.0f), new Vector3(5.8f, 0.68f, 5.8f), darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.68f, 0.0f), 1.4f, 1.85f, 1.65f, 10, darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 7.6f, 0.0f), 1.1f, 1.55f, 0.88f, 10, band);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.8f, 0.0f), new Vector3(3.4f, 0.28f, 3.4f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 5.8f, 0.0f), new Vector3(3.1f, 0.28f, 3.1f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.90f, -2.9f), new Vector3(1.6f, 1.0f, 0.48f), steel);

        root.AddChild(new MeshInstance3D { Name = "CrackingTowerChassis", Mesh = st.Commit(), MaterialOverride = mat });

        // Outer translucent shell (cutaway-compatible) + hidden inner fluid core.
        var shellSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(shellSt, new Vector3(0.0f, 2.08f, 0.0f), 5.52f, 1.56f, 1.46f, 10, new Color(0.58f, 0.64f, 0.68f));
        root.AddChild(new MeshInstance3D
        {
            Name = "TowerFluidShell",
            Mesh = shellSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadFluidShellMaterial()
        });

        var coreSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(coreSt, new Vector3(0.0f, 2.20f, 0.0f), 5.20f, 1.28f, 1.20f, 10, new Color(0.92f, 0.58f, 0.16f));
        root.AddChild(new MeshInstance3D
        {
            Name = "TowerFluidCore",
            Mesh = coreSt.Commit(),
            Visible = false
        });

        return root;
    }

    public static Node3D CreateFlareStack(Material? metalMat = null)
    {
        var root = new Node3D { Name = "FlareStack" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color darkTrim = new(0.22f, 0.24f, 0.27f);
        Color steel = new(0.46f, 0.48f, 0.50f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.26f, 0.0f), new Vector3(3.2f, 0.52f, 3.2f), darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.52f, 0.0f), 7.4f, 0.52f, 0.28f, 8, steel);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 7.92f, 0.0f), 0.55f, 0.42f, 0.36f, 8, darkTrim);
        root.AddChild(new MeshInstance3D { Name = "FlareStackBody", Mesh = st.Commit(), MaterialOverride = mat });

        var flameSt = MeshBuilderUtil.BeginFlatMesh();
        Color flame = new(1.0f, 0.54f, 0.14f);
        MeshBuilderUtil.AddOctaDome(flameSt, Vector3.Zero, 0.62f, 1.65f, flame);
        root.AddChild(new MeshInstance3D
        {
            Name = "FlareFlame",
            Position = new Vector3(0.0f, 8.48f, 0.0f),
            Mesh = flameSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(flame, 3.2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        });

        return root;
    }
}
