using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Extractor tier identifiers corresponding to Steam, Electric, and Laser-Optic miners.
 */
public enum MinerTier : byte
{
    Steam50 = 0,
    Electric100 = 1,
    LaserOptic150 = 2
}

/*
 * Procedural 3D node factory for all three ore miner tiers with articulated drill, piston, and flywheel pivots.
 */
public static class MinerMeshFactory
{
    /*
     * Dispatches to the matching miner tier builder and returns its Node3D hierarchy.
     */
    public static Node3D CreateMiner(MinerTier tier, Material? metalMat = null) => tier switch
    {
        MinerTier.Steam50 => CreateSteamMiner(metalMat),
        MinerTier.Electric100 => CreateElectricMiner(metalMat),
        MinerTier.LaserOptic150 => CreateLaserOpticMiner(metalMat),
        _ => CreateSteamMiner(metalMat)
    };

    /*
     * Builds the Tier 1 Steam Miner with a tripod frame, steam intake & chimney,
     * reciprocating Piston/DrillHead pivots, and a side-mounted Flywheel pivot.
     */
    public static Node3D CreateSteamMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "SteamMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var frameSt = MeshBuilderUtil.BeginFlatMesh();
        Color ironDark = new(0.24f, 0.26f, 0.28f);
        Color brass = new(0.72f, 0.55f, 0.24f);
        Color tankSteel = new(0.42f, 0.45f, 0.49f);

        // Base plinth, underground foundation skirt, and three angled tripod legs
        Vector3 crown = new(0.0f, 4.65f, 0.0f);
        MeshBuilderUtil.AddBox(frameSt, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(4.80f, 0.32f, 4.80f), ironDark);
        MeshBuilderUtil.AddBox(frameSt, new Vector3(0.0f, -0.55f, 0.0f), new Vector3(4.40f, 1.10f, 4.40f), ironDark);
        Vector3[] midPoints = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            float a = (i / 3.0f) * Mathf.Tau + 0.35f;
            Vector3 foot = new(Mathf.Cos(a) * 2.25f, 0.0f, Mathf.Sin(a) * 2.25f);
            Vector3 topAttach = new(Mathf.Cos(a) * 0.68f, 4.55f, Mathf.Sin(a) * 0.68f);
            midPoints[i] = foot.Lerp(topAttach, 0.48f);

            MeshBuilderUtil.AddBox(frameSt, foot + Vector3.Up * 0.22f, new Vector3(0.78f, 0.44f, 0.78f), ironDark);
            MeshBuilderUtil.AddStrut(frameSt, foot + Vector3.Up * 0.36f, topAttach, 0.32f, ironDark);
        }

        // Mid-height tripod cross-bracing ring
        for (int i = 0; i < 3; i++)
        {
            MeshBuilderUtil.AddStrut(frameSt, midPoints[i], midPoints[(i + 1) % 3], 0.20f, tankSteel);
        }

        // Top pressure cylinder crown and +Z steam pipe port
        MeshBuilderUtil.AddFrustumY(frameSt, crown - Vector3.Up * 0.52f, 1.05f, 0.98f, 0.92f, 8, tankSteel);
        MeshBuilderUtil.AddFrustumY(frameSt, crown + Vector3.Up * 0.53f, 0.22f, 1.04f, 1.04f, 8, brass);
        MeshBuilderUtil.AddCylinderZ(frameSt, crown + new Vector3(0.0f, 0.0f, 1.06f), 0.72f, 0.32f, 6, brass);

        // Side exhaust chimney and -Z ore output chute
        MeshBuilderUtil.AddFrustumY(frameSt, new Vector3(-1.18f, 2.35f, 0.0f), 3.15f, 0.24f, 0.20f, 6, ironDark);
        MeshBuilderUtil.AddFrustumY(frameSt, new Vector3(-1.18f, 5.50f, 0.0f), 0.16f, 0.28f, 0.26f, 6, brass);
        MeshBuilderUtil.AddBox(frameSt, new Vector3(0.0f, 1.02f, -1.72f), new Vector3(1.22f, 0.88f, 1.15f), tankSteel);
        MeshBuilderUtil.AddBox(frameSt, new Vector3(0.0f, 0.42f, -1.72f), new Vector3(1.36f, 0.36f, 1.28f), ironDark);

        root.AddChild(new MeshInstance3D
        {
            Name = "TripodFrame",
            Mesh = frameSt.Commit(),
            MaterialOverride = mat
        });

        // Animated reciprocating piston shaft
        var pistonNode = new Node3D { Name = "Piston", Position = new Vector3(0.0f, 2.35f, 0.0f) };
        var pistonSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(pistonSt, Vector3.Zero, 2.20f, 0.34f, 0.34f, 8, brass);
        MeshBuilderUtil.AddFrustumY(pistonSt, new Vector3(0.0f, -0.28f, 0.0f), 0.38f, 0.66f, 0.56f, 8, ironDark);
        pistonNode.AddChild(new MeshInstance3D
        {
            Name = "PistonMesh",
            Mesh = pistonSt.Commit(),
            MaterialOverride = mat
        });

        // Animated rotating drill cone attached to piston bottom
        var drillNode = new Node3D { Name = "DrillHead", Position = new Vector3(0.0f, -0.28f, 0.0f) };
        var drillSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(drillSt, new Vector3(0.0f, -1.95f, 0.0f), 1.95f, 0.05f, 0.76f, 8, new Color(0.56f, 0.59f, 0.63f));
        drillNode.AddChild(new MeshInstance3D
        {
            Mesh = drillSt.Commit(),
            MaterialOverride = mat
        });
        pistonNode.AddChild(drillNode);
        root.AddChild(pistonNode);

        // Animated side-mounted spoked flywheel
        var flywheelNode = new Node3D { Name = "Flywheel", Position = new Vector3(1.22f, 3.65f, 0.0f) };
        var wheelSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(wheelSt, Vector3.Zero, new Vector3(0.22f, 1.76f, 0.22f), brass);
        MeshBuilderUtil.AddBox(wheelSt, Vector3.Zero, new Vector3(0.22f, 0.22f, 1.76f), brass);
        for (int i = 0; i < 8; i++)
        {
            float a0 = (i / 8.0f) * Mathf.Tau;
            float a1 = ((i + 1) / 8.0f) * Mathf.Tau;
            Vector3 p0 = new(0.0f, Mathf.Cos(a0) * 0.88f, Mathf.Sin(a0) * 0.88f);
            Vector3 p1 = new(0.0f, Mathf.Cos(a1) * 0.88f, Mathf.Sin(a1) * 0.88f);
            MeshBuilderUtil.AddStrut(wheelSt, p0, p1, 0.18f, ironDark);
        }
        flywheelNode.AddChild(new MeshInstance3D
        {
            Mesh = wheelSt.Commit(),
            MaterialOverride = mat
        });
        root.AddChild(flywheelNode);

        return root;
    }

    /*
     * Builds the Tier 2 Electric Miner with a four-pillar motor housing, cooling fins,
     * twin copper coils, output chute, and an animated 3-jaw RotaryDrill pivot.
     */
    public static Node3D CreateElectricMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ElectricMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var bodySt = MeshBuilderUtil.BeginFlatMesh();
        Color housing = new(0.46f, 0.50f, 0.54f);
        Color darkSteel = new(0.24f, 0.27f, 0.30f);
        Color copperCoil = new(0.68f, 0.40f, 0.22f);

        // Base plinth, foundation skirt, four corner pillars, and diagonal side braces
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(4.60f, 0.32f, 4.60f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, -0.55f, 0.0f), new Vector3(4.20f, 1.10f, 4.20f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(-1.55f, 1.10f, -1.55f), new Vector3(0.54f, 2.20f, 0.54f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(1.55f, 1.10f, -1.55f), new Vector3(0.54f, 2.20f, 0.54f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(-1.55f, 1.10f, 1.55f), new Vector3(0.54f, 2.20f, 0.54f), darkSteel);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(1.55f, 1.10f, 1.55f), new Vector3(0.54f, 2.20f, 0.54f), darkSteel);

        MeshBuilderUtil.AddStrut(bodySt, new Vector3(-1.55f, 0.45f, -1.55f), new Vector3(-1.55f, 2.10f, 1.55f), 0.20f, darkSteel);
        MeshBuilderUtil.AddStrut(bodySt, new Vector3(1.55f, 0.45f, -1.55f), new Vector3(1.55f, 2.10f, 1.55f), 0.20f, darkSteel);

        // Elevated motor housing block and side cooling fins
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 3.25f, 0.0f), new Vector3(3.60f, 2.25f, 3.60f), housing);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 4.46f, 0.0f), new Vector3(3.25f, 0.24f, 3.25f), darkSteel);

        for (int i = -2; i <= 2; i++)
        {
            MeshBuilderUtil.AddBox(bodySt, new Vector3(1.92f, 3.25f, i * 0.58f), new Vector3(0.28f, 1.65f, 0.22f), darkSteel);
            MeshBuilderUtil.AddBox(bodySt, new Vector3(-1.92f, 3.25f, i * 0.58f), new Vector3(0.28f, 1.65f, 0.22f), darkSteel);
        }

        // Roof-mounted copper induction coils and -Z ore output chute
        MeshBuilderUtil.AddFrustumY(bodySt, new Vector3(-0.72f, 4.58f, 0.0f), 0.78f, 0.62f, 0.62f, 8, copperCoil);
        MeshBuilderUtil.AddFrustumY(bodySt, new Vector3(0.72f, 4.58f, 0.0f), 0.78f, 0.62f, 0.62f, 8, copperCoil);
        MeshBuilderUtil.AddBox(bodySt, new Vector3(0.0f, 0.96f, -1.92f), new Vector3(1.48f, 0.98f, 0.98f), darkSteel);

        root.AddChild(new MeshInstance3D
        {
            Name = "MotorHousing",
            Mesh = bodySt.Commit(),
            MaterialOverride = mat
        });

        // Animated 3-jaw rotary drill head
        var drillNode = new Node3D { Name = "RotaryDrill", Position = new Vector3(0.0f, 2.10f, 0.0f) };
        var drillSt = MeshBuilderUtil.BeginFlatMesh();
        Color jawSteel = new(0.62f, 0.65f, 0.69f);

        MeshBuilderUtil.AddFrustumY(drillSt, new Vector3(0.0f, -0.55f, 0.0f), 0.55f, 0.88f, 0.98f, 6, darkSteel);
        for (int i = 0; i < 3; i++)
        {
            float a = (i / 3.0f) * Mathf.Tau;
            Vector3 topP = new(Mathf.Cos(a) * 0.74f, -0.50f, Mathf.Sin(a) * 0.74f);
            Vector3 tipP = new(Mathf.Cos(a + 0.25f) * 0.12f, -2.02f, Mathf.Sin(a + 0.25f) * 0.12f);
            MeshBuilderUtil.AddStrut(drillSt, topP, tipP, 0.32f, jawSteel);
        }

        drillNode.AddChild(new MeshInstance3D
        {
            Mesh = drillSt.Commit(),
            MaterialOverride = mat
        });
        root.AddChild(drillNode);

        return root;
    }

    /*
     * Builds the Tier 3 Laser-Optic Miner with an A-frame titanium gantry, overhead
     * focusing emitter ring, output chute, and a translucent emissive LaserBeam cylinder.
     */
    public static Node3D CreateLaserOpticMiner(Material? metalMat = null)
    {
        var root = new Node3D { Name = "LaserOpticMiner" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var gantrySt = MeshBuilderUtil.BeginFlatMesh();
        Color titaniumLight = new(0.60f, 0.64f, 0.70f);
        Color titaniumDark = new(0.25f, 0.29f, 0.34f);
        Color goldTrim = new(0.78f, 0.62f, 0.22f);

        // Base plinth, foundation skirt, and twin side track skids
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(4.90f, 0.32f, 4.60f), titaniumDark);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(0.0f, -0.55f, 0.0f), new Vector3(4.50f, 1.10f, 4.20f), titaniumDark);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(-1.95f, 0.27f, 0.0f), new Vector3(0.88f, 0.54f, 3.85f), titaniumDark);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(1.95f, 0.27f, 0.0f), new Vector3(0.88f, 0.54f, 3.85f), titaniumDark);

        // Four angled A-frame gantry legs and mid-height cross ties
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(-1.95f, 0.45f, -1.42f), new Vector3(-1.45f, 5.85f, -0.75f), 0.34f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(-1.95f, 0.45f, 1.42f), new Vector3(-1.45f, 5.85f, 0.75f), 0.34f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(1.95f, 0.45f, -1.42f), new Vector3(1.45f, 5.85f, -0.75f), 0.34f, titaniumLight);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(1.95f, 0.45f, 1.42f), new Vector3(1.45f, 5.85f, 0.75f), 0.34f, titaniumLight);

        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(-1.72f, 3.15f, -1.08f), new Vector3(-1.72f, 3.15f, 1.08f), 0.22f, titaniumDark);
        MeshBuilderUtil.AddStrut(gantrySt, new Vector3(1.72f, 3.15f, -1.08f), new Vector3(1.72f, 3.15f, 1.08f), 0.22f, titaniumDark);

        // Overhead bridge, focusing emitter bell, gold trim ring, and -Z output chute
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(0.0f, 5.85f, 0.0f), new Vector3(3.65f, 0.72f, 2.15f), titaniumLight);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(-1.25f, 6.38f, 0.0f), new Vector3(0.75f, 0.42f, 1.65f), titaniumDark);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(1.25f, 6.38f, 0.0f), new Vector3(0.75f, 0.42f, 1.65f), titaniumDark);

        MeshBuilderUtil.AddFrustumY(gantrySt, new Vector3(0.0f, 4.78f, 0.0f), 0.92f, 1.05f, 0.82f, 8, titaniumDark);
        MeshBuilderUtil.AddFrustumY(gantrySt, new Vector3(0.0f, 4.50f, 0.0f), 0.28f, 1.15f, 1.15f, 8, goldTrim);
        MeshBuilderUtil.AddBox(gantrySt, new Vector3(0.0f, 0.96f, -1.92f), new Vector3(1.48f, 0.96f, 0.98f), titaniumDark);

        root.AddChild(new MeshInstance3D
        {
            Name = "TitaniumGantry",
            Mesh = gantrySt.Commit(),
            MaterialOverride = mat
        });

        // Emissive cyan vertical laser beam
        var beamSt = MeshBuilderUtil.BeginFlatMesh();
        Color laserCyan = new(0.24f, 0.92f, 0.98f);
        MeshBuilderUtil.AddFrustumY(beamSt, Vector3.Zero, 4.78f, 0.34f, 0.44f, 8, laserCyan, capBottom: false, capTop: false);

        root.AddChild(new MeshInstance3D
        {
            Name = "LaserBeam",
            Mesh = beamSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(laserCyan, 3.6f, 0.76f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        return root;
    }
}
