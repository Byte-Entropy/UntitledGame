using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for belt and fluid logistics routing structures
 * (Splitter, Merger, Pipe Junction, Support Pole, Storage Depot, Slag Sink, and Pipe Valve).
 */
public static class RoutingStructuresFactory
{
    /*
     * Builds the 1-to-3 Belt Splitter box with a green +Z intake hood and three amber output hoods.
     */
    public static Node3D CreateSplitter(Material? metalMat = null)
    {
        var root = new Node3D { Name = "BeltSplitter" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color body = new(0.46f, 0.50f, 0.54f);
        Color trim = new(0.28f, 0.31f, 0.34f);
        Color outAccent = new(0.78f, 0.54f, 0.18f);
        Color inAccent = new(0.24f, 0.66f, 0.42f);

        // Main splitter housing and top cap
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.55f, 0.0f), new Vector3(1.90f, 1.10f, 1.90f), body);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.14f, 0.0f), new Vector3(1.55f, 0.12f, 1.55f), trim);

        // Belt ports: +Z input (green) and -Z / -X / +X outputs (amber)
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.32f, 0.98f), new Vector3(1.18f, 0.42f, 0.18f), inAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.32f, -0.98f), new Vector3(1.18f, 0.42f, 0.18f), outAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.98f, 0.32f, 0.0f), new Vector3(0.18f, 0.42f, 1.18f), outAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(0.98f, 0.32f, 0.0f), new Vector3(0.18f, 0.42f, 1.18f), outAccent);

        root.AddChild(new MeshInstance3D { Name = "BodyMesh", Mesh = st.Commit(), MaterialOverride = mat });
        return root;
    }

    /*
     * Builds the 3-to-1 Belt Merger box with three cyan intake hoods and a single amber -Z output hood.
     */
    public static Node3D CreateMerger(Material? metalMat = null)
    {
        var root = new Node3D { Name = "BeltMerger" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color body = new(0.44f, 0.48f, 0.54f);
        Color trim = new(0.26f, 0.30f, 0.35f);
        Color outAccent = new(0.78f, 0.54f, 0.18f);
        Color inAccent = new(0.22f, 0.62f, 0.72f);

        // Main merger housing and top cap
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.55f, 0.0f), new Vector3(1.90f, 1.10f, 1.90f), body);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.14f, 0.0f), new Vector3(1.55f, 0.12f, 1.55f), trim);

        // Belt ports: -Z output (amber) and +Z / -X / +X inputs (cyan)
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.32f, -0.98f), new Vector3(1.18f, 0.42f, 0.18f), outAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.32f, 0.98f), new Vector3(1.18f, 0.42f, 0.18f), inAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.98f, 0.32f, 0.0f), new Vector3(0.18f, 0.42f, 1.18f), inAccent);
        MeshBuilderUtil.AddBox(st, new Vector3(0.98f, 0.32f, 0.0f), new Vector3(0.18f, 0.42f, 1.18f), inAccent);

        root.AddChild(new MeshInstance3D { Name = "BodyMesh", Mesh = st.Commit(), MaterialOverride = mat });
        return root;
    }

    /*
     * Builds the 4-way Pipe Junction with a flanged pedestal chassis, translucent
     * outer JunctionShell cube, and inner JunctionFluidCore volume.
     */
    public static Node3D CreatePipeJunction(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PipeJunction" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();
        Material shellMat = MeshBuilderUtil.LoadFluidShellMaterial();

        Color hub = new(0.46f, 0.51f, 0.54f);
        Color flange = new(0.34f, 0.38f, 0.41f);
        Color brass = new(0.72f, 0.58f, 0.26f);

        Vector3 center = new(0.0f, 0.72f, 0.0f);

        // Pedestal base and four cardinal brass pipe flanges
        var chassisSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(0.86f, 0.36f, 0.86f), flange);
        MeshBuilderUtil.AddBox(chassisSt, center + new Vector3(0.0f, 0.0f, -0.64f), new Vector3(0.86f, 0.86f, 0.22f), brass);
        MeshBuilderUtil.AddBox(chassisSt, center + new Vector3(0.0f, 0.0f, 0.64f), new Vector3(0.86f, 0.86f, 0.22f), brass);
        MeshBuilderUtil.AddBox(chassisSt, center + new Vector3(-0.64f, 0.0f, 0.0f), new Vector3(0.22f, 0.86f, 0.86f), brass);
        MeshBuilderUtil.AddBox(chassisSt, center + new Vector3(0.64f, 0.0f, 0.0f), new Vector3(0.22f, 0.86f, 0.86f), brass);
        root.AddChild(new MeshInstance3D { Name = "JunctionChassis", Mesh = chassisSt.Commit(), MaterialOverride = solidMat });

        // Translucent outer fluid hub casing
        var shellSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(shellSt, center, new Vector3(1.05f, 1.05f, 1.05f), hub);
        root.AddChild(new MeshInstance3D { Name = "JunctionShell", Mesh = shellSt.Commit(), MaterialOverride = shellMat });

        // Interior visible fluid core
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(fluidSt, center, new Vector3(0.72f, 0.72f, 0.72f), new Color(0.22f, 0.74f, 0.88f));
        root.AddChild(new MeshInstance3D
        {
            Name = "JunctionFluidCore",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        return root;
    }

    /*
     * Builds an H-frame elevated conveyor/pipe Support Pole with foot pad, twin posts, and top cradle.
     */
    public static Node3D CreateSupportPole(float height = 1.15f, Material? metalMat = null)
    {
        var root = new Node3D { Name = "SupportPole" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color post = new(0.40f, 0.43f, 0.47f);
        Color foot = new(0.28f, 0.31f, 0.34f);
        Color cradle = new(0.64f, 0.67f, 0.70f);

        float h = Mathf.Max(0.45f, height);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.08f, 0.0f), new Vector3(1.24f, 0.16f, 0.56f), foot);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.46f, h * 0.5f, 0.0f), new Vector3(0.16f, h, 0.18f), post);
        MeshBuilderUtil.AddBox(st, new Vector3(0.46f, h * 0.5f, 0.0f), new Vector3(0.16f, h, 0.18f), post);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, h, 0.0f), new Vector3(1.26f, 0.16f, 0.34f), cradle);

        root.AddChild(new MeshInstance3D { Name = "BodyMesh", Mesh = st.Commit(), MaterialOverride = mat });
        return root;
    }

    /*
     * Builds the Storage Depot container with reinforced side ribs, brass belt trim,
     * +Z intake hood, and -Z output hood.
     */
    public static Node3D CreateStorageDepot(Material? metalMat = null)
    {
        var root = new Node3D { Name = "StorageDepot" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color dark = new(0.22f, 0.25f, 0.28f);
        Color steel = new(0.42f, 0.46f, 0.50f);
        Color brass = new(0.74f, 0.58f, 0.24f);

        // Base plinth, main container body, and roof cap
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.22f, 0.0f), new Vector3(3.60f, 0.44f, 4.40f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.56f, 0.0f), new Vector3(3.25f, 2.24f, 4.00f), steel);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 2.74f, 0.0f), new Vector3(3.45f, 0.24f, 4.20f), dark);

        // Side vertical ribs and horizontal brass trim bands
        for (int s = -1; s <= 1; s += 2)
        {
            MeshBuilderUtil.AddBox(st, new Vector3(s * 1.66f, 1.56f, -1.25f), new Vector3(0.22f, 2.15f, 0.34f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(s * 1.66f, 1.56f, 1.25f), new Vector3(0.22f, 2.15f, 0.34f), dark);
            MeshBuilderUtil.AddBox(st, new Vector3(s * 1.66f, 1.56f, 0.0f), new Vector3(0.18f, 0.30f, 3.85f), brass);
        }

        // +Z input port hood and -Z output port hood
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.72f, 2.08f), new Vector3(1.32f, 0.88f, 0.38f), brass);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.72f, -2.08f), new Vector3(1.32f, 0.88f, 0.38f), dark);

        root.AddChild(new MeshInstance3D { Name = "DepotBody", Mesh = st.Commit(), MaterialOverride = mat });
        return root;
    }

    /*
     * Builds the Slag Sink item shredder with an open flared hopper, warning-colored trim,
     * +Z belt intake hood, and twin internal crusher rollers.
     */
    public static Node3D CreateSlagSink(Material? metalMat = null)
    {
        var root = new Node3D { Name = "SlagSink" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color dark = new(0.20f, 0.22f, 0.24f);
        Color steel = new(0.36f, 0.39f, 0.42f);
        Color warn = new(0.72f, 0.34f, 0.20f);

        // Base plinth, shredder body, flared open hopper, warning collar, and +Z input hood
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.24f, 0.0f), new Vector3(3.30f, 0.48f, 3.30f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.25f, 0.0f), new Vector3(2.90f, 1.55f, 2.90f), steel);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.02f, 0.0f), 1.15f, 1.55f, 2.05f, 4, dark, capTop: false);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 2.08f, 0.0f), new Vector3(3.05f, 0.22f, 3.05f), warn);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.72f, 1.58f), new Vector3(1.32f, 0.88f, 0.42f), warn);

        // Twin interior crusher drums
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(-0.52f, 2.18f, 0.0f), 2.10f, 0.34f, 6, dark);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.52f, 2.18f, 0.0f), 2.10f, 0.34f, 6, dark);

        root.AddChild(new MeshInstance3D { Name = "SinkBody", Mesh = st.Commit(), MaterialOverride = mat });
        return root;
    }

    /*
     * Builds the inline Pipe Valve with a flanged Z-axis pipe body, vertical bonnet stem,
     * and an animated red spoked ValveWheel pivot on top.
     */
    public static Node3D CreatePipeValve(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PipeValve" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color dark = new(0.22f, 0.25f, 0.28f);
        Color steel = new(0.44f, 0.48f, 0.52f);
        Color brass = new(0.76f, 0.58f, 0.24f);
        Color redWheel = new(0.76f, 0.20f, 0.16f);

        // Base saddle, Z-aligned pipe barrel, front/back brass flanges, and valve stem
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(1.10f, 0.32f, 1.50f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.44f, 0.0f), new Vector3(0.46f, 0.56f, 0.56f), dark);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.72f, 0.0f), 1.52f, 0.36f, 8, steel);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.72f, 0.78f), 0.18f, 0.46f, 8, brass);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.72f, -0.78f), 0.18f, 0.46f, 8, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.02f, 0.0f), 0.52f, 0.16f, 0.12f, 6, dark);

        root.AddChild(new MeshInstance3D { Name = "ValveBody", Mesh = st.Commit(), MaterialOverride = mat });

        // Rotatable red spoked handwheel
        var wheelPivot = new Node3D { Name = "ValveWheel", Position = new Vector3(0.0f, 1.56f, 0.0f) };
        var wSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(wSt, Vector3.Zero, new Vector3(0.82f, 0.10f, 0.10f), redWheel);
        MeshBuilderUtil.AddBox(wSt, Vector3.Zero, new Vector3(0.10f, 0.10f, 0.82f), redWheel);
        for (int i = 0; i < 8; i++)
        {
            float a0 = (i / 8.0f) * Mathf.Tau;
            float a1 = ((i + 1) / 8.0f) * Mathf.Tau;
            MeshBuilderUtil.AddStrut(
                wSt,
                new Vector3(Mathf.Cos(a0) * 0.42f, 0.0f, Mathf.Sin(a0) * 0.42f),
                new Vector3(Mathf.Cos(a1) * 0.42f, 0.0f, Mathf.Sin(a1) * 0.42f),
                0.09f,
                redWheel);
        }
        wheelPivot.AddChild(new MeshInstance3D { Mesh = wSt.Commit(), MaterialOverride = mat });
        root.AddChild(wheelPivot);

        return root;
    }
}
