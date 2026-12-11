using System;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class MineralDepositView
{
    public static Node3D CreateDepositNode(
        MineralDeposit deposit,
        WorldGrid grid,
        Material? material,
        bool createCollider)
    {
        var root = new Node3D
        {
            Name = $"Deposit_{deposit.Id}_{deposit.Ore}",
            Position = new Vector3(deposit.WorldX, deposit.WorldY, deposit.WorldZ)
        };

        Vector3 normal = EstimateTerrainNormal(grid, deposit.WorldX, deposit.WorldZ);
        root.Basis = AlignUp(normal, (float)(WorldGrid.Hash01(deposit.GridX, deposit.GridZ, 77) * Mathf.Tau));

        var meshInst = new MeshInstance3D
        {
            Name = "CrackAndRocksMesh",
            Mesh = BuildCrackAndRocksMesh(deposit.Ore, deposit.Id * 313 + deposit.GridX * 17 + deposit.GridZ),
            MaterialOverride = material
        };
        root.AddChild(meshInst);

        if (createCollider)
        {
            var body = new StaticBody3D { Name = "DepositCollider" };
            body.SetMeta("deposit_id", deposit.Id);

            var shape = new CollisionShape3D
            {
                Position = new Vector3(0.0f, 0.45f, 0.0f),
                Shape = new CylinderShape3D { Radius = 1.75f, Height = 1.2f }
            };
            body.AddChild(shape);
            root.AddChild(body);
        }

        return root;
    }

    private static ArrayMesh BuildCrackAndRocksMesh(OreType ore, int seed)
    {
        var rng = new Random(seed);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color crackDark = new(0.09f, 0.08f, 0.08f);
        Color crackRim = new(0.20f, 0.19f, 0.18f);
        Color oreBase = WorldPalette.GetOreColor(ore);

        const int arms = 8;
        Vector3 center = new(0.0f, 0.07f, 0.0f);
        for (int i = 0; i < arms; i++)
        {
            float a0 = (i / (float)arms) * Mathf.Tau;
            float aMid = a0 + (Mathf.Tau / arms) * 0.45f;
            float a1 = ((i + 1) / (float)arms) * Mathf.Tau;

            float outerR = 1.35f + (float)rng.NextDouble() * 0.85f;
            float innerR = 0.42f + (float)rng.NextDouble() * 0.25f;

            Vector3 pInner0 = new(Mathf.Cos(a0) * innerR, 0.06f, Mathf.Sin(a0) * innerR);
            Vector3 pTip = new(Mathf.Cos(aMid) * outerR, 0.02f, Mathf.Sin(aMid) * outerR);
            Vector3 pInner1 = new(Mathf.Cos(a1) * innerR, 0.06f, Mathf.Sin(a1) * innerR);

            AddTri(st, center, pInner1, pInner0, crackDark);
            AddTri(st, pInner0, pInner1, pTip, crackRim);
        }

        int rockCount = 5 + rng.Next(3);
        for (int r = 0; r < rockCount; r++)
        {
            float angle = (r / (float)rockCount) * Mathf.Tau + (float)rng.NextDouble() * 0.45f;
            float dist = r == 0 ? 0.12f : 0.45f + (float)rng.NextDouble() * 0.85f;
            float rx = Mathf.Cos(angle) * dist;
            float rz = Mathf.Sin(angle) * dist;

            float baseRadius = r == 0 ? 0.48f : 0.24f + (float)rng.NextDouble() * 0.24f;
            float height = r == 0 ? 0.78f : 0.34f + (float)rng.NextDouble() * 0.48f;
            float tiltX = ((float)rng.NextDouble() - 0.5f) * 0.35f;
            float tiltZ = ((float)rng.NextDouble() - 0.5f) * 0.35f;

            float shade = 0.88f + (float)rng.NextDouble() * 0.24f;
            Color rockColor = new(
                Mathf.Clamp(oreBase.R * shade, 0f, 1f),
                Mathf.Clamp(oreBase.G * shade, 0f, 1f),
                Mathf.Clamp(oreBase.B * shade, 0f, 1f)
            );

            AddCrystalSpire(st, new Vector3(rx, -0.05f, rz), baseRadius, height, tiltX, tiltZ, 5, rockColor);
        }

        return st.Commit();
    }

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

            Color faceColor = i % 2 == 0 ? color : color * 0.90f;
            AddTri(st, apex, p0, p1, faceColor);
        }
    }

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    private static Vector3 EstimateTerrainNormal(WorldGrid grid, float wx, float wz)
    {
        float eps = grid.TileSize * 0.5f;
        float hL = grid.SampleHeightAtWorld(wx - eps, wz);
        float hR = grid.SampleHeightAtWorld(wx + eps, wz);
        float hD = grid.SampleHeightAtWorld(wx, wz - eps);
        float hU = grid.SampleHeightAtWorld(wx, wz + eps);
        return new Vector3(hL - hR, 2.0f * eps, hD - hU).Normalized();
    }

    private static Basis AlignUp(Vector3 up, float yaw)
    {
        Vector3 forward = new(Mathf.Sin(yaw), 0.0f, Mathf.Cos(yaw));
        Vector3 right = up.Cross(forward).Normalized();
        if (right.LengthSquared() < 0.001f) right = Vector3.Right;
        forward = right.Cross(up).Normalized();
        return new Basis(right, up, forward);
    }
}
