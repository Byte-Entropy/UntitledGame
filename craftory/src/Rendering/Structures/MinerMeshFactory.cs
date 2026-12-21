using Godot;

namespace Craftory.Rendering.Structures;

public enum MinerTier : byte
{
    Steam50 = 0,
    Electric100 = 1,
    LaserOptic150 = 2
}

public static class MinerMeshFactory
{
    public static Node3D CreateMiner(MinerTier tier, Material? metalMat = null) => tier switch
    {
        MinerTier.Steam50 => CreateSteamMiner(metalMat),
        MinerTier.Electric100 => CreateElectricMiner(metalMat),
        MinerTier.LaserOptic150 => CreateLaserOpticMiner(metalMat),
        _ => CreateSteamMiner(metalMat)
    };

    public static Node3D CreateSteamMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "SteamMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var frameSt = MeshBuilderUtil.BeginFlatMesh();
        Color ironDark = new(0.32f, 0.34f, 0.36f);
        Color brass = new(0.72f, 0.56f, 0.25f);
        Color tankSteel = new(0.46f, 0.49f, 0.52f);

        Vector3 crown = new(0.0f, 3.05f, 0.0f);
        for (int i = 0; i < 3; i++)
        {
            float a = (i / 3.0f) * Mathf.Tau + 0.35f;
            Vector3 foot = new(Mathf.Cos(a) * 1.45f, 0.0f, Mathf.Sin(a) * 1.45f);
            Vector3 topAttach = new(Mathf.Cos(a) * 0.42f, 2.95f, Mathf.Sin(a) * 0.42f);

            MeshBuilderUtil.AddBox(frameSt, foot + Vector3.Up * 0.14f, new Vector3(0.46f, 0.28f, 0.46f), ironDark);
            MeshBuilderUtil.AddStrut(frameSt, foot + Vector3.Up * 0.22f, topAttach, 0.20f, ironDark);
        }

        MeshBuilderUtil.AddFrustumY(frameSt, crown - Vector3.Up * 0.32f, 0.64f, 0.62f, 0.58f, 8, tankSteel);
        MeshBuilderUtil.AddFrustumY(frameSt, crown + Vector3.Up * 0.32f, 0.14f, 0.66f, 0.66f, 8, brass);
        MeshBuilderUtil.AddCylinderZ(frameSt, crown + new Vector3(0.0f, 0.0f, 0.68f), 0.44f, 0.22f, 6, brass);

        MeshBuilderUtil.AddFrustumY(frameSt, new Vector3(-0.78f, 1.55f, 0.0f), 1.95f, 0.16f, 0.14f, 6, ironDark);
        MeshBuilderUtil.AddBox(frameSt, new Vector3(0.0f, 0.85f, -1.05f), new Vector3(0.72f, 0.56f, 0.65f), tankSteel);

        root.AddChild(new MeshInstance3D
        {
            Name = "TripodFrame",
            Mesh = frameSt.Commit(),
            MaterialOverride = mat
        });

        var pistonNode = new Node3D { Name = "Piston", Position = new Vector3(0.0f, 1.50f, 0.0f) };
        var pistonSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(pistonSt, new Vector3(0.0f, 0.0f, 0.0f), 1.45f, 0.22f, 0.22f, 8, brass);
        MeshBuilderUtil.AddFrustumY(pistonSt, new Vector3(0.0f, -0.18f, 0.0f), 0.24f, 0.42f, 0.36f, 8, ironDark);
        pistonNode.AddChild(new MeshInstance3D
        {
            Name = "PistonMesh",
            Mesh = pistonSt.Commit(),
            MaterialOverride = mat
        });

        var drillNode = new Node3D { Name = "DrillHead", Position = new Vector3(0.0f, -0.18f, 0.0f) };
        var drillSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(drillSt, new Vector3(0.0f, -1.25f, 0.0f), 1.25f, 0.03f, 0.48f, 8, new Color(0.58f, 0.61f, 0.65f));
        drillNode.AddChild(new MeshInstance3D
        {
            Mesh = drillSt.Commit(),
            MaterialOverride = mat
        });
        pistonNode.AddChild(drillNode);
        root.AddChild(pistonNode);

        var flywheelNode = new Node3D { Name = "Flywheel", Position = new Vector3(0.78f, 2.35f, 0.0f) };
        var wheelSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(wheelSt, Vector3.Zero, new Vector3(0.14f, 1.12f, 0.14f), brass);
        MeshBuilderUtil.AddBox(wheelSt, Vector3.Zero, new Vector3(0.14f, 0.14f, 1.12f), brass);
        for (int i = 0; i < 8; i++)
        {
            float a0 = (i / 8.0f) * Mathf.Tau;
            float a1 = ((i + 1) / 8.0f) * Mathf.Tau;
            Vector3 p0 = new(0.0f, Mathf.Cos(a0) * 0.56f, Mathf.Sin(a0) * 0.56f);
            Vector3 p1 = new(0.0f, Mathf.Cos(a1) * 0.56f, Mathf.Sin(a1) * 0.56f);
            MeshBuilderUtil.AddStrut(wheelSt, p0, p1, 0.12f, ironDark);
        }
        flywheelNode.AddChild(new MeshInstance3D
        {
            Mesh = wheelSt.Commit(),
            MaterialOverride = mat
        });
        root.AddChild(flywheelNode);

        return root;
    }

    public static Node3D CreateElectricMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ElectricMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var bodySt = MeshBuilderUtil.BeginFlatMesh();
        Color housing = new(0.52f, 0.56f, 0.60f);
        Color darkSteel = new(0.30f, 0.33f, 0.36f);
        Color copperCoil = new(0.68f, 0.42f, 0.24f);

        MeshBuilderUtil.AddBox(bodySt, new Vector3(-0.98f, 0.68f, -0.98f), new Vector3(0.32f, 1.36f, 0.32f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.98f, 0.68f, -0.98f), new Vector3(0.32f, 1.36f, 0.32f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(-0.98f, 0.68f, 0.98f), new Vector3(0.32f, 1.36f, 0.32f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.98f, 0.68f, 0.98f), new Vector3(0.32f, 1.36f, 0.32f), darkSteel);

        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 2.05f, 0.0f), new Vector3(2.25f, 1.42f, 2.25f), housing);

        for (int i = -2; i <= 2; i++)
        {
            MeshBuilderUtil.AddBox(bodySt, new Vector3(1.18f, 2.05f, i * 0.36f), new Vector3(0.16f, 1.05f, 0.14f), darkSteel);
            MeshBuilderUtil.AddBox(bodySt, new Vector3(-1.18f, 2.05f, i * 0.36f), new Vector3(0.16f, 1.05f, 0.14f), darkSteel);
        }

        MeshBuilderUtil.AddFrustumY(bodySt, new Vector3(0.0f, 2.76f, 0.0f), 0.48f, 0.68f, 0.68f, 8, copperCoil);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 0.72f, -1.25f), new Vector3(0.95f, 0.64f, 0.65f), darkSteel);

        root.AddChild(new MeshInstance3D
        {
            Name = "MotorHousing",
            Mesh = bodySt.Commit(),
            MaterialOverride = mat
        });

        var drillNode = new Node3D { Name = "RotaryDrill", Position = new Vector3(0.0f, 1.32f, 0.0f) };
        var drillSt = MeshBuilderUtil.BeginFlatMesh();
        Color jawSteel = new(0.64f, 0.67f, 0.71f);

        MeshBuilderUtil.AddFrustumY(drillSt, new Vector3(0.0f, -0.35f, 0.0f), 0.35f, 0.56f, 0.62f, 6, darkSteel);
        for (int i = 0; i < 3; i++)
        {
            float a = (i / 3.0f) * Mathf.Tau;
            Vector3 topP = new(Mathf.Cos(a) * 0.46f, -0.32f, Mathf.Sin(a) * 0.46f);
            Vector3 tipP = new(Mathf.Cos(a + 0.25f) * 0.08f, -1.28f, Mathf.Sin(a + 0.25f) * 0.08f);
            MeshBuilderUtil.AddStrut(drillSt, topP, tipP, 0.20f, jawSteel);
        }

        drillNode.AddChild(new MeshInstance3D
        {
            Mesh = drillSt.Commit(),
            MaterialOverride = mat
        });
        root.AddChild(drillNode);

        return root;
    }

    public static Node3D CreateLaserOpticMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "LaserOpticMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var gantrySt = MeshBuilderUtil.BeginFlatMesh();
        Color titaniumLight = new(0.66f, 0.70f, 0.75f);
        Color titaniumDark = new(0.32f, 0.36f, 0.40f);
        Color goldTrim = new(0.78f, 0.64f, 0.24f);

        MeshBuilderUtil.AddBox(gantrySt, new Vector3(-1.25f, 0.18f, 0.0f), new Vector3(0.55f, 0.36f, 2.40f), titaniumDark);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(1.25f, 0.18f, 0.0f), new Vector3(0.55f, 0.36f, 2.40f), titaniumDark);

        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(-1.25f, 0.30f, -0.85f), new Vector3(-0.92f, 3.65f, -0.45f), 0.22f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(-1.25f, 0.30f, 0.85f), new Vector3(-0.92f, 3.65f, 0.45f), 0.22f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(1.25f, 0.30f, -0.85f), new Vector3(0.92f, 3.65f, -0.45f), 0.22f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(1.25f, 0.30f, 0.85f), new Vector3(0.92f, 3.65f, 0.45f), 0.22f, titaniumLight);

        MeshBuilderUtil.AddBox(gantrySt, new Vector3(0.0f, 3.65f, 0.0f), new Vector3(2.20f, 0.42f, 1.30f), titaniumLight);
        MeshBuilderUtil.AddFrustumY(gantrySt, new Vector3(0.0f, 3.05f, 0.0f), 0.58f, 0.66f, 0.52f, 8, titaniumDark);
        MeshBuilderUtil.AddFrustumY(gantrySt, new Vector3(0.0f, 2.86f, 0.0f), 0.18f, 0.72f, 0.72f, 8, goldTrim);

        root.AddChild(new MeshInstance3D
        {
            Name = "TitaniumGantry",
            Mesh = gantrySt.Commit(),
            MaterialOverride = mat
        });

        var beamSt = MeshBuilderUtil.BeginFlatMesh();
        Color laserCyan = new(0.24f, 0.92f, 0.98f);
        MeshBuilderUtil.AddFrustumY(beamSt, Vector3.Zero, 3.05f, 0.22f, 0.28f, 8, laserCyan, capBottom: false, capTop: false);

        root.AddChild(new MeshInstance3D
        {
            Name = "LaserBeam",
            Mesh = beamSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(laserCyan, 3.4f, 0.72f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        return root;
    }
}
