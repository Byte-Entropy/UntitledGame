using Godot;

namespace Craftory.Rendering.Structures;

/*
 * Low-poly procedural geometry primitives and shared shader/material loaders
 * used across all structure, machine, and item mesh factories.
 */
public static class MeshBuilderUtil
{
    /*
     * Initializes a SurfaceTool configured for flat-shaded triangle geometry.
     */
    public static SurfaceTool BeginFlatMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
    }

    /*
     * Appends an axis-aligned 6-face box centered at center with subtle directional face shading.
     */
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

    /*
     * Appends a vertical Y-axis frustum, cylinder, or cone from bottomCenter upward by height.
     */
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

    /*
     * Appends a horizontal Z-axis cylinder centered at center with optional flat end-caps.
     */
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

    /*
     * Appends a square-profile beam strut connecting two arbitrary 3D endpoints.
     */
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

    /*
     * Appends a flat quad split into two consistently wound triangles.
     */
    public static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTri(st, a, b, c, color);
        AddTri(st, a, c, d, color);
    }

    /*
     * Appends a single flat-shaded triangle with computed face normal and vertex color.
     */
    public static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }

    /*
     * Appends a two-tier 6-sided faceted dome rising from baseCenter to height.
     */
    public static void AddOctaDome(SurfaceTool st, Vector3 baseCenter, float radius, float height, Color color)
    {
        const int sides = 6;
        float midY = height * 0.56f;
        float midR = radius * 0.72f;
        Vector3 apex = baseCenter + Vector3.Up * height;

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0) * radius, 0.0f, Mathf.Sin(a0) * radius);
            Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(a1) * radius, 0.0f, Mathf.Sin(a1) * radius);
            Vector3 m0 = baseCenter + new Vector3(Mathf.Cos(a0) * midR, midY, Mathf.Sin(a0) * midR);
            Vector3 m1 = baseCenter + new Vector3(Mathf.Cos(a1) * midR, midY, Mathf.Sin(a1) * midR);

            Color c0 = (i & 1) == 0 ? color : color * 0.93f;
            AddQuad(st, m1, m0, b0, b1, c0);
            AddTri(st, apex, m0, m1, c0 * 1.06f);
        }
    }

    /*
     * Appends a symmetric diamond bipyramid centered at center for beacons and crystals.
     */
    public static void AddBipyramid(SurfaceTool st, Vector3 center, float radius, float halfHeight, int sides, Color color)
    {
        Vector3 top = center + Vector3.Up * halfHeight;
        Vector3 bot = center - Vector3.Up * halfHeight;
        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * Mathf.Tau;
            float a1 = ((i + 1) / (float)sides) * Mathf.Tau;
            Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0.0f, Mathf.Sin(a0) * radius);
            Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0.0f, Mathf.Sin(a1) * radius);
            Color c = (i & 1) == 0 ? color : color * 0.92f;
            AddTri(st, top, p0, p1, c * 1.05f);
            AddTri(st, bot, p1, p0, c * 0.88f);
        }
    }

    /*
     * Appends a deterministic jittered icosahedron for stylized low-poly foliage or clouds.
     */
    public static void AddFacetedCloud(SurfaceTool st, Vector3 center, float radius, int seed, Color color)
    {
        const float phi = 1.6180339f;
        Vector3[] raw =
        {
            new(-1, phi, 0), new(1, phi, 0), new(-1, -phi, 0), new(1, -phi, 0),
            new(0, -1, phi), new(0, 1, phi), new(0, -1, -phi), new(0, 1, -phi),
            new(phi, 0, -1), new(phi, 0, 1), new(-phi, 0, -1), new(-phi, 0, 1)
        };
        Vector3[] verts = new Vector3[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            float h = Mathf.Abs(Mathf.Sin((i + 1) * 12.9898f + seed * 78.233f) * 43758.5453f);
            float jitter = 0.78f + (h - Mathf.Floor(h)) * 0.42f;
            Vector3 n = raw[i].Normalized();
            n.Y *= 0.82f;
            verts[i] = center + n * (radius * jitter);
        }

        int[] faces =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
            1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
            4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };

        for (int i = 0; i < faces.Length; i += 3)
        {
            float shade = 0.90f + ((i / 3) % 3) * 0.06f;
            AddTri(st, verts[faces[i]], verts[faces[i + 2]], verts[faces[i + 1]], color * shade);
        }
    }

    /*
     * Creates an unshaded emissive StandardMaterial3D for glowing fireboxes, beams, and indicators.
     */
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

    /*
     * Creates a translucent glossy StandardMaterial3D for glass panes and sight tubes.
     */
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

    /*
     * Loads the standard metal_structure.gdshader material for light frames and pipes.
     */
    public static ShaderMaterial LoadMetalMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/metal_structure.gdshader") };
    }

    /*
     * Loads metal_structure.gdshader configured with heavy-plate seams, bolts, grime, and edge wear.
     */
    public static ShaderMaterial LoadHeavyMachineMaterial()
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/metal_structure.gdshader") };
        mat.SetShaderParameter("heavy_machine_mode", true);
        mat.SetShaderParameter("plate_size", 1.65f);
        mat.SetShaderParameter("seam_width", 0.042f);
        mat.SetShaderParameter("bolt_inset", 0.14f);
        mat.SetShaderParameter("bolt_radius", 0.046f);
        mat.SetShaderParameter("roughness_value", 0.68f);
        mat.SetShaderParameter("metallic_value", 0.44f);
        mat.SetShaderParameter("grain_strength", 0.075f);
        mat.SetShaderParameter("grime_strength", 0.62f);
        mat.SetShaderParameter("wear_strength", 0.52f);
        return mat;
    }

    /*
     * Loads the fluid_shell.gdshader material for translucent outer tank and junction casings.
     */
    public static ShaderMaterial LoadFluidShellMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fluid_shell.gdshader") };
    }

    /*
     * Loads the lowpoly_world.gdshader material for terrain-matched stone, fluid cores, and needles.
     */
    public static ShaderMaterial LoadWorldMaterial()
    {
        return new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/lowpoly_world.gdshader") };
    }
}
