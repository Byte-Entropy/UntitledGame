using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D node factory for mid- and late-game processing machines
 * (Smelter, Chemical Reactor, and PCB Assembler) sharing a modular ribbed base chassis.
 */
public static class ProcessingMachineFactory
{
    /*
     * Builds the industrial Smelter with a modular base, dual cross-braced exhaust
     * smokestacks, and a front emissive FireboxEmissive grate.
     */
    public static Node3D CreateSmelter(Material? metalMat = null)
    {
        var root = new Node3D { Name = "Smelter" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.42f, 0.44f, 0.47f);
        Color darkTrim = new(0.22f, 0.24f, 0.27f);
        Color accent = new(0.64f, 0.44f, 0.24f);

        // Modular base chassis with belt intake/output ports
        AddModularBase(st, width: 6.6f, depth: 6.6f, height: 3.6f, bodyMetal, darkTrim);

        // Upper deck cap and twin cross-braced exhaust chimneys
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.85f, 0.0f), new Vector3(5.8f, 0.52f, 5.8f), darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-1.45f, 3.90f, 1.05f), 3.90f, 0.78f, 0.56f, 8, darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(-1.45f, 7.80f, 1.05f), 0.32f, 0.68f, 0.64f, 8, accent);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(1.45f, 3.90f, 1.05f), 3.10f, 0.64f, 0.48f, 8, darkTrim);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(1.45f, 7.00f, 1.05f), 0.26f, 0.56f, 0.52f, 8, accent);
        MeshBuilderUtil.AddStrut(st, new Vector3(-1.45f, 6.20f, 1.05f), new Vector3(1.45f, 6.20f, 1.05f), 0.26f, darkTrim);

        root.AddChild(new MeshInstance3D
        {
            Name = "SmelterBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        // Emissive front furnace firebox window
        var glowSt = MeshBuilderUtil.BeginFlatMesh();
        Color ember = new(1.0f, 0.44f, 0.10f);
        MeshBuilderUtil.AddBox(glowSt, new Vector3(0.0f, 1.95f, -3.34f), new Vector3(2.85f, 0.88f, 0.14f), ember);
        root.AddChild(new MeshInstance3D
        {
            Name = "FireboxEmissive",
            Mesh = glowSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(ember, 2.8f)
        });

        return root;
    }

    /*
     * Builds the Chemical Reactor with an extended modular base, side fluid pipe ports,
     * twin caged reaction vessels, overhead manifold piping, translucent FluidTankShells,
     * and interior TankFluidCores.
     */
    public static Node3D CreateChemicalReactor(Material? metalMat = null)
    {
        var root = new Node3D { Name = "ChemicalReactor" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.45f, 0.49f, 0.53f);
        Color darkTrim = new(0.24f, 0.27f, 0.30f);
        Color brassPipe = new(0.72f, 0.56f, 0.26f);

        // Extended modular base chassis and side brass fluid ports
        AddModularBase(st, width: 6.6f, depth: 9.6f, height: 2.95f, bodyMetal, darkTrim);

        MeshBuilderUtil.AddCylinderZ(st, new Vector3(3.38f, 1.05f, 2.35f), 0.65f, 0.34f, 6, brassPipe);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(-3.38f, 1.05f, -2.35f), 0.65f, 0.34f, 6, brassPipe);

        // Twin tank pedestals, top caps, corner cages, and overhead bridge pipe
        for (int side = -1; side <= 1; side += 2)
        {
            float zOff = side * 2.35f;
            MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 2.95f, zOff), 0.34f, 1.88f, 1.88f, 8, darkTrim);
            MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 6.45f, zOff), 0.38f, 1.88f, 1.56f, 8, darkTrim);
            MeshBuilderUtil.AddStrut(st, new Vector3(0.0f, 6.75f, zOff), new Vector3(0.0f, 7.15f, 0.0f), 0.32f, brassPipe);

            for (int c = 0; c < 4; c++)
            {
                float a = (c / 4.0f) * Mathf.Tau + Mathf.Pi * 0.25f;
                Vector3 bot = new(Mathf.Cos(a) * 1.85f, 3.15f, zOff + Mathf.Sin(a) * 1.85f);
                Vector3 top = new(Mathf.Cos(a) * 1.85f, 6.55f, zOff + Mathf.Sin(a) * 1.85f);
                MeshBuilderUtil.AddStrut(st, bot, top, 0.22f, darkTrim);
            }
        }

        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.0f, 7.15f, 0.0f), 4.90f, 0.26f, 6, brassPipe);

        root.AddChild(new MeshInstance3D
        {
            Name = "ReactorBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        // Translucent outer tank cylinder shells
        var glassSt = MeshBuilderUtil.BeginFlatMesh();
        Color tankCasing = new(0.42f, 0.48f, 0.51f);
        MeshBuilderUtil.AddFrustumY(glassSt, new Vector3(0.0f, 3.29f, -2.35f), 3.16f, 1.72f, 1.72f, 8, tankCasing, capBottom: false, capTop: false);
        MeshBuilderUtil.AddFrustumY(glassSt, new Vector3(0.0f, 3.29f, 2.35f), 3.16f, 1.72f, 1.72f, 8, tankCasing, capBottom: false, capTop: false);

        root.AddChild(new MeshInstance3D
        {
            Name = "FluidTankShells",
            Mesh = glassSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadFluidShellMaterial()
        });

        // Colored chemical fluid columns inside each tank
        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        Color chemGreen = new(0.32f, 0.82f, 0.50f);
        MeshBuilderUtil.AddFrustumY(fluidSt, new Vector3(0.0f, 3.35f, -2.35f), 2.25f, 1.48f, 1.48f, 8, chemGreen);
        MeshBuilderUtil.AddFrustumY(fluidSt, new Vector3(0.0f, 3.35f, 2.35f), 1.90f, 1.48f, 1.48f, 8, new Color(0.74f, 0.84f, 0.28f));

        root.AddChild(new MeshInstance3D
        {
            Name = "TankFluidCores",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
        });

        return root;
    }

    /*
     * Builds the PCB Assembler with an extended modular base, green PCB workbed,
     * overhead gantry arch, side fluid port, and an articulated SolderArm pivot with an emissive tip.
     */
    public static Node3D CreatePcbAssembler(Material? metalMat = null)
    {
        var root = new Node3D { Name = "PcbAssembler" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadHeavyMachineMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color bodyMetal = new(0.48f, 0.52f, 0.56f);
        Color darkTrim = new(0.24f, 0.27f, 0.31f);
        Color pcbGreen = new(0.18f, 0.48f, 0.26f);

        // Extended modular base chassis
        AddModularBase(st, width: 6.6f, depth: 9.6f, height: 2.75f, bodyMetal, darkTrim);

        // Workbed platen and green PCB substrate
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 2.92f, 0.0f), new Vector3(4.60f, 0.34f, 6.40f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 3.16f, 0.0f), new Vector3(3.40f, 0.12f, 4.60f), pcbGreen);

        // Rear overhead gantry arch
        MeshBuilderUtil.AddBox(st, new Vector3(-2.65f, 4.05f, -2.65f), new Vector3(0.62f, 2.60f, 0.62f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(2.65f, 4.05f, -2.65f), new Vector3(0.62f, 2.60f, 0.62f), darkTrim);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 5.25f, -2.65f), new Vector3(5.90f, 0.48f, 0.72f), darkTrim);

        // Robotic arm mounting pedestal and +X side fluid port
        MeshBuilderUtil.AddBox(st, new Vector3(-2.45f, 3.45f, 0.0f), new Vector3(0.88f, 1.45f, 1.85f), darkTrim);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(3.38f, 1.05f, 0.0f), 0.65f, 0.34f, 6, new Color(0.72f, 0.56f, 0.26f));

        root.AddChild(new MeshInstance3D
        {
            Name = "AssemblerBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        // Animated articulated soldering arm pivot
        var armPivot = new Node3D
        {
            Name = "SolderArm",
            Position = new Vector3(-2.35f, 4.25f, 0.0f)
        };
        var armSt = MeshBuilderUtil.BeginFlatMesh();
        Color armYellow = new(0.80f, 0.62f, 0.20f);

        MeshBuilderUtil.AddFrustumY(armSt, new Vector3(0.0f, -0.22f, 0.0f), 0.52f, 0.48f, 0.48f, 8, darkTrim);
        MeshBuilderUtil.AddStrut(armSt, Vector3.Zero, new Vector3(1.42f, 1.38f, 0.0f), 0.36f, armYellow);
        MeshBuilderUtil.AddStrut(armSt, new Vector3(1.42f, 1.38f, 0.0f), new Vector3(2.45f, -0.52f, 0.0f), 0.28f, bodyMetal);
        MeshBuilderUtil.AddFrustumY(armSt, new Vector3(2.45f, -1.04f, 0.0f), 0.55f, 0.08f, 0.18f, 6, darkTrim);

        armPivot.AddChild(new MeshInstance3D
        {
            Name = "ArmMesh",
            Mesh = armSt.Commit(),
            MaterialOverride = mat
        });

        // Emissive cyan soldering arc tip
        var tipSt = MeshBuilderUtil.BeginFlatMesh();
        Color solderGlow = new(0.28f, 0.92f, 1.0f);
        MeshBuilderUtil.AddBox(tipSt, new Vector3(2.45f, -1.08f, 0.0f), new Vector3(0.16f, 0.16f, 0.16f), solderGlow);
        armPivot.AddChild(new MeshInstance3D
        {
            Name = "SolderTipEmissive",
            Mesh = tipSt.Commit(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(solderGlow, 3.2f)
        });

        root.AddChild(armPivot);
        return root;
    }

    /*
     * Appends the shared heavy machine base: plinth, main body block, side structural ribs,
     * single -Z output belt port, and 2 or 3 +Z input belt ports depending on machine depth.
     */
    private static void AddModularBase(SurfaceTool st, float width, float depth, float height, Color bodyColor, Color trimColor)
    {
        // Foundation plinth and main machine block
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.25f, 0.0f), new Vector3(width + 0.36f, 0.50f, depth + 0.36f), trimColor);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.50f + (height - 0.50f) * 0.5f, 0.0f), new Vector3(width, height - 0.50f, depth), bodyColor);

        // Vertical side reinforcing ribs
        float hx = width * 0.5f;
        float hz = depth * 0.5f;
        int ribs = depth > 8.0f ? 3 : 2;
        for (int i = 0; i < ribs; i++)
        {
            float z = ribs == 2 ? (i == 0 ? -1.8f : 1.8f) : (-3.0f + i * 3.0f);
            MeshBuilderUtil.AddBox(st, new Vector3(-hx - 0.14f, height * 0.52f, z), new Vector3(0.32f, height * 0.92f, 0.52f), trimColor);
            MeshBuilderUtil.AddBox(st, new Vector3(hx + 0.14f, height * 0.52f, z), new Vector3(0.32f, height * 0.92f, 0.52f), trimColor);
        }

        // Front (-Z) belt output hood and rear (+Z) belt input hoods
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.88f, -hz - 0.20f), new Vector3(1.85f, 1.18f, 0.44f), trimColor);
        if (depth > 8.0f)
        {
            MeshBuilderUtil.AddBox(st, new Vector3(-1.85f, 0.88f, hz + 0.20f), new Vector3(1.18f, 1.12f, 0.44f), trimColor);
            MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.88f, hz + 0.20f), new Vector3(1.18f, 1.12f, 0.44f), trimColor);
            MeshBuilderUtil.AddBox(st, new Vector3(1.85f, 0.88f, hz + 0.20f), new Vector3(1.18f, 1.12f, 0.44f), trimColor);
        }
        else
        {
            MeshBuilderUtil.AddBox(st, new Vector3(-1.25f, 0.88f, hz + 0.20f), new Vector3(1.22f, 1.12f, 0.44f), trimColor);
            MeshBuilderUtil.AddBox(st, new Vector3(1.25f, 0.88f, hz + 0.20f), new Vector3(1.22f, 1.12f, 0.44f), trimColor);
        }
    }
}
