using Godot;

namespace Craftory.Rendering;

/*
 * Floating, spinning translucent green downward arrow placed above scanned mineral deposits.
 */
public partial class ScannerBeacon : Node3D
{
    private float _baseY;
    private float _time;

    /*
     * Records the initial Y height for bobbing and attaches the procedural arrow mesh.
     */
    public override void _Ready()
    {
        _baseY = Position.Y;

        var meshInst = new MeshInstance3D
        {
            Name = "ArrowMesh",
            Mesh = BuildDownArrowMesh(),
            MaterialOverride = CreateBeaconMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(meshInst);
    }

    /*
     * Continuously rotates the beacon around Y and bobs it vertically around _baseY.
     */
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        RotateY(2.2f * dt);

        Vector3 pos = Position;
        pos.Y = _baseY + Mathf.Sin(_time * 3.0f) * 0.55f;
        Position = pos;
    }

    /*
     * Builds a flat-shaded downward-pointing 3D arrow ArrayMesh (shaft box + pyramid tip).
     */
    private static ArrayMesh BuildDownArrowMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        Color arrowColor = new(0.18f, 0.96f, 0.36f);

        AddBox(st, new Vector3(0.0f, 2.35f, 0.0f), new Vector3(0.75f, 2.1f, 0.75f), arrowColor);

        Vector3 tip = new(0.0f, 0.0f, 0.0f);
        float headY = 1.45f;
        float r = 1.35f;

        Vector3 c0 = new(-r, headY, -r);
        Vector3 c1 = new(r, headY, -r);
        Vector3 c2 = new(r, headY, r);
        Vector3 c3 = new(-r, headY, r);

        AddTri(st, c0, c1, c2, arrowColor);
        AddTri(st, c0, c2, c3, arrowColor);

        AddTri(st, c1, c0, tip, arrowColor);
        AddTri(st, c2, c1, tip, arrowColor);
        AddTri(st, c3, c2, tip, arrowColor);
        AddTri(st, c0, c3, tip, arrowColor);

        return st.Commit();
    }

    /*
     * Appends an axis-aligned box centered at center with full extents size.
     */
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

        AddQuad(st, p110, p010, p000, p100, color);
        AddQuad(st, p011, p111, p101, p001, color);
        AddQuad(st, p010, p110, p111, p011, color);
        AddQuad(st, p001, p101, p100, p000, color);
        AddQuad(st, p010, p011, p001, p000, color);
        AddQuad(st, p111, p110, p100, p101, color);
    }

    /*
     * Appends a two-triangle quad (a,b,c) and (a,c,d).
     */
    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTri(st, a, b, c, color);
        AddTri(st, a, c, d, color);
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
     * Creates the unshaded, double-sided translucent green material for the beacon arrow.
     */
    private static StandardMaterial3D CreateBeaconMaterial()
    {
        return new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(0.18f, 0.96f, 0.36f, 0.56f),
            NoDepthTest = false
        };
    }
}
