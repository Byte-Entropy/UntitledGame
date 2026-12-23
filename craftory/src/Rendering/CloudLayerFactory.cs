using System;
using Godot;

namespace Craftory.Rendering;

public static class CloudLayerFactory
{
    private const string ShaderPath = "res://shaders/overcast_canopy.gdshader";

    public static ArrayMesh BuildDomeMesh(float radius, float height, float sag, int rings, int segments, int seed, float bumpAmplitude)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var rng = new Random(seed);
        var pts = new Vector3[rings + 1, segments];
        for (int r = 0; r <= rings; r++)
        {
            float frac = r / (float)rings;
            float rad = frac * radius;
            for (int s = 0; s < segments; s++)
            {
                float a = (s / (float)segments) * Mathf.Tau;
                float bump = r == 0 ? 0.0f : ((float)rng.NextDouble() * 2.0f - 1.0f) * bumpAmplitude * (0.35f + frac);
                pts[r, s] = new Vector3(Mathf.Cos(a) * rad, height - frac * frac * sag + bump, Mathf.Sin(a) * rad);
            }
        }

        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int sn = (s + 1) % segments;
                Vector3 a = pts[r, s];
                Vector3 b = pts[r + 1, s];
                Vector3 c = pts[r + 1, sn];
                Vector3 d = pts[r, sn];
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

    public static ShaderMaterial CreateMaterial(Color light, Color shade, float minAlpha, float fadeStart, float fadeEnd, float noiseScale = 0.010f)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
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
