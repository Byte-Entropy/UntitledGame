using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class PlayerModelFactory
{
    public static Node3D BuildPlayerModel(ToolType equippedTool, Material? material)
    {
        var root = new Node3D { Name = "PlayerModelRoot" };
        Material mat = material ?? CreateDefaultMaterial();

        var pill = new MeshInstance3D
        {
            Name = "PillMesh",
            Mesh = BuildFacetedPillMesh(0.35f, 1.8f, 8),
            MaterialOverride = mat
        };
        root.AddChild(pill);

        if (equippedTool == ToolType.Chisel)
        {
            var chisel = new MeshInstance3D
            {
                Name = "ChiselMesh",
                Mesh = BuildChiselMesh(),
                MaterialOverride = mat,
                Position = new Vector3(0.46f, 0.96f, -0.22f),
                RotationDegrees = new Vector3(-28.0f, 0.0f, -10.0f)
            };
            root.AddChild(chisel);
        }
        else if (equippedTool == ToolType.Mallet)
        {
            var mallet = new MeshInstance3D
            {
                Name = "MalletMesh",
                Mesh = BuildMalletMesh(),
                MaterialOverride = mat,
                Position = new Vector3(0.48f, 0.98f, -0.24f),
                RotationDegrees = new Vector3(-24.0f, 0.0f, -12.0f)
            };
            root.AddChild(mallet);
        }

        return root;
    }

    public static ArrayMesh BuildFacetedPillMesh(float radius, float totalHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        float cylHalf = Mathf.Max(0.01f, (totalHeight - 2.0f * radius) * 0.5f);
        float centerY = totalHeight * 0.5f;
        float topCylY = centerY + cylHalf;
        float botCylY = centerY - cylHalf;

        float capMidAngle = Mathf.Pi * 0.25f;
        float capMidR = Mathf.Cos(capMidAngle) * radius;
        float capMidOffset = Mathf.Sin(capMidAngle) * radius;

        Vector3 topApex = new(0.0f, topCylY + radius, 0.0f);
        Vector3 botApex = new(0.0f, botCylY - radius, 0.0f);

        Color bodyColor = new(0.72f, 0.70f, 0.64f);
        Color capColor = new(0.64f, 0.62f, 0.56f);

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            float c0 = Mathf.Cos(a0);
            float s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1);
            float s1 = Mathf.Sin(a1);

            Vector3 t0 = new(c0 * radius, topCylY, s0 * radius);
            Vector3 t1 = new(c1 * radius, topCylY, s1 * radius);
            Vector3 b0 = new(c0 * radius, botCylY, s0 * radius);
            Vector3 b1 = new(c1 * radius, botCylY, s1 * radius);

            Vector3 tm0 = new(c0 * capMidR, topCylY + capMidOffset, s0 * capMidR);
            Vector3 tm1 = new(c1 * capMidR, topCylY + capMidOffset, s1 * capMidR);
            Vector3 bm0 = new(c0 * capMidR, botCylY - capMidOffset, s0 * capMidR);
            Vector3 bm1 = new(c1 * capMidR, botCylY - capMidOffset, s1 * capMidR);

            AddFacetQuad(st, t1, t0, b0, b1, bodyColor);
            AddFacetQuad(st, tm1, tm0, t0, t1, capColor);
            AddFacetTri(st, topApex, tm0, tm1, capColor);
            AddFacetQuad(st, b1, b0, bm0, bm1, capColor);
            AddFacetTri(st, bm1, bm0, botApex, capColor);
        }

        return st.Commit();
    }

    public static ArrayMesh BuildChiselMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color handleWood = new(0.46f, 0.28f, 0.16f);
        Color steelShaft = new(0.58f, 0.61f, 0.64f);
        Color steelTip = new(0.76f, 0.79f, 0.82f);

        AddBox(st, new Vector3(0.0f, -0.14f, 0.0f), new Vector3(0.09f, 0.24f, 0.09f), handleWood);
        AddBox(st, new Vector3(0.0f, 0.11f, 0.0f), new Vector3(0.06f, 0.28f, 0.05f), steelShaft);
        AddBox(st, new Vector3(0.0f, 0.29f, 0.0f), new Vector3(0.08f, 0.10f, 0.025f), steelTip);

        return st.Commit();
    }

    public static ArrayMesh BuildMalletMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color handleWood = new(0.44f, 0.27f, 0.15f);
        Color titaniumHead = new(0.56f, 0.60f, 0.64f);
        Color headCap = new(0.42f, 0.45f, 0.49f);

        AddBox(st, new Vector3(0.0f, -0.08f, 0.0f), new Vector3(0.075f, 0.48f, 0.075f), handleWood);
        AddBox(st, new Vector3(0.0f, 0.22f, 0.0f), new Vector3(0.18f, 0.17f, 0.32f), titaniumHead);
        AddBox(st, new Vector3(0.0f, 0.22f, -0.17f), new Vector3(0.16f, 0.15f, 0.04f), headCap);
        AddBox(st, new Vector3(0.0f, 0.22f, 0.17f), new Vector3(0.16f, 0.15f, 0.04f), headCap);

        return st.Commit();
    }

    private static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color color)
    {
        Vector3 h = size * 0.5f;
        Vector3 p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
        Vector3 p100 = center + new Vector3(h.X, -h.Y, -h.Z);
        Vector3 p110 = center + new Vector3(h.X, h.Y, -h.Z);
        Vector3 p010 = center + new Vector3(-h.X, h.Y, -h.Z);
        Vector3 p001 = center + new Vector3(-h.X, -h.Y, h.Z);
        Vector3 p101 = center + new Vector3(h.X, -h.Y, h.Z);
        Vector3 p111 = center + new Vector3(h.X, h.Y, h.Z);
        Vector3 p011 = center + new Vector3(-h.X, h.Y, h.Z);

        AddFacetQuad(st, p110, p010, p000, p100, color);
        AddFacetQuad(st, p011, p111, p101, p001, color);
        AddFacetQuad(st, p010, p110, p111, p011, color * 1.06f);
        AddFacetQuad(st, p001, p101, p100, p000, color * 0.84f);
        AddFacetQuad(st, p010, p011, p001, p000, color * 0.94f);
        AddFacetQuad(st, p111, p110, p100, p101, color * 0.94f);
    }

    private static void AddFacetQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddFacetTri(st, a, b, c, color);
        AddFacetTri(st, a, c, d, color);
    }

    private static void AddFacetTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    private static ShaderMaterial CreateDefaultMaterial()
    {
        var shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader");
        return new ShaderMaterial { Shader = shader };
    }
}
