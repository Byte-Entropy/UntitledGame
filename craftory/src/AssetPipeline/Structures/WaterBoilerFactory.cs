using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for fluid-handling structures
 * (Water Boiler, Water Pump, and elevated Water Tower).
 */
public static class WaterBoilerFactory
{
    /*
     * Builds the Water Boiler with a cradled horizontal tank shell, brass hoop bands,
     * braced chimney, fuel/water ports, scalable BoilerFluidCore, and animated PressureNeedle.
     */
    public static Node3D CreateWaterBoiler(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterBoiler" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();
        Material shellMat = MeshBuilderUtil.LoadFluidShellMaterial();

        Color tankSteel = new(0.40f, 0.44f, 0.47f);
        Color darkFrame = new(0.21f, 0.23f, 0.26f);
        Color brassTrim = new(0.72f, 0.55f, 0.24f);
        Color pumpCopper = new(0.56f, 0.36f, 0.24f);

        // Base plinth, cradle legs, and under-tank firebox frame
        var chassisSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.22f, 0.0f), new Vector3(3.60f, 0.44f, 5.00f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(-1.05f, 0.88f, -1.55f), new Vector3(0.54f, 0.92f, 0.44f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(1.05f, 0.88f, -1.55f), new Vector3(0.54f, 0.92f, 0.44f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(-1.05f, 0.88f, 1.55f), new Vector3(0.54f, 0.92f, 0.44f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(1.05f, 0.88f, 1.55f), new Vector3(0.54f, 0.92f, 0.44f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.72f, 0.0f), new Vector3(2.35f, 0.58f, 3.60f), darkFrame);

        // Brass boiler tank tension bands and end caps
        Vector3 tankCenter = new(0.0f, 2.15f, 0.0f);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, -1.92f), 0.22f, 1.40f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, -0.64f), 0.22f, 1.40f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, 0.64f), 0.22f, 1.40f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, 1.92f), 0.22f, 1.40f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, -2.18f), 0.16f, 1.24f, 8, darkFrame);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, 2.18f), 0.16f, 1.24f, 8, darkFrame);

        // Rear exhaust chimney stack and diagonal brace struts
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 3.20f, 1.35f), 2.80f, 0.46f, 0.34f, 8, darkFrame);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 6.00f, 1.35f), 0.28f, 0.48f, 0.44f, 8, brassTrim);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(-0.92f, 2.75f, 1.35f), new Vector3(-0.38f, 4.45f, 1.35f), 0.16f, darkFrame);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(0.92f, 2.75f, 1.35f), new Vector3(0.38f, 4.45f, 1.35f), 0.16f, darkFrame);

        // +Z fuel intake hood and side copper pump with -Z fluid port
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.85f, 2.28f), new Vector3(1.52f, 0.96f, 0.72f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(1.48f, 0.96f, -1.05f), new Vector3(0.95f, 1.12f, 1.35f), pumpCopper);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(1.48f, 0.92f, -1.96f), 0.72f, 0.32f, 6, brassTrim);

        // Front-mounted brass pressure gauge dial
        Vector3 gaugeCenter = new(0.0f, 2.35f, -2.26f);
        MeshBuilderUtil.AddCylinderZ(chassisSt, gaugeCenter, 0.18f, 0.48f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, gaugeCenter + new Vector3(0.0f, 0.0f, -0.07f), 0.06f, 0.38f, 8, new Color(0.88f, 0.86f, 0.78f));

        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerChassis",
            Mesh = chassisSt.Commit(),
            MaterialOverride = solidMat
        });

        // Translucent outer boiler tank shell
        var tankSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddCylinderZ(tankSt, tankCenter, 4.30f, 1.32f, 8, tankSteel);
        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerTankShell",
            Mesh = tankSt.Commit(),
            MaterialOverride = shellMat
        });

        // Scalable interior water level core (toggled and scaled by fill ratio)
        var fluidPivot = new Node3D
        {
            Name = "BoilerFluidCore",
            Position = new Vector3(0.0f, 1.05f, 0.0f),
            Visible = false
        };
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        Color waterGlow = new(0.22f, 0.72f, 0.88f);
        MeshBuilderUtil.AddCylinderZ(fluidSt, new Vector3(0.0f, 1.10f, 0.0f), 3.90f, 1.14f, 8, waterGlow);
        fluidPivot.AddChild(new MeshInstance3D
        {
            Name = "FluidMesh",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        root.AddChild(fluidPivot);

        // Animated red pressure gauge needle
        var needlePivot = new Node3D
        {
            Name = "PressureNeedle",
            Position = gaugeCenter + new Vector3(0.0f, 0.0f, -0.12f)
        };
        var needleSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(needleSt, new Vector3(0.0f, 0.14f, 0.0f), new Vector3(0.05f, 0.30f, 0.03f), new Color(0.88f, 0.16f, 0.12f));
        needlePivot.AddChild(new MeshInstance3D
        {
            Mesh = needleSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
        });
        root.AddChild(needlePivot);

        return root;
    }

    /*
     * Builds the Water Pump extractor with a submerged copper intake pipe, vertical pump cylinder,
     * A-frame yoke, front/rear pipe ports, and an animated reciprocating PumpPlunger pivot.
     */
    public static Node3D CreateWaterPump(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterPump" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        Color dark = new(0.22f, 0.25f, 0.28f);
        Color steel = new(0.42f, 0.46f, 0.50f);
        Color copper = new(0.64f, 0.40f, 0.22f);
        Color brass = new(0.74f, 0.58f, 0.24f);

        // Base platform, corner bolts, submerged intake pipe, and main pump barrel
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.22f, 0.0f), new Vector3(4.40f, 0.44f, 4.40f), dark);
        MeshBuilderUtil.AddBox(st, new Vector3(-2.05f, 0.56f, -2.05f), new Vector3(0.24f, 0.28f, 0.24f), brass);
        MeshBuilderUtil.AddBox(st, new Vector3(2.05f, 0.56f, -2.05f), new Vector3(0.24f, 0.28f, 0.24f), brass);
        MeshBuilderUtil.AddBox(st, new Vector3(-2.05f, 0.56f, 2.05f), new Vector3(0.24f, 0.28f, 0.24f), brass);
        MeshBuilderUtil.AddBox(st, new Vector3(2.05f, 0.56f, 2.05f), new Vector3(0.24f, 0.28f, 0.24f), brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, -2.40f, 0.0f), 2.95f, 0.42f, 0.36f, 6, copper);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.44f, 0.0f), 2.45f, 0.78f, 0.72f, 8, steel);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.25f, 0.0f), 0.18f, 0.86f, 0.86f, 8, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.25f, 0.0f), 0.18f, 0.84f, 0.84f, 8, brass);

        // A-frame overhead yoke and -Z / +Z fluid ports
        MeshBuilderUtil.AddStrut(st, new Vector3(-1.25f, 0.44f, 0.0f), new Vector3(-0.78f, 3.15f, 0.0f), 0.24f, dark);
        MeshBuilderUtil.AddStrut(st, new Vector3(1.25f, 0.44f, 0.0f), new Vector3(0.78f, 3.15f, 0.0f), 0.24f, dark);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.18f, 0.0f), new Vector3(1.85f, 0.26f, 0.42f), dark);

        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.15f, -1.20f), 1.05f, 0.32f, 6, brass);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 1.15f, 1.20f), 1.05f, 0.30f, 6, copper);

        root.AddChild(new MeshInstance3D { Name = "PumpChassis", Mesh = st.Commit(), MaterialOverride = solidMat });

        // Animated reciprocating plunger rod and crossbar
        var plunger = new Node3D { Name = "PumpPlunger", Position = new Vector3(0.0f, 3.10f, 0.0f) };
        var pSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(pSt, new Vector3(0.0f, -0.55f, 0.0f), 1.15f, 0.22f, 0.22f, 6, dark);
        MeshBuilderUtil.AddBox(pSt, new Vector3(0.0f, 0.62f, 0.0f), new Vector3(1.85f, 0.24f, 0.30f), brass);
        plunger.AddChild(new MeshInstance3D { Mesh = pSt.Commit(), MaterialOverride = solidMat });
        root.AddChild(plunger);

        return root;
    }

    /*
     * Builds the elevated Water Tower reservoir with a cross-braced steel leg frame,
     * vertical riser pipes and ground ports, translucent TowerTankShell, and scalable TowerFluidCore.
     */
    public static Node3D CreateWaterTower(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterTower" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();
        Material shellMat = MeshBuilderUtil.LoadFluidShellMaterial();

        Color dark = new(0.21f, 0.24f, 0.27f);
        Color steel = new(0.42f, 0.46f, 0.50f);
        Color tankCol = new(0.38f, 0.44f, 0.48f);
        Color brass = new(0.72f, 0.56f, 0.24f);

        // Base plinth, four corner legs, and X-bracing struts
        var chassisSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.26f, 0.0f), new Vector3(4.80f, 0.52f, 4.80f), dark);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                MeshBuilderUtil.AddBox(chassisSt, new Vector3(sx * 1.72f, 3.25f, sz * 1.72f), new Vector3(0.42f, 5.95f, 0.42f), steel);
            }
        }
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(-1.72f, 0.65f, 1.72f), new Vector3(1.72f, 5.85f, 1.72f), 0.18f, dark);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(1.72f, 0.65f, 1.72f), new Vector3(-1.72f, 5.85f, 1.72f), 0.18f, dark);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(-1.72f, 0.65f, -1.72f), new Vector3(1.72f, 5.85f, -1.72f), 0.18f, dark);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(1.72f, 0.65f, -1.72f), new Vector3(-1.72f, 5.85f, -1.72f), 0.18f, dark);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(1.72f, 0.65f, -1.72f), new Vector3(1.72f, 5.85f, 1.72f), 0.18f, dark);
        MeshBuilderUtil.AddStrut(chassisSt, new Vector3(-1.72f, 0.65f, -1.72f), new Vector3(-1.72f, 5.85f, 1.72f), 0.18f, dark);

        // Elevated tank deck, conical roof, and brass tank tension hoops
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 6.15f, 0.0f), new Vector3(4.80f, 0.38f, 4.80f), dark);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 10.24f, 0.0f), 1.25f, 2.24f, 0.20f, 8, dark);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 6.34f, 0.0f), 0.24f, 2.16f, 2.16f, 8, brass);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 8.20f, 0.0f), 0.22f, 2.16f, 2.16f, 8, brass);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 9.98f, 0.0f), 0.26f, 2.16f, 2.16f, 8, brass);

        // +Z and -Z vertical riser pipes with ground-level brass ports
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 0.52f, 1.68f), 5.65f, 0.32f, 0.32f, 6, steel);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(0.0f, 1.05f, 2.14f), 0.78f, 0.32f, 6, brass);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 0.52f, -1.68f), 5.65f, 0.32f, 0.32f, 6, steel);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(0.0f, 1.05f, -2.14f), 0.78f, 0.32f, 6, brass);

        root.AddChild(new MeshInstance3D { Name = "TowerChassis", Mesh = chassisSt.Commit(), MaterialOverride = solidMat });

        // Translucent outer reservoir tank shell
        var shellSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(shellSt, new Vector3(0.0f, 6.34f, 0.0f), 3.90f, 2.08f, 2.08f, 8, tankCol);
        root.AddChild(new MeshInstance3D { Name = "TowerTankShell", Mesh = shellSt.Commit(), MaterialOverride = shellMat });

        // Scalable interior water column (toggled and scaled by fill ratio)
        var fluidPivot = new Node3D
        {
            Name = "TowerFluidCore",
            Position = new Vector3(0.0f, 6.42f, 0.0f),
            Visible = false
        };
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(fluidSt, Vector3.Zero, 3.70f, 1.86f, 1.86f, 8, new Color(0.20f, 0.70f, 0.88f));
        fluidPivot.AddChild(new MeshInstance3D
        {
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        root.AddChild(fluidPivot);

        return root;
    }
}
