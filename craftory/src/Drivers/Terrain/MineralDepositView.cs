using System;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural view builder for world resource deposits with 3 distinct silhouettes:
 *   1. Solid Mineral Nodes : terraced stepped rock outcrop + ore veins + flat miner pad
 *   2. Crude Oil Seep      : sunken rock-ringed pool + glossy oil shader + wellhead collar
 *   3. Lithium Brine Pool  : shallow salt-crystal pool + translucent emerald brine + collar
 */
public static class MineralDepositView
{
    private static ShaderMaterial? _oilPoolMat;
    private static ShaderMaterial? _brinePoolMat;

    /*
     * Creates a terrain-aligned Node3D for a MineralDeposit with the appropriate procedural
     * mesh/shader set and an optional StaticBody3D collider tagged with "deposit_id".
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
        int seed = deposit.Id * 313 + deposit.GridX * 17 + deposit.GridZ;

        if (deposit.Ore == OreType.CrudeOil)
        {
            BuildCrudeOilSeepNode(root, seed, material);
        }
        else if (deposit.Ore == OreType.Lithium)
        {
            BuildLithiumBrinePoolNode(root, seed, material);
        }
        else
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "MineralOutcropMesh",
                Mesh = BuildTerracedOutcropMesh(deposit.Ore, seed),
                MaterialOverride = material
            });
        }

        if (createCollider)
        {
            var body = new StaticBody3D { Name = "DepositCollider" };
            body.SetMeta("deposit_id", deposit.Id);

            float colH = deposit.Ore is OreType.CrudeOil or OreType.Lithium ? 0.9f : 1.4f;
            var shape = new CollisionShape3D
            {
                Position = new Vector3(0.0f, colH * 0.5f, 0.0f),
                Shape = new CylinderShape3D { Radius = 4.2f, Height = colH }
            };
            body.AddChild(shape);
            root.AddChild(body);
        }

        return root;
    }

    private static ArrayMesh BuildTerracedOutcropMesh(OreType ore, int seed)
    {
        var rng = new Random(seed);
        var st = BeginFlatMesh();

        Color stoneDark = new(0.24f, 0.23f, 0.22f);
        Color stoneMid = new(0.32f, 0.30f, 0.28f);
        Color oreBase = WorldPalette.GetOreColor(ore);

        // Three stepped angular tiers ending in a flat level top pad for 1 centered miner.
        AddTerraceTier(st, rng, 12, outerR: 4.35f, innerR: 3.15f, yBottom: -0.35f, yTop: 0.26f, stoneDark, oreBase, veinChance: 0.42f);
        AddTerraceTier(st, rng, 10, outerR: 3.25f, innerR: 2.35f, yBottom: 0.12f, yTop: 0.54f, stoneMid, oreBase, veinChance: 0.58f);
        AddFlatPad(st, rng, 10, radius: 2.45f, yBottom: 0.40f, yTop: 0.72f, stoneMid, stoneDark);

        return st.Commit();
    }

    private static void BuildCrudeOilSeepNode(Node3D root, int seed, Material? rockMat)
    {
        var rng = new Random(seed);
        var rockSt = BeginFlatMesh();

        Color rimRockDark = new(0.16f, 0.16f, 0.17f);
        Color rimRockMid = new(0.24f, 0.23f, 0.22f);
        Color stainCol = new(0.08f, 0.07f, 0.06f);

        // Subtle oily outer stain ring embedded into the terrain.
        AddRingDisc(rockSt, rng, 16, innerR: 2.85f, outerR: 4.55f, yIn: 0.04f, yOut: -0.04f, stainCol);

        // Tight overlapping ring of angular dark grey boulders with no gaps around the pool.
        const int rockCount = 24;
        for (int i = 0; i < rockCount; i++)
        {
            float a = (i / (float)rockCount) * Mathf.Tau + ((float)rng.NextDouble() - 0.5f) * 0.08f;
            float r = 3.05f + (float)rng.NextDouble() * 0.25f;
            float rad = 0.78f + (float)rng.NextDouble() * 0.28f;
            float h = 0.42f + (float)rng.NextDouble() * 0.30f;
            Color c = i % 2 == 0 ? rimRockDark : rimRockMid;
            AddAngularBoulder(rockSt, new Vector3(Mathf.Cos(a) * r, -0.14f, Mathf.Sin(a) * r), rad, h, 6, c, rng);
        }

        root.AddChild(new MeshInstance3D
        {
            Name = "OilSeepRim",
            Mesh = rockSt.Commit(),
            MaterialOverride = rockMat
        });

        // Reflective near-black glossy oil pool surface.
        var oilSt = BeginFlatMesh();
        AddPoolSurface(oilSt, 18, radius: 3.15f, y: 0.06f, new Color(0.03f, 0.03f, 0.04f));
        root.AddChild(new MeshInstance3D
        {
            Name = "OilPoolSurface",
            Mesh = oilSt.Commit(),
            MaterialOverride = GetOilPoolMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static void BuildLithiumBrinePoolNode(Node3D root, int seed, Material? rockMat)
    {
        var rng = new Random(seed);
        var rimSt = BeginFlatMesh();

        Color saltCrust = new(0.74f, 0.86f, 0.80f);
        Color saltPale = new(0.62f, 0.78f, 0.72f);
        Color bedTint = new(0.24f, 0.56f, 0.46f);

        // Submerged crystalline basin bed visible through the translucent brine shader.
        AddPoolSurface(rimSt, 16, radius: 3.25f, y: -0.22f, bedTint);
        for (int i = 0; i < 8; i++)
        {
            float a = (i / 8.0f) * Mathf.Tau + (float)rng.NextDouble() * 0.35f;
            float r = 1.0f + (float)rng.NextDouble() * 1.45f;
            AddAngularBoulder(rimSt, new Vector3(Mathf.Cos(a) * r, -0.26f, Mathf.Sin(a) * r), 0.42f, 0.18f, 5, saltPale, rng);
        }

        // Continuous overlapping ring of pale sea-green/salt-crust rocks (no gaps).
        const int rimCount = 26;
        for (int i = 0; i < rimCount; i++)
        {
            float a = (i / (float)rimCount) * Mathf.Tau + ((float)rng.NextDouble() - 0.5f) * 0.06f;
            float r = 3.12f + (float)rng.NextDouble() * 0.22f;
            float rad = 0.86f + (float)rng.NextDouble() * 0.26f;
            float h = 0.38f + (float)rng.NextDouble() * 0.28f;
            Color c = i % 2 == 0 ? saltCrust : saltPale;
            AddAngularBoulder(rimSt, new Vector3(Mathf.Cos(a) * r, -0.14f, Mathf.Sin(a) * r), rad, h, 6, c, rng);
        }

        root.AddChild(new MeshInstance3D
        {
            Name = "BrinePoolRim",
            Mesh = rimSt.Commit(),
            MaterialOverride = rockMat
        });

        // Translucent turquoise-emerald brine water surface.
        var brineSt = BeginFlatMesh();
        AddPoolSurface(brineSt, 18, radius: 3.25f, y: 0.14f, new Color(0.28f, 0.72f, 0.58f));
        root.AddChild(new MeshInstance3D
        {
            Name = "BrinePoolSurface",
            Mesh = brineSt.Commit(),
            MaterialOverride = GetBrinePoolMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static void AddTerraceTier(
        SurfaceTool st,
        Random rng,
        int segs,
        float outerR,
        float innerR,
        float yBottom,
        float yTop,
        Color stoneCol,
        Color oreCol,
        float veinChance)
    {
        var bot = new Vector3[segs];
        var top = new Vector3[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.Tau;
            float jB = 0.90f + (float)rng.NextDouble() * 0.22f;
            float jT = 0.90f + (float)rng.NextDouble() * 0.20f;
            bot[i] = new Vector3(Mathf.Cos(a) * outerR * jB, yBottom, Mathf.Sin(a) * outerR * jB);
            top[i] = new Vector3(Mathf.Cos(a) * innerR * jT, yTop, Mathf.Sin(a) * innerR * jT);
        }

        for (int i = 0; i < segs; i++)
        {
            int next = (i + 1) % segs;
            bool isVein = rng.NextDouble() < veinChance;
            float shade = 0.86f + (float)rng.NextDouble() * 0.26f;
            Color sideCol = (isVein ? oreCol : stoneCol) * shade;
            AddTri(st, bot[i], top[next], top[i], sideCol);
            AddTri(st, bot[i], bot[next], top[next], sideCol * 0.92f);
            AddTri(st, new Vector3(0.0f, yTop, 0.0f), top[i], top[next], stoneCol * 1.04f);
        }
    }

    private static void AddFlatPad(SurfaceTool st, Random rng, int segs, float radius, float yBottom, float yTop, Color topCol, Color sideCol)
    {
        var bot = new Vector3[segs];
        var top = new Vector3[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.Tau;
            float j = 0.93f + (float)rng.NextDouble() * 0.14f;
            bot[i] = new Vector3(Mathf.Cos(a) * radius * (j + 0.08f), yBottom, Mathf.Sin(a) * radius * (j + 0.08f));
            top[i] = new Vector3(Mathf.Cos(a) * radius * j, yTop, Mathf.Sin(a) * radius * j);
        }

        Vector3 center = new(0.0f, yTop, 0.0f);
        for (int i = 0; i < segs; i++)
        {
            int next = (i + 1) % segs;
            AddTri(st, bot[i], top[next], top[i], sideCol);
            AddTri(st, bot[i], bot[next], top[next], sideCol * 0.90f);
            AddTri(st, center, top[i], top[next], topCol);
        }
    }

    private static void AddAngularBoulder(SurfaceTool st, Vector3 origin, float radius, float height, int sides, Color color, Random rng)
    {
        var bPts = new Vector3[sides];
        var tPts = new Vector3[sides];
        float topScale = 0.52f + (float)rng.NextDouble() * 0.24f;
        for (int i = 0; i < sides; i++)
        {
            float a = (i / (float)sides) * Mathf.Tau;
            float j = 0.78f + (float)rng.NextDouble() * 0.42f;
            bPts[i] = origin + new Vector3(Mathf.Cos(a) * radius * j, 0.0f, Mathf.Sin(a) * radius * j);
            tPts[i] = origin + new Vector3(Mathf.Cos(a) * radius * j * topScale, height * (0.85f + (float)rng.NextDouble() * 0.28f), Mathf.Sin(a) * radius * j * topScale);
        }

        Vector3 topCenter = origin + new Vector3(0.0f, height * 1.02f, 0.0f);
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            Color fc = i % 2 == 0 ? color : color * 0.86f;
            AddTri(st, bPts[i], tPts[next], tPts[i], fc);
            AddTri(st, bPts[i], bPts[next], tPts[next], fc * 0.90f);
            AddTri(st, topCenter, tPts[i], tPts[next], color * 1.06f);
        }
    }

    private static void AddRingDisc(SurfaceTool st, Random rng, int segs, float innerR, float outerR, float yIn, float yOut, Color color)
    {
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.Tau;
            float a1 = ((i + 1) / (float)segs) * Mathf.Tau;
            float o0 = outerR * (0.88f + (float)rng.NextDouble() * 0.24f);
            float o1 = outerR * (0.88f + (float)rng.NextDouble() * 0.24f);
            Vector3 pI0 = new(Mathf.Cos(a0) * innerR, yIn, Mathf.Sin(a0) * innerR);
            Vector3 pI1 = new(Mathf.Cos(a1) * innerR, yIn, Mathf.Sin(a1) * innerR);
            Vector3 pO0 = new(Mathf.Cos(a0) * o0, yOut, Mathf.Sin(a0) * o0);
            Vector3 pO1 = new(Mathf.Cos(a1) * o1, yOut, Mathf.Sin(a1) * o1);
            AddTri(st, pI0, pO1, pO0, color);
            AddTri(st, pI0, pI1, pO1, color);
        }
    }

    private static void AddPoolSurface(SurfaceTool st, int segs, float radius, float y, Color color)
    {
        Vector3 center = new(0.0f, y, 0.0f);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.Tau;
            float a1 = ((i + 1) / (float)segs) * Mathf.Tau;
            Vector3 p0 = new(Mathf.Cos(a0) * radius, y, Mathf.Sin(a0) * radius);
            Vector3 p1 = new(Mathf.Cos(a1) * radius, y, Mathf.Sin(a1) * radius);
            st.SetNormal(Vector3.Up);
            st.SetColor(color);
            st.SetUV(new Vector2(0.0f, 0.0f));
            st.AddVertex(center);
            st.SetUV(new Vector2(1.0f, 0.0f));
            st.AddVertex(p0);
            st.SetUV(new Vector2(1.0f, 0.0f));
            st.AddVertex(p1);
        }
    }

    private static ShaderMaterial GetOilPoolMaterial()
    {
        if (_oilPoolMat != null) return _oilPoolMat;
        _oilPoolMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/crude_oil_pool.gdshader") };
        return _oilPoolMat;
    }

    private static ShaderMaterial GetBrinePoolMaterial()
    {
        if (_brinePoolMat != null) return _brinePoolMat;
        _brinePoolMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lithium_brine_pool.gdshader") };
        return _brinePoolMat;
    }

    private static SurfaceTool BeginFlatMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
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

    private static Vector3 EstimateTerrainNormal(InfiniteWorldGenerator gen, float wx, float wz)
    {
        float eps = gen.TileSize * 0.5f;
        float hL = gen.SampleHeight(wx - eps, wz);
        float hR = gen.SampleHeight(wx + eps, wz);
        float hD = gen.SampleHeight(wx, wz - eps);
        float hU = gen.SampleHeight(wx, wz + eps);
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
