using System;
using Godot;

namespace Craftory.Rendering;

/*
 * Factory for the overhead overcast cloud dome mesh and its procedural shader material.
 */
public static class CloudLayerFactory
{
    private const string ShaderPath = "res://shaders/overcast_canopy.gdshader";

    /*
     * Builds a square-grid dome ArrayMesh centered at the origin whose Y droops
     * parabolically by sag toward the outer radius.
     */
    public static ArrayMesh BuildDomeMesh(float radius, float height, float sag, int rings, int segments, int seed, float bumpAmplitude)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        int gridN = Math.Max(8, rings * 2);
        var pts = new Vector3[gridN + 1, gridN + 1];
        float step = (radius * 2.0f) / gridN;
        float invRadius = radius > 0.0001f ? 1.0f / radius : 0.0f;

        // Evaluate vertex grid with quadratic horizon sag so the canopy curves down around the player.
        for (int iz = 0; iz <= gridN; iz++)
        {
            float z = -radius + iz * step;
            for (int ix = 0; ix <= gridN; ix++)
            {
                float x = -radius + ix * step;
                float frac = MathF.Min(1.0f, MathF.Sqrt(x * x + z * z) * invRadius);
                float y = height - frac * frac * sag;
                pts[iz, ix] = new Vector3(x, y, z);
            }
        }

        // Emit two triangles per grid cell (winding faces downward toward the camera).
        for (int iz = 0; iz < gridN; iz++)
        {
            for (int ix = 0; ix < gridN; ix++)
            {
                Vector3 a = pts[iz, ix];
                Vector3 b = pts[iz + 1, ix];
                Vector3 c = pts[iz + 1, ix + 1];
                Vector3 d = pts[iz, ix + 1];
                st.AddVertex(a);
                st.AddVertex(b);
                st.AddVertex(c);
                st.AddVertex(a);
                st.AddVertex(c);
                st.AddVertex(d);
            }
        }

        return st.Commit();
    }

    /*
     * Creates a ShaderMaterial using overcast_canopy.gdshader with RenderPriority -10
     * so clouds composite behind foreground transparents, initialized to zero coverage.
     */
    public static ShaderMaterial CreateMaterial(Color light, Color shade, float minAlpha, float fadeStart, float fadeEnd, float noiseScale = 0.010f)
    {
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(ShaderPath),
            RenderPriority = -10
        };
        mat.SetShaderParameter("light_color", light);
        mat.SetShaderParameter("shade_color", shade);
        mat.SetShaderParameter("min_alpha", minAlpha);
        mat.SetShaderParameter("fade_start", fadeStart);
        mat.SetShaderParameter("fade_end", fadeEnd);
        mat.SetShaderParameter("noise_scale", noiseScale);
        mat.SetShaderParameter("coverage", 0.0f);
        return mat;
    }
}
