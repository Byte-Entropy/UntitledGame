using System;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural view builder for world mineral deposits (cracked ground disk + ore crystal spires).
 */
public static class MineralDepositView
{
    /*
     * Creates a terrain-aligned Node3D for a MineralDeposit with a deterministic spike
     * ArrayMesh and an optional StaticBody3D collider tagged with "deposit_id".
     */
    public static Node3D CreateDepositNode(
        MineralDeposit deposit,
        InfiniteWorldGenerator gen,
        Material? material,
        bool createCollider)
    {
        var root = new Node3D
        {
            Name = $"Deposit_{deposit.Id}_{deposit.Ore}",
            Position = new Vector3(deposit.WorldX, deposit.WorldY, deposit.WorldZ)
        };

        Vector3 normal = EstimateTerrainNormal(gen, deposit.WorldX, deposit.WorldZ);
        root.Basis = AlignUp(normal, (float)(InfiniteWorldGenerator.Hash01(deposit.GridX, deposit.GridZ, 77) * Mathf.Tau));

        var meshInst = new MeshInstance3D
        {
            Name = "CrackAndRocksMesh",
            Mesh = BuildDiskOfSpikesMesh(deposit.Ore, deposit.Id * 313 + deposit.GridX * 17 + deposit.GridZ),
            MaterialOverride = material
        };
        root.AddChild(meshInst);

        if (createCollider)
        {
            var body = new StaticBody3D { Name = "DepositCollider" };
            body.SetMeta("deposit_id", deposit.Id);

            var shape = new CollisionShape3D
            {
                Position = new Vector3(0.0f, 0.75f, 0.0f),
                Shape = new CylinderShape3D { Radius = 4.3f, Height = 2.0f }
            };
            body.AddChild(shape);
            root.AddChild(body);
        }

        return root;
    }

    /*
     * Builds a flat-shaded ArrayMesh combining a jagged dark fissure disk and three
     * concentric rings of ore-colored crystal spires.
     */
    private static ArrayMesh BuildDiskOfSpikesMesh(OreType ore, int seed)
    {
        var rng = new Random(seed);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color crackCore = new(0.08f, 0.08f, 0.08f);
        Color crackRim = new(0.18f, 0.17f, 0.16f);
        Color oreBase = WorldPalette.GetOreColor(ore);

        const int segs = 16;
        Vector3 center = new(0.0f, 0.14f, 0.0f);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.Tau;
            float a1 = ((i + 1) / (float)segs) * Mathf.Tau;
            float aMid = (a0 + a1) * 0.5f;

            float innerR = 2.4f + (float)rng.NextDouble() * 0.45f;
            float outerR = 4.1f + (float)rng.NextDouble() * 0.85f;

            Vector3 pIn0 = new(Mathf.Cos(a0) * innerR, 0.10f, Mathf.Sin(a0) * innerR);
            Vector3 pIn1 = new(Mathf.Cos(a1) * innerR, 0.10f, Mathf.Sin(a1) * innerR);
            Vector3 pOut = new(Mathf.Cos(aMid) * outerR, -0.08f, Mathf.Sin(aMid) * outerR);

            AddTri(st, center, pIn1, pIn0, crackCore);
            AddTri(st, pIn0, pIn1, pOut, crackRim);
        }

        AddSpikeRing(st, rng, oreBase, count: 3, minR: 0.0f, maxR: 0.9f, minBase: 0.85f, maxBase: 1.25f, minH: 1.25f, maxH: 1.85f);
        AddSpikeRing(st, rng, oreBase, count: 8, minR: 1.2f, maxR: 2.3f, minBase: 0.65f, maxBase: 1.05f, minH: 0.90f, maxH: 1.50f);
        AddSpikeRing(st, rng, oreBase, count: 12, minR: 2.5f, maxR: 3.7f, minBase: 0.50f, maxBase: 0.85f, minH: 0.55f, maxH: 1.10f);

        return st.Commit();
    }

    /*
     * Scatters a ring of tilted, shade-varied crystal spires within [minR, maxR]
     * around the deposit center.
     */
    private static void AddSpikeRing(
        SurfaceTool st,
        Random rng,
        Color oreBase,
        int count,
        float minR,
        float maxR,
        float minBase,
        float maxBase,
        float minH,
        float maxH)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * Mathf.Tau + ((float)rng.NextDouble() - 0.5f) * (Mathf.Tau / count) * 0.55f;
            float dist = minR + (float)rng.NextDouble() * (maxR - minR);
            float rx = Mathf.Cos(angle) * dist;
            float rz = Mathf.Sin(angle) * dist;

            float baseRadius = minBase + (float)rng.NextDouble() * (maxBase - minBase);
            float height = minH + (float)rng.NextDouble() * (maxH - minH);
            float tiltX = Mathf.Cos(angle) * (0.15f + (float)rng.NextDouble() * 0.35f);
            float tiltZ = Mathf.Sin(angle) * (0.15f + (float)rng.NextDouble() * 0.35f);

            float shade = 0.84f + (float)rng.NextDouble() * 0.30f;
            Color rockColor = new(
                Mathf.Clamp(oreBase.R * shade, 0f, 1f),
                Mathf.Clamp(oreBase.G * shade, 0f, 1f),
                Mathf.Clamp(oreBase.B * shade, 0f, 1f)
            );

            AddCrystalSpire(st, new Vector3(rx, -0.15f, rz), baseRadius, height, tiltX, tiltZ, 5, rockColor);
        }
    }

    /*
     * Appends a single n-sided tilted pyramid spire with alternating face brightness
     * to emphasize low-poly facets.
     */
    private static void AddCrystalSpire(
        SurfaceTool st,
        Vector3 origin,
        float radius,
        float height,
        float tiltX,
        float tiltZ,
        int sides,
        Color color)
    {
        Vector3 apex = origin + new Vector3(tiltX, height, tiltZ);

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            Vector3 p0 = origin + new Vector3(Mathf.Cos(a0) * radius, 0.0f, Mathf.Sin(a0) * radius);
            Vector3 p1 = origin + new Vector3(Mathf.Cos(a1) * radius, 0.0f, Mathf.Sin(a1) * radius);

            Color faceColor = i % 2 == 0 ? color : color * 0.88f;
            AddTri(st, apex, p0, p1, faceColor);
        }
    }

    /*
     * Emits a single flat-shaded vertex-colored triangle with a computed outward normal.
     */
    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    /*
     * Estimates the terrain surface normal at (wx, wz) via central finite differences
     * over half a tile width.
     */
    private static Vector3 EstimateTerrainNormal(InfiniteWorldGenerator gen, float wx, float wz)
    {
        float eps = gen.TileSize * 0.5f;
        float hL = gen.SampleHeight(wx - eps, wz);
        float hR = gen.SampleHeight(wx + eps, wz);
        float hD = gen.SampleHeight(wx, wz - eps);
        float hU = gen.SampleHeight(wx, wz + eps);
        return new Vector3(hL - hR, 2.0f * eps, hD - hU).Normalized();
    }

    /*
     * Constructs an orthonormal Basis whose +Y axis matches up and whose heading
     * aligns with yaw around the surface normal.
     */
    private static Basis AlignUp(Vector3 up, float yaw)
    {
        Vector3 forward = new(Mathf.Sin(yaw), 0.0f, Mathf.Cos(yaw));
        Vector3 right = up.Cross(forward).Normalized();
        if (right.LengthSquared() < 0.001f) right = Vector3.Right;
        forward = right.Cross(up).Normalized();
        return new Basis(right, up, forward);
    }
}
