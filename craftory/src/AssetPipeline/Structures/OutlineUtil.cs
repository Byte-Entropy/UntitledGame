using Godot;

namespace Craftory.Rendering.Structures;

/*
 * OutlineUtil.cs
 * Shared helper that attaches the inverted-hull object_outline.gdshader as a NextPass
 * so machines, trees, bushes, rocks, animals and the player all get the same dark rim.
 * Materials are cached per (source, width) so shared meshes keep sharing one material.
 */
public static class OutlineUtil
{
    private const string OutlineShaderPath = "res://shaders/object_outline.gdshader";
    private static Shader? _outlineShader;
    private static readonly System.Collections.Generic.Dictionary<(ulong, float), Material> Cache = new();

    /*
     * Returns a material that renders `source` and then the dark outline hull on top.
     * If `source` already has a NextPass, it is returned unchanged (avoids double outlines).
     */
    public static Material WithOutline(Material source, float width = 0.022f, float maxDistance = 70.0f)
    {
        if (source.NextPass != null) return source;
        var key = (source.GetInstanceId(), width);
        if (Cache.TryGetValue(key, out Material? cached) && GodotObject.IsInstanceValid(cached)) return cached;

        _outlineShader ??= GD.Load<Shader>(OutlineShaderPath);
        var outline = new ShaderMaterial { Shader = _outlineShader };
        outline.SetShaderParameter("outline_width", width);
        outline.SetShaderParameter("max_distance", maxDistance);

        // Duplicate so the original shared material (used by un-outlined geometry) is untouched.
        var dup = (Material)source.Duplicate();
        dup.NextPass = outline;
        Cache[key] = dup;
        return dup;
    }

    /*
     * Recursively applies the inverted-hull outline NextPass to every MeshInstance3D surface
     * under root (useful for imported glTF animals and multi-mesh prefabs).
     */
    public static void ApplyOutlineRecursive(Node root, float width = 0.022f, float maxDistance = 65.0f)
    {
        if (root is MeshInstance3D mi && mi.Mesh != null)
        {
            if (mi.MaterialOverride != null)
            {
                mi.MaterialOverride = WithOutline(mi.MaterialOverride, width, maxDistance);
            }
            else
            {
                int count = mi.Mesh.GetSurfaceCount();
                for (int i = 0; i < count; i++)
                {
                    Material? mat = mi.GetActiveMaterial(i);
                    if (mat != null)
                    {
                        mi.SetSurfaceOverrideMaterial(i, WithOutline(mat, width, maxDistance));
                    }
                }
            }
        }

        foreach (Node child in root.GetChildren())
        {
            ApplyOutlineRecursive(child, width, maxDistance);
        }
    }
}
