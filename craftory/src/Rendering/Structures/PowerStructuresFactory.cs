using Godot;

namespace Craftory.Rendering.Structures;

public static class PowerStructuresFactory
{
    public static Node3D CreateSteamTurbine(Material? metalMat = null)
    {
        var root = new Node3D { Name = "SteamTurbine" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color steel = new(0.46f, 0.50f, 0.54f);
        Color dark = new(0.25f, 0.28f, 0.31f);
        Color copper = new(0.76f, 0.44f, 0.24f);
        Color brass = new(0.76f, 0.60f, 0.26f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(2.4f, 0.32f, 3.4f), dark);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.15f, -0.35f), 2.1f, 0.78f, 8, steel);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.15f, 0.95f), 0.95f, 0.62f, 8, copper);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.68f, 1.62f), 0.38f, 0.24f, 6, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.85f, -0.55f), 1.35f, 0.24f, 0.18f, 8, dark);

        root.AddChild(new MeshInstance3D { Name = "TurbineBody", Mesh = st.Commit(), MaterialOverride = mat });

        var rotorPivot = new Node3D { Name = "TurbineRotor", Position = new Vector3(0.0f, 1.15f, -1.46f) };
        var rSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddCylinderZ(rSt, Vector3.Zero, 0.14f, 0.48f, 6, brass);
        MeshBuilderUtil.AddBox(rSt, Vector3.Zero, new Vector3(1.12f, 0.16f, 0.10f), copper);
        MeshBuilderUtil.AddBox(rSt, Vector3.Zero, new Vector3(0.16f, 1.12f, 0.10f), copper);
        rotorPivot.AddChild(new MeshInstance3D { Mesh = rSt.Commit(), MaterialOverride = mat });
        root.AddChild(rotorPivot);

        return root;
    }

    public static Node3D CreatePowerPylon(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PowerPylon" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color steel = new(0.42f, 0.46f, 0.50f);
        Color dark = new(0.24f, 0.27f, 0.30f);
        Color ceramic = new(0.76f, 0.80f, 0.82f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(1.35f, 0.36f, 1.35f), dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.36f, 0.0f), 4.6f, 0.36f, 0.14f, 6, steel);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 4.35f, 0.0f), new Vector3(2.2f, 0.16f, 0.18f), dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-0.95f, 4.43f, 0.0f), 0.36f, 0.12f, 0.08f, 6, ceramic);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.95f, 4.43f, 0.0f), 0.36f, 0.12f, 0.08f, 6, ceramic);

        root.AddChild(new MeshInstance3D { Name = "PylonBody", Mesh = st.Commit(), MaterialOverride = mat });

        var glowSt = MeshBuilderUtil.BeginFlatMesh();
        Color beacon = new(0.32f, 0.88f, 1.0f);
        MeshBuilderUtil.AddBox(glowSt, new Vector3(0.0f, 5.10f, 0.0f), new Vector3(0.24f, 0.24f, 0.24f), beacon);
        root.AddChild(new MeshInstance3D
        {
            Name = "PowerIndicator",
            Mesh = glowSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(beacon, 2.4f),
            Visible = false
        });

        return root;
    }

    public static Node3D CreateLaserRelay(Material? metalMat = null)
    {
        var root = new Node3D { Name = "LaserRelay" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color titanium = new(0.58f, 0.62f, 0.68f);
        Color dark = new(0.24f, 0.27f, 0.32f);
        Color gold = new(0.84f, 0.66f, 0.24f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(1.8f, 0.36f, 1.8f), dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.36f, 0.0f), 2.8f, 0.45f, 0.28f, 8, titanium);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 3.45f, 0.0f), 0.72f, 0.68f, 8, dark);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 3.45f, -0.38f), 0.14f, 0.74f, 8, gold);

        root.AddChild(new MeshInstance3D { Name = "RelayBody", Mesh = st.Commit(), MaterialOverride = mat });

        var lensSt = MeshBuilderUtil.BeginFlatMesh();
        Color beamCol = new(0.24f, 0.94f, 1.0f);
        MeshBuilderUtil.AddCylinderZ(lensSt, new Vector3(0.0f, 3.45f, -0.46f), 0.08f, 0.48f, 8, beamCol);
        root.AddChild(new MeshInstance3D
        {
            Name = "PowerIndicator",
            Mesh = lensSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(beamCol, 3.2f),
            Visible = false
        });

        return root;
    }

    public static Node3D CreatePortalGate(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PortalGate" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color titanium = new(0.54f, 0.58f, 0.65f);
        Color dark = new(0.22f, 0.25f, 0.30f);
        Color accent = new(0.44f, 0.30f, 0.76f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(3.4f, 0.36f, 2.2f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(-1.35f, 1.95f, 0.0f), new Vector3(0.52f, 3.2f, 0.85f), titanium);
        MeshBuilderUtil.AddBox(st, new Vector3(1.35f, 1.95f, 0.0f), new Vector3(0.52f, 3.2f, 0.85f), titanium);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.65f, 0.0f), new Vector3(3.3f, 0.48f, 0.92f), accent);

        root.AddChild(new MeshInstance3D { Name = "GateBody", Mesh = st.Commit(), MaterialOverride = mat });

        var fieldSt = MeshBuilderUtil.BeginFlatMesh();
        Color portalCol = new(0.32f, 0.76f, 1.0f);
        MeshBuilderUtil.AddBox(fieldSt, new Vector3(0.0f, 1.90f, 0.0f), new Vector3(2.15f, 2.95f, 0.08f), portalCol);
        root.AddChild(new MeshInstance3D
        {
            Name = "PortalField",
            Mesh = fieldSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(portalCol, 2.6f, 0.55f),
            Visible = false
        });

        return root;
    }
}
