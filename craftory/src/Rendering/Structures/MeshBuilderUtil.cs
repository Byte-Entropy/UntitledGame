using Godot;

namespace Craftory.Rendering.Structures;

public static class MeshBuilderUtil
{
    public static SurfaceTool BeginFlatMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
    }

    public static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color color)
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

        AddQuad(st, p110, p010, p000, p100, color);
        AddQuad(st, p011, p111, p101, p001, color);
        AddQuad(st, p010, p110, p111, p011, color * 1.06f);
        AddQuad(st, p001, p101, p100, p000, color * 0.84f);
        AddQuad(st, p010, p011, p001, p000, color * 0.94f);
        AddQuad(st, p111, p110, p100, p101, color * 0.94f);
    }

    public static void AddFrustumY(
        SurfaceTool st,
        Vector3 bottomCenter,
        float height,
        float bottomRadius,
        float topRadius,
        int sides,
        Color color,
        bool capBottom = true,
        bool capTop = true)
    {
        Vector3 topCenter = bottomCenter + Vector3.Up * height;

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            Vector3 b0 = bottomCenter + new Vector3(Mathf.Cos(a0) * bottomRadius, 0.0f, Mathf.Sin(a0) * bottomRadius);
            Vector3 b1 = bottomCenter + new Vector3(Mathf.Cos(a1) * bottomRadius, 0.0f, Mathf.Sin(a1) * bottomRadius);
            Vector3 t0 = topCenter + new Vector3(Mathf.Cos(a0) * topRadius, 0.0f, Mathf.Sin(a0) * topRadius);
            Vector3 t1 = topCenter + new Vector3(Mathf.Cos(a1) * topRadius, 0.0f, Mathf.Sin(a1) * topRadius);

            Color sideCol = (i & 1) == 0 ? color : color * 0.95f;
            if (topRadius > 0.0001f && bottomRadius > 0.0001f)
            {
                AddQuad(st, t1, t0, b0, b1, sideCol);
            }
            else if (topRadius <= 0.0001f)
            {
                AddTri(st, topCenter, b0, b1, sideCol);
            }
            else
            {
                AddTri(st, bottomCenter, t1, t0, sideCol);
            }

            if (capTop && topRadius > 0.0001f)
            {
                AddTri(st, topCenter, t0, t1, color * 1.06f);
            }

            if (capBottom && bottomRadius > 0.0001f)
            {
                AddTri(st, bottomCenter, b1, b0, color * 0.84f);
            }
        }
    }

    public static void AddCylinderZ(
        SurfaceTool st,
        Vector3 center,
        float length,
        float radius,
        int sides,
        Color color,
        bool capEnds = true)
    {
        float hz = length * 0.5f;
        Vector3 frontC = center + new Vector3(0.0f, 0.0f, -hz);
        Vector3 backC = center + new Vector3(0.0f, 0.0f, hz);

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;

            Vector3 off0 = new(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, 0.0f);
            Vector3 off1 = new(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, 0.0f);

            Vector3 f0 = frontC + off0;
            Vector3 f1 = frontC + off1;
            Vector3 b0 = backC + off0;
            Vector3 b1 = backC + off1;

            Color sideCol = (i & 1) == 0 ? color : color * 0.94f;
            AddQuad(st, f0, b0, b1, f1, sideCol);

            if (capEnds)
            {
                AddTri(st, frontC, f0, f1, color * 0.92f);
                AddTri(st, backC, b1, b0, color * 0.92f);
            }
        }
    }

    public static void AddStrut(SurfaceTool st, Vector3 from, Vector3 to, float thickness, Color color)
    {
        Vector3 dir = to - from;
        float len = dir.Length();
        if (len < 0.001f) return;

        Vector3 forward = dir / len;
        Vector3 upRef = Mathf.Abs(forward.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 right = forward.Cross(upRef).Normalized() * (thickness * 0.5f);
        Vector3 up = right.Cross(forward).Normalized() * (thickness * 0.5f);

        Vector3 a0 = from - right - up;
        Vector3 a1 = from + right - up;
        Vector3 a2 = from + right + up;
        Vector3 a3 = from - right + up;

        Vector3 b0 = to - right - up;
        Vector3 b1 = to + right - up;
        Vector3 b2 = to + right + up;
        Vector3 b3 = to - right + up;

        AddQuad(st, a0, a1, b1, b0, color * 0.92f);
        AddQuad(st, a1, a2, b2, b1, color);
        AddQuad(st, a2, a3, b3, b2, color * 1.06f);
        AddQuad(st, a3, a0, b0, b3, color * 0.95f);
    }

    public static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTri(st, a, b, c, color);
        AddTri(st, a, c, d, color);
    }

    public static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    public static StandardMaterial3D CreateEmissiveMaterial(Color color, float energy = 2.2f, float alpha = 1.0f)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = new Color(color.R, color.G, color.B, alpha),
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = energy,
            Transparency = alpha < 0.99f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
    }

    public static StandardMaterial3D CreateGlassMaterial(Color tint, float alpha = 0.42f)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = new Color(tint.R, tint.G, tint.B, alpha),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.18f,
            Metallic = 0.05f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx
        };
    }

    public static ShaderMaterial LoadMetalMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/metal_structure.gdshader") };
    }

    public static ShaderMaterial LoadFluidShellMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fluid_shell.gdshader") };
    }

    public static ShaderMaterial LoadWorldMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader") };
    }
}
