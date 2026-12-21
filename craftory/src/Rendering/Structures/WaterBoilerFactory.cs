using Godot;

namespace Craftory.Rendering.Structures;

public static class WaterBoilerFactory
{
    public static Node3D CreateWaterBoiler(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterBoiler" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();
        Material shellMat = MeshBuilderUtil.LoadFluidShellMaterial();

        Color tankSteel = new(0.45f, 0.49f, 0.52f);
        Color darkFrame = new(0.26f, 0.28f, 0.31f);
        Color brassTrim = new(0.74f, 0.58f, 0.26f);
        Color pumpCopper = new(0.56f, 0.39f, 0.28f);

        var chassisSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.14f, 0.0f), new Vector3(2.20f, 0.28f, 3.20f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(-0.62f, 0.52f, -0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.62f, 0.52f, -0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(-0.62f, 0.52f, 0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.62f, 0.52f, 0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);

        Vector3 tankCenter = new(0.0f, 1.32f, 0.0f);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, -1.18f), 0.14f, 0.89f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter, 0.16f, 0.89f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, tankCenter + new Vector3(0.0f, 0.0f, 1.18f), 0.14f, 0.89f, 8, brassTrim);

        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 1.98f, 0.82f), 1.95f, 0.28f, 0.22f, 8, darkFrame);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 3.93f, 0.82f), 0.18f, 0.28f, 0.26f, 8, brassTrim);

        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.95f, 0.62f, -0.65f), new Vector3(0.62f, 0.72f, 0.85f), pumpCopper);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(0.95f, 0.62f, -1.22f), 0.36f, 0.22f, 6, brassTrim);

        Vector3 gaugeCenter = new(0.0f, 1.44f, -1.42f);
        MeshBuilderUtil.AddCylinderZ(chassisSt, gaugeCenter, 0.12f, 0.30f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(chassisSt, gaugeCenter + new Vector3(0.0f, 0.0f, -0.05f), 0.04f, 0.24f, 8, new Color(0.88f, 0.86f, 0.78f));

        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerChassis",
            Mesh = chassisSt.Commit(),
            MaterialOverride = solidMat
        });

        var tankSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddCylinderZ(tankSt, tankCenter, 2.75f, 0.84f, 8, tankSteel);
        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerTankShell",
            Mesh = tankSt.Commit(),
            MaterialOverride = shellMat
        });

        var fluidPivot = new Node3D
        {
            Name = "BoilerFluidCore",
            Position = new Vector3(0.0f, 0.64f, 0.0f),
            Visible = false
        };
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        Color waterGlow = new(0.22f, 0.72f, 0.88f);
        MeshBuilderUtil.AddCylinderZ(fluidSt, new Vector3(0.0f, 0.68f, 0.0f), 2.48f, 0.70f, 8, waterGlow);
        fluidPivot.AddChild(new MeshInstance3D
        {
            Name = "FluidMesh",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        root.AddChild(fluidPivot);

        var needlePivot = new Node3D
        {
            Name = "PressureNeedle",
            Position = gaugeCenter + new Vector3(0.0f, 0.0f, -0.09f)
        };
        var needleSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(needleSt, new Vector3(0.0f, 0.08f, 0.0f), new Vector3(0.032f, 0.18f, 0.02f), new Color(0.88f, 0.16f, 0.12f));
        needlePivot.AddChild(new MeshInstance3D
        {
            Mesh = needleSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
        });
        root.AddChild(needlePivot);

        return root;
    }

    public static Node3D CreateWaterPump(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterPump" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        Color dark = new(0.25f, 0.28f, 0.31f);
        Color steel = new(0.46f, 0.50f, 0.54f);
        Color copper = new(0.66f, 0.42f, 0.24f);
        Color brass = new(0.76f, 0.60f, 0.26f);

        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(2.1f, 0.32f, 2.1f), dark);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, -1.6f, 0.0f), 2.1f, 0.28f, 0.24f, 6, copper);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.32f, 0.0f), 1.65f, 0.48f, 0.44f, 8, steel);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.85f, -0.78f), 0.72f, 0.22f, 6, brass);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 0.85f, 0.78f), 0.72f, 0.20f, 6, copper);

        root.AddChild(new MeshInstance3D { Name = "PumpChassis", Mesh = st.Commit(), MaterialOverride = solidMat });

        var plunger = new Node3D { Name = "PumpPlunger", Position = new Vector3(0.0f, 2.05f, 0.0f) };
        var pSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(pSt, new Vector3(0.0f, -0.35f, 0.0f), 0.75f, 0.14f, 0.14f, 6, dark);
        MeshBuilderUtil.AddBox(pSt, new Vector3(0.0f, 0.42f, 0.0f), new Vector3(1.15f, 0.14f, 0.18f), brass);
        plunger.AddChild(new MeshInstance3D { Mesh = pSt.Commit(), MaterialOverride = solidMat });
        root.AddChild(plunger);

        return root;
    }

    public static Node3D CreateWaterTower(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterTower" };
        Material solidMat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();
        Material shellMat = MeshBuilderUtil.LoadFluidShellMaterial();

        Color dark = new(0.24f, 0.27f, 0.30f);
        Color steel = new(0.46f, 0.50f, 0.54f);
        Color tankCol = new(0.42f, 0.48f, 0.52f);
        Color brass = new(0.74f, 0.58f, 0.26f);

        var chassisSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(3.4f, 0.36f, 3.4f), dark);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                MeshBuilderUtil.AddBox(chassisSt, new Vector3(sx * 1.18f, 2.35f, sz * 1.18f), new Vector3(0.28f, 4.3f, 0.28f), steel);
            }
        }
        MeshBuilderUtil.AddBox(chassisSt, new Vector3(0.0f, 4.55f, 0.0f), new Vector3(3.2f, 0.26f, 3.2f), dark);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 7.65f, 0.0f), 0.95f, 1.56f, 0.12f, 8, dark);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 4.68f, 0.0f), 0.18f, 1.50f, 1.50f, 8, brass);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 7.45f, 0.0f), 0.20f, 1.50f, 1.50f, 8, brass);

        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 0.36f, 1.15f), 4.25f, 0.22f, 0.22f, 6, steel);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(0.0f, 0.72f, 1.48f), 0.52f, 0.22f, 6, brass);
        MeshBuilderUtil.AddFrustumY(chassisSt, new Vector3(0.0f, 0.36f, -1.15f), 4.25f, 0.22f, 0.22f, 6, steel);
        MeshBuilderUtil.AddCylinderZ(chassisSt, new Vector3(0.0f, 0.72f, -1.48f), 0.52f, 0.22f, 6, brass);

        root.AddChild(new MeshInstance3D { Name = "TowerChassis", Mesh = chassisSt.Commit(), MaterialOverride = solidMat });

        var shellSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(shellSt, new Vector3(0.0f, 4.68f, 0.0f), 2.95f, 1.44f, 1.44f, 8, tankCol);
        root.AddChild(new MeshInstance3D { Name = "TowerTankShell", Mesh = shellSt.Commit(), MaterialOverride = shellMat });

        var fluidPivot = new Node3D
        {
            Name = "TowerFluidCore",
            Position = new Vector3(0.0f, 4.74f, 0.0f),
            Visible = false
        };
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(fluidSt, Vector3.Zero, 2.80f, 1.28f, 1.28f, 8, new Color(0.20f, 0.70f, 0.88f));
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
