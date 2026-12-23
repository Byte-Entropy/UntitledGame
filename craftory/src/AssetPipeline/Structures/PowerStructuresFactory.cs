using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for power generation, transmission, and endgame portal structures
 * (Steam Turbine, Power Pylon, Laser Relay, and Portal Gate).
 */
public static class PowerStructuresFactory
{
    /*
     * Builds the Steam Turbine generator with a cradled steel turbine drum, copper dynamo,
     * +Z steam intake port, exhaust stack, and an animated front TurbineRotor pivot.
     */
    public static Node3D CreateSteamTurbine(Material? metalMat = null)
    {
        var root = new Node3D { Name = "SteamTurbine" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color steel = new(0.42f, 0.46f, 0.50f);
        Color dark = new(0.21f, 0.24f, 0.27f);
        Color copper = new(0.74f, 0.42f, 0.22f);
        Color brass = new(0.74f, 0.58f, 0.24f);

        // Base plinth and twin turbine cradle rails
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.24f, 0.0f), new Vector3(3.80f, 0.48f, 5.40f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(-1.15f, 0.85f, -0.55f), new Vector3(0.52f, 0.82f, 3.20f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(1.15f, 0.85f, -0.55f), new Vector3(0.52f, 0.82f, 3.20f), dark);

        // Horizontal turbine drum with brass band rings
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.82f, -0.55f), 3.25f, 1.24f, 8, steel);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.82f, -1.55f), 0.24f, 1.34f, 8, brass);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.82f, 0.45f), 0.24f, 1.34f, 8, brass);

        // Rear copper dynamo housing, +Z steam port, and top exhaust chimney
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.82f, 1.52f), 1.50f, 0.98f, 8, copper);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.05f, 2.58f), 0.68f, 0.34f, 6, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.95f, -0.85f), 2.15f, 0.38f, 0.28f, 8, dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 5.10f, -0.85f), 0.22f, 0.42f, 0.38f, 8, brass);

        root.AddChild(new MeshInstance3D { Name = "TurbineBody", Mesh = st.Commit(), MaterialOverride = mat });

        // Animated front-mounted turbine rotor blades
        var rotorPivot = new Node3D { Name = "TurbineRotor", Position = new Vector3(0.0f, 1.82f, -2.28f) };
        var rSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddCylinderZ(rSt, Vector3.Zero, 0.22f, 0.72f, 6, brass);
        MeshBuilderUtil.AddBox(rSt, Vector3.Zero, new Vector3(1.85f, 0.26f, 0.16f), copper);
        MeshBuilderUtil.AddBox(rSt, Vector3.Zero, new Vector3(0.26f, 1.85f, 0.16f), copper);
        rotorPivot.AddChild(new MeshInstance3D { Mesh = rSt.Commit(), MaterialOverride = mat });
        root.AddChild(rotorPivot);

        return root;
    }

    /*
     * Builds the electrical Power Pylon tower with four tapered lattice legs, dual
     * cross-arms with ceramic insulators, and an emissive top PowerIndicator beacon.
     */
    public static Node3D CreatePowerPylon(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PowerPylon" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color steel = new(0.40f, 0.44f, 0.48f);
        Color dark = new(0.21f, 0.24f, 0.27f);
        Color ceramic = new(0.76f, 0.80f, 0.82f);

        // Base plinth and four tapered tower corner struts
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.25f, 0.0f), new Vector3(2.40f, 0.50f, 2.40f), dark);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                MeshBuilderUtil.AddStrut(
                    st,
                    new Vector3(sx * 0.96f, 0.45f, sz * 0.96f),
                    new Vector3(sx * 0.32f, 7.25f, sz * 0.32f),
                    0.22f,
                    steel);
            }
        }

        // Mid-collar, dual overhead cross-arms, and ceramic insulators
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.20f, 0.0f), new Vector3(1.50f, 0.18f, 1.50f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 5.80f, 0.0f), new Vector3(3.45f, 0.26f, 0.28f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 6.95f, 0.0f), new Vector3(2.60f, 0.24f, 0.26f), dark);

        MeshBuilderUtil.AddFrustumY(st, new Vector3(-1.45f, 5.92f, 0.0f), 0.52f, 0.18f, 0.12f, 6, ceramic);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(1.45f, 5.92f, 0.0f), 0.52f, 0.18f, 0.12f, 6, ceramic);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-1.05f, 7.06f, 0.0f), 0.48f, 0.16f, 0.11f, 6, ceramic);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(1.05f, 7.06f, 0.0f), 0.48f, 0.16f, 0.11f, 6, ceramic);

        root.AddChild(new MeshInstance3D { Name = "PylonBody", Mesh = st.Commit(), MaterialOverride = mat });

        // Emissive apex power status beacon (toggled when powered)
        var glowSt = MeshBuilderUtil.BeginFlatMesh();
        Color beacon = new(0.32f, 0.88f, 1.0f);
        MeshBuilderUtil.AddBipyramid(glowSt, new Vector3(0.0f, 7.62f, 0.0f), 0.28f, 0.42f, 6, beacon);
        root.AddChild(new MeshInstance3D
        {
            Name = "PowerIndicator",
            Mesh = glowSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(beacon, 2.6f),
            Visible = false
        });

        return root;
    }

    /*
     * Builds the high-tier Laser Relay pedestal with a buttressed titanium mast,
     * gold-rimmed emitter barrel, and an emissive front lens PowerIndicator.
     */
    public static Node3D CreateLaserRelay(Material? metalMat = null)
    {
        var root = new Node3D { Name = "LaserRelay" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color titanium = new(0.54f, 0.58f, 0.64f);
        Color dark = new(0.22f, 0.25f, 0.30f);
        Color gold = new(0.84f, 0.66f, 0.24f);

        // Base plinth, tapered central mast, and four angled stabilizer struts
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.26f, 0.0f), new Vector3(2.85f, 0.52f, 2.85f), dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.52f, 0.0f), 4.20f, 0.72f, 0.44f, 8, titanium);
        for (int i = 0; i < 4; i++)
        {
            float a = (i / 4.0f) * Mathf.Tau + Mathf.Pi * 0.25f;
            MeshBuilderUtil.AddStrut(
                st,
                new Vector3(Mathf.Cos(a) * 1.25f, 0.48f, Mathf.Sin(a) * 1.25f),
                new Vector3(Mathf.Cos(a) * 0.56f, 3.25f, Mathf.Sin(a) * 0.56f),
                0.24f,
                dark);
        }

        // Top emitter housing and gold focusing collar
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 5.25f, 0.0f), 1.15f, 1.06f, 8, dark);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 5.25f, -0.60f), 0.22f, 1.15f, 8, gold);

        root.AddChild(new MeshInstance3D { Name = "RelayBody", Mesh = st.Commit(), MaterialOverride = mat });

        // Emissive front emitter lens (toggled when active)
        var lensSt = MeshBuilderUtil.BeginFlatMesh();
        Color beamCol = new(0.24f, 0.94f, 1.0f);
        MeshBuilderUtil.AddCylinderZ(lensSt, new Vector3(0.0f, 5.25f, -0.74f), 0.12f, 0.76f, 8, beamCol);
        root.AddChild(new MeshInstance3D
        {
            Name = "PowerIndicator",
            Mesh = lensSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(beamCol, 3.4f),
            Visible = false
        });

        return root;
    }

    /*
     * Builds the endgame Portal Gate archway with buttressed titanium pillars,
     * an accented top lintel, and a toggleable translucent emissive PortalField plane.
     */
    public static Node3D CreatePortalGate(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PortalGate" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color titanium = new(0.50f, 0.54f, 0.61f);
        Color dark = new(0.20f, 0.23f, 0.28f);
        Color accent = new(0.44f, 0.30f, 0.76f);

        // Threshold base, twin vertical pillars, four buttress struts, and top lintel
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.28f, 0.0f), new Vector3(5.60f, 0.56f, 3.40f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(-2.20f, 3.16f, 0.0f), new Vector3(0.95f, 5.20f, 1.45f), titanium);
        MeshBuilderUtil.AddBox(st, new Vector3(2.20f, 3.16f, 0.0f), new Vector3(0.95f, 5.20f, 1.45f), titanium);
        MeshBuilderUtil.AddStrut(st, new Vector3(-2.65f, 0.55f, 1.25f), new Vector3(-2.20f, 3.80f, 0.45f), 0.30f, dark);
        MeshBuilderUtil.AddStrut(st, new Vector3(2.65f, 0.55f, 1.25f), new Vector3(2.20f, 3.80f, 0.45f), 0.30f, dark);
        MeshBuilderUtil.AddStrut(st, new Vector3(-2.65f, 0.55f, -1.25f), new Vector3(-2.20f, 3.80f, -0.45f), 0.30f, dark);
        MeshBuilderUtil.AddStrut(st, new Vector3(2.65f, 0.55f, -1.25f), new Vector3(2.20f, 3.80f, -0.45f), 0.30f, dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 5.85f, 0.0f), new Vector3(5.60f, 0.85f, 1.60f), accent);

        root.AddChild(new MeshInstance3D { Name = "GateBody", Mesh = st.Commit(), MaterialOverride = mat });

        // Translucent emissive energy field inside the gate opening
        var fieldSt = MeshBuilderUtil.BeginFlatMesh();
        Color portalCol = new(0.32f, 0.76f, 1.0f);
        MeshBuilderUtil.AddBox(fieldSt, new Vector3(0.0f, 3.05f, 0.0f), new Vector3(3.45f, 4.85f, 0.12f), portalCol);
        root.AddChild(new MeshInstance3D
        {
            Name = "PortalField",
            Mesh = fieldSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(portalCol, 2.8f, 0.58f),
            Visible = false
        });

        return root;
    }
}
