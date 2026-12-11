using Godot;

namespace Craftory.Rendering.Structures;

public static class ProcessingMachineFactory
{
    public static Node3D CreateSmelter(Material? metalMat = null)
    {
        var root = new Node3D { Name = "Smelter" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.48f, 0.50f, 0.53f);
        Color darkTrim = new(0.28f, 0.30f, 0.33f);
        Color accent = new(0.60f, 0.44f, 0.28f);

        AddModularBase(st, width: 4.6f, depth: 4.6f, height: 2.2f, bodyMetal, darkTrim);

        MeshBuilderUtil.AddFrustumY(st, new Vector3(-0.95f, 2.2f, 0.65f), 2.55f, 0.52f, 0.38f, 8, darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-0.95f, 4.75f, 0.65f), 0.20f, 0.45f, 0.44f, 8, accent);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.95f, 2.2f, 0.65f), 2.05f, 0.44f, 0.34f, 8, darkTrim);

        root.AddChild(new MeshInstance3D
        {
            Name = "SmelterBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        var glowSt = MeshBuilderUtil.BeginFlatMesh();
        Color ember = new(1.0f, 0.44f, 0.10f);
        MeshBuilderUtil.AddBox(glowSt, new Vector3(0.0f, 1.15f, -2.32f), new Vector3(1.85f, 0.52f, 0.08f), ember);
        root.AddChild(new MeshInstance3D
        {
            Name = "FireboxEmissive",
            Mesh = glowSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(ember, 2.6f)
        });

        return root;
    }

    public static Node3D CreateChemicalReactor(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ChemicalReactor" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.52f, 0.56f, 0.59f);
        Color darkTrim = new(0.30f, 0.33f, 0.36f);
        Color brassPipe = new(0.72f, 0.58f, 0.28f);

        AddModularBase(st, width: 4.6f, depth: 7.0f, height: 1.95f, bodyMetal, darkTrim);

        for (int side = -1; side <= 1; side += 2)
        {
            float zOff = side * 1.65f;
            MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.95f, zOff), 0.22f, 1.28f, 1.28f, 8, darkTrim);
            MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 4.15f, zOff), 0.24f, 1.28f, 1.10f, 8, darkTrim);
            MeshBuilderUtil.AddStrut(st, new Vector3(0.0f, 4.35f, zOff), new Vector3(0.0f, 4.65f, 0.0f), 0.22f, brassPipe);
        }

        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 4.65f, 0.0f), 3.4f, 0.16f, 6, brassPipe);

        root.AddChild(new MeshInstance3D
        {
            Name = "ReactorBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        var glassSt = MeshBuilderUtil.BeginFlatMesh();
        Color glassTint = new(0.68f, 0.90f, 0.86f);
        MeshBuilderUtil.AddFrustumY(glassSt, new Vector3(0.0f, 2.17f, -1.65f), 1.98f, 1.18f, 1.18f, 8, glassTint, capBottom: false, capTop: false);
        MeshBuilderUtil.AddFrustumY(glassSt, new Vector3(0.0f, 2.17f, 1.65f), 1.98f, 1.18f, 1.18f, 8, glassTint, capBottom: false, capTop: false);

        root.AddChild(new MeshInstance3D
        {
            Name = "GlassTanks",
            Mesh = glassSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateGlassMaterial(glassTint, 0.38f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        Color chemGreen = new(0.32f, 0.82f, 0.50f);
        MeshBuilderUtil.AddFrustumY(fluidSt, new Vector3(0.0f, 2.22f, -1.65f), 1.35f, 1.02f, 1.02f, 8, chemGreen);
        MeshBuilderUtil.AddFrustumY(fluidSt, new Vector3(0.0f, 2.22f, 1.65f), 1.15f, 1.02f, 1.02f, 8, new Color(0.74f, 0.84f, 0.28f));

        root.AddChild(new MeshInstance3D
        {
            Name = "TankFluidCores",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
        });

        return root;
    }

    public static Node3D CreatePcbAssembler(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PcbAssembler" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.56f, 0.60f, 0.64f);
        Color darkTrim = new(0.28f, 0.31f, 0.35f);
        Color pcbGreen = new(0.18f, 0.48f, 0.26f);

        AddModularBase(st, width: 4.6f, depth: 7.0f, height: 1.80f, bodyMetal, darkTrim);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 1.92f, 0.0f), new Vector3(3.10f, 0.22f, 4.40f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 2.08f, 0.0f), new Vector3(2.20f, 0.08f, 3.00f), pcbGreen);

        MeshBuilderUtil.AddBox(st, new Vector3(-1.75f, 2.35f, 0.0f), new Vector3(0.55f, 1.10f, 1.20f), darkTrim);

        root.AddChild(new MeshInstance3D
        {
            Name = "AssemblerBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        var armPivot = new Node3D
        {
            Name = "SolderArm",
            Position = new Vector3(-1.60f, 2.85f, 0.0f)
        };
        var armSt = MeshBuilderUtil.BeginFlatMesh();
        Color armYellow = new(0.80f, 0.62f, 0.20f);

        MeshBuilderUtil.AddFrustumY(armSt, new Vector3(0.0f, -0.15f, 0.0f), 0.35f, 0.32f, 0.32f, 8, darkTrim);
        MeshBuilderUtil.AddStrut(armSt, Vector3.Zero, new Vector3(0.95f, 0.95f, 0.0f), 0.24f, armYellow);
        MeshBuilderUtil.AddStrut(armSt, new Vector3(0.95f, 0.95f, 0.0f), new Vector3(1.65f, -0.35f, 0.0f), 0.18f, bodyMetal);
        MeshBuilderUtil.AddFrustumY(armSt, new Vector3(1.65f, -0.70f, 0.0f), 0.38f, 0.05f, 0.12f, 6, darkTrim);

        armPivot.AddChild(new MeshInstance3D
        {
            Name = "ArmMesh",
            Mesh = armSt.Commit(),
            MaterialOverride = mat
        });

        var tipSt = MeshBuilderUtil.BeginFlatMesh();
        Color solderGlow = new(0.28f, 0.92f, 1.0f);
        MeshBuilderUtil.AddBox(tipSt, new Vector3(1.65f, -0.72f, 0.0f), new Vector3(0.10f, 0.10f, 0.10f), solderGlow);
        armPivot.AddChild(new MeshInstance3D
        {
            Name = "SolderTipEmissive",
            Mesh = tipSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(solderGlow, 3.0f)
        });

        root.AddChild(armPivot);
        return root;
    }

    private static void AddModularBase(SurfaceTool st, float width, float depth, float height, Color bodyColor, Color trimColor)
    {
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(width + 0.18f, 0.32f, depth + 0.18f), trimColor);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.32f + (height - 0.32f) * 0.5f, 0.0f), new Vector3(width, height - 0.32f, depth), bodyColor);

        float hz = depth * 0.5f;
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.65f, -hz - 0.12f), new Vector3(1.25f, 0.85f, 0.26f), trimColor);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.65f, hz + 0.12f), new Vector3(1.25f, 0.85f, 0.26f), trimColor);
    }
}
