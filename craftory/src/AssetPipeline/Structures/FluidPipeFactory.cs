using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Procedural 3D mesh and node factory for straight fluid pipes, curved corners,
 * emissive fluid-level strips, and vertical support posts.
 */
public static class FluidPipeFactory
{
    public const float CellSize = 2.5f;
    public const float PipeRadius = 0.34f;
    public const float FlangeRadius = 0.44f;

    /*
     * Creates a straight fluid pipe Node3D combining the metal pipe shell and an emissive fluid indicator strip.
     */
    public static Node3D CreateStraightPipe(Material? metalMat = null, Color? fluidColor = null)
    {
        var root = new Node3D { Name = "FluidPipe" };
        Material mat = metalMat ?? MeshBuilderUtil.LoadMetalMaterial();

        // Outer metal pipe shell
        root.AddChild(new MeshInstance3D
        {
            Name = "PipeShell",
            Mesh = BuildStraightPipeMesh(),
            MaterialOverride = mat
        });

        // Emissive fluid level strip along top and sides
        Color fCol = fluidColor ?? new Color(0.22f, 0.72f, 0.80f);
        root.AddChild(new MeshInstance3D
        {
            Name = "FluidLevelMesh",
            Mesh = BuildIndicatorStripMesh(),
            MaterialOverride = MeshBuilderUtil.CreateEmissiveMaterial(fCol, 1.3f, 0.72f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        return root;
    }

    /*
     * Builds a Z-aligned hexagonal straight pipe mesh with end flanges and a center brass clamp.
     */
    public static ArrayMesh BuildStraightPipeMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color pipeMetal = new(0.50f, 0.55f, 0.58f);
        Color flangeMetal = new(0.36f, 0.40f, 0.43f);
        Color brassClamp = new(0.70f, 0.56f, 0.26f);

        // Main tube, front/back end flanges, and center brass collar
        Vector3 center = new(0.0f, 0.48f, 0.0f);
        MeshBuilderUtil.AddCylinderZ(st, center, CellSize, PipeRadius, 6, pipeMetal, capEnds: false);
        MeshBuilderUtil.AddCylinderZ(st, center + new Vector3(0.0f, 0.0f, -CellSize * 0.5f + 0.09f), 0.18f, FlangeRadius, 6, flangeMetal);
        MeshBuilderUtil.AddCylinderZ(st, center + new Vector3(0.0f, 0.0f, CellSize * 0.5f - 0.09f), 0.18f, FlangeRadius, 6, flangeMetal);
        MeshBuilderUtil.AddCylinderZ(st, center, 0.20f, PipeRadius + 0.05f, 6, brassClamp, capEnds: false);

        return st.Commit();
    }

    /*
     * Builds top and side sight-glass strips used to display fluid color and fill level.
     */
    public static ArrayMesh BuildIndicatorStripMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.83f, 0.0f), new Vector3(0.16f, 0.06f, CellSize * 0.62f), Colors.White);
        MeshBuilderUtil.AddBox(st, new Vector3(0.34f, 0.52f, 0.0f), new Vector3(0.05f, 0.14f, CellSize * 0.52f), Colors.White);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.34f, 0.52f, 0.0f), new Vector3(0.05f, 0.14f, CellSize * 0.52f), Colors.White);
        return st.Commit();
    }

    /*
     * Builds a 90-degree segmented pipe elbow turning left or right with flanged connection ends.
     */
    public static ArrayMesh BuildPipeCornerMesh(bool turnRight)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color pipeMetal = new(0.50f, 0.55f, 0.58f);
        Color flangeMetal = new(0.36f, 0.40f, 0.43f);

        // Sweep 6 straight strut segments around the 90-degree turn pivot
        const int segs = 6;
        float half = CellSize * 0.5f;
        Vector3 pivot = turnRight ? new Vector3(half, 0.48f, half) : new Vector3(-half, 0.48f, half);

        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs;
            float t1 = (i + 1) / (float)segs;

            float a0 = turnRight ? Mathf.Pi + t0 * (Mathf.Pi * 0.5f) : -t0 * (Mathf.Pi * 0.5f);
            float a1 = turnRight ? Mathf.Pi + t1 * (Mathf.Pi * 0.5f) : -t1 * (Mathf.Pi * 0.5f);

            Vector3 p0 = pivot + new Vector3(Mathf.Cos(a0) * half, 0.0f, Mathf.Sin(a0) * half);
            Vector3 p1 = pivot + new Vector3(Mathf.Cos(a1) * half, 0.0f, Mathf.Sin(a1) * half);

            MeshBuilderUtil.AddStrut(st, p0, p1, PipeRadius * 1.85f, pipeMetal);

            if (i == 0 || i == segs - 1)
            {
                Vector3 fPos = i == 0 ? p0 : p1;
                MeshBuilderUtil.AddBox(st, fPos, new Vector3(FlangeRadius * 1.75f, FlangeRadius * 1.75f, 0.22f), flangeMetal);
            }
        }

        return st.Commit();
    }

    /*
     * Builds a vertical support post with a widened footing pad for elevated pipe runs.
     */
    public static ArrayMesh BuildPipePostMesh(float postHeight)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color postMetal = new(0.38f, 0.41f, 0.44f);
        float h = Mathf.Max(0.2f, postHeight);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, -h * 0.5f + 0.14f, 0.0f), new Vector3(0.22f, h, 0.22f), postMetal);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, -h + 0.22f, 0.0f), new Vector3(0.68f, 0.16f, 0.68f), postMetal * 0.85f);
        return st.Commit();
    }
}
