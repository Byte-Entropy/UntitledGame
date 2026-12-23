using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural mesh and collider builders for curved CubicHermiteSpline conveyor belts,
 * fluid pipes, and inner pipe fluid cores.
 */
public static class SplineLogisticsMeshBuilder
{
    /*
     * Sweeps a conveyor belt ArrayMesh (scrolling UV top track, chassis belly, and side
     * guard rails) along spline, sampling up to 64 segments.
     */
    public static ArrayMesh BuildBeltSplineMesh(CubicHermiteSpline spline)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();

        int segs = Mathf.Clamp(Mathf.CeilToInt(spline.TotalLength / 0.85f), 4, 64);
        Color chassisCol = new(0.46f, 0.50f, 0.54f);
        Color railCol = new(0.60f, 0.64f, 0.68f);
        // Negative UV tells the belt shader to render flat vertex color instead of scrolling treads.
        Vector2 noUv = new(-1.0f, -1.0f);

        for (int i = 0; i < segs; i++)
        {
            float d0 = (i / (float)segs) * spline.TotalLength;
            float d1 = ((i + 1) / (float)segs) * spline.TotalLength;

            SplineSample s0 = spline.SampleAtDistance(d0);
            SplineSample s1 = spline.SampleAtDistance(d1);

            ComputeFrame(s0, out Vector3 p0, out Vector3 r0, out Vector3 u0);
            ComputeFrame(s1, out Vector3 p1, out Vector3 r1, out Vector3 u1);

            float v0 = d0 / 2.5f;
            float v1 = d1 / 2.5f;

            Vector3 tL0 = p0 - r0 * 0.52f + u0 * 0.14f;
            Vector3 tR0 = p0 + r0 * 0.52f + u0 * 0.14f;
            Vector3 tL1 = p1 - r1 * 0.52f + u1 * 0.14f;
            Vector3 tR1 = p1 + r1 * 0.52f + u1 * 0.14f;

            AddUvQuad(st, tL0, tL1, tR1, tR0, new Vector2(0f, v0), new Vector2(0f, v1), new Vector2(1f, v1), new Vector2(1f, v0), Colors.White);

            Vector3 bL0 = p0 - r0 * 0.58f - u0 * 0.06f;
            Vector3 bR0 = p0 + r0 * 0.58f - u0 * 0.06f;
            Vector3 bL1 = p1 - r1 * 0.58f - u1 * 0.06f;
            Vector3 bR1 = p1 + r1 * 0.58f - u1 * 0.06f;

            AddFlatQuad(st, bR0, bR1, bL1, bL0, noUv, chassisCol * 0.85f);

            AddRailStrip(st, p0, r0, u0, p1, r1, u1, -1.0f, noUv, railCol);
            AddRailStrip(st, p0, r0, u0, p1, r1, u1, 1.0f, noUv, railCol);
        }

        return st.Commit();
    }

    /*
     * Sweeps a 6-sided fluid pipe ArrayMesh along spline with raised flanges every 5 segments,
     * periodic brass flow-direction chevrons, and an optional teal indicator stripe.
     */
    public static ArrayMesh BuildPipeSplineMesh(CubicHermiteSpline spline, bool includeIndicator = false)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();

        int segs = Mathf.Clamp(Mathf.CeilToInt(spline.TotalLength / 1.0f), 4, 56);
        const int sides = 6;
        const float radius = 0.34f;
        Color pipeCol = new(0.50f, 0.55f, 0.58f);
        Color flangeCol = new(0.36f, 0.40f, 0.43f);
        Color indicatorCol = new(0.24f, 0.72f, 0.82f);
        Vector2 noUv = new(-1.0f, -1.0f);

        for (int i = 0; i < segs; i++)
        {
            float d0 = (i / (float)segs) * spline.TotalLength;
            float d1 = ((i + 1) / (float)segs) * spline.TotalLength;

            ComputeFrame(spline.SampleAtDistance(d0), out Vector3 p0, out Vector3 r0, out Vector3 u0);
            ComputeFrame(spline.SampleAtDistance(d1), out Vector3 p1, out Vector3 r1, out Vector3 u1);

            bool isFlange = (i == 0 || i == segs - 1 || i % 5 == 0);
            float rad = isFlange ? radius + 0.08f : radius;
            Color ringCol = isFlange ? flangeCol : pipeCol;

            for (int k = 0; k < sides; k++)
            {
                float a0 = (k / (float)sides) * Mathf.Tau;
                float a1 = ((k + 1) / (float)sides) * Mathf.Tau;

                Vector3 o0a = (r0 * Mathf.Cos(a0) + u0 * Mathf.Sin(a0)) * rad;
                Vector3 o0b = (r0 * Mathf.Cos(a1) + u0 * Mathf.Sin(a1)) * rad;
                Vector3 o1a = (r1 * Mathf.Cos(a0) + u1 * Mathf.Sin(a0)) * rad;
                Vector3 o1b = (r1 * Mathf.Cos(a1) + u1 * Mathf.Sin(a1)) * rad;

                Color c = (k & 1) == 0 ? ringCol : ringCol * 0.94f;
                if (includeIndicator && !isFlange && k == 1) c = indicatorCol;

                AddFlatQuad(st, p0 + o0a, p0 + o0b, p1 + o1b, p1 + o1a, noUv, c);
            }

            if (i % 3 == 1 && !isFlange)
            {
                Vector3 fwd = (p1 - p0).Normalized();
                Vector3 mid = (p0 + p1) * 0.5f + u0 * (rad + 0.03f);
                Vector3 tip = mid + fwd * 0.24f;
                Vector3 wingL = mid - fwd * 0.14f - r0 * 0.18f;
                Vector3 wingR = mid - fwd * 0.14f + r0 * 0.18f;
                Color brassArrow = new(0.80f, 0.62f, 0.24f);
                MeshBuilderUtil.AddTri(st, wingL, tip, wingR, brassArrow);
                MeshBuilderUtil.AddTri(st, wingR, tip, wingL, brassArrow);
            }
        }

        return st.Commit();
    }

    /*
     * Sweeps a thinner inner 6-sided ArrayMesh representing the fluid column visible
     * inside a pipe when the fluid X-ray cutaway shader reveals its interior.
     */
    public static ArrayMesh BuildPipeFluidCoreMesh(CubicHermiteSpline spline, Color fluidColor)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();

        int segs = Mathf.Clamp(Mathf.CeilToInt(spline.TotalLength / 1.15f), 4, 48);
        const int sides = 6;
        const float radius = 0.22f;
        Vector2 noUv = new(-1.0f, -1.0f);

        for (int i = 0; i < segs; i++)
        {
            float d0 = (i / (float)segs) * spline.TotalLength;
            float d1 = ((i + 1) / (float)segs) * spline.TotalLength;

            ComputeFrame(spline.SampleAtDistance(d0), out Vector3 p0, out Vector3 r0, out Vector3 u0);
            ComputeFrame(spline.SampleAtDistance(d1), out Vector3 p1, out Vector3 r1, out Vector3 u1);

            for (int k = 0; k < sides; k++)
            {
                float a0 = (k / (float)sides) * Mathf.Tau;
                float a1 = ((k + 1) / (float)sides) * Mathf.Tau;

                Vector3 o0a = (r0 * Mathf.Cos(a0) + u0 * Mathf.Sin(a0)) * radius;
                Vector3 o0b = (r0 * Mathf.Cos(a1) + u0 * Mathf.Sin(a1)) * radius;
                Vector3 o1a = (r1 * Mathf.Cos(a0) + u1 * Mathf.Sin(a0)) * radius;
                Vector3 o1b = (r1 * Mathf.Cos(a1) + u1 * Mathf.Sin(a1)) * radius;

                Color c = (k & 1) == 0 ? fluidColor : fluidColor * 0.92f;
                AddFlatQuad(st, p0 + o0a, p0 + o0b, p1 + o1b, p1 + o1a, noUv, c);
            }
        }

        return st.Commit();
    }

    /*
     * Attaches StaticBody3D colliders tagged with "structure_id" to root: belts get a
     * continuous swept trimesh collider (for smooth walking), pipes get segmented boxes.
     */
    public static void AttachSplineColliders(Node3D root, CubicHermiteSpline spline, int structureId, bool isBelt)
    {
        if (isBelt)
        {
            var colSt = MeshBuilderUtil.BeginFlatMesh();
            int segs = Mathf.Clamp(Mathf.CeilToInt(spline.TotalLength / 0.85f), 4, 64);

            for (int i = 0; i < segs; i++)
            {
                float d0 = (i / (float)segs) * spline.TotalLength;
                float d1 = ((i + 1) / (float)segs) * spline.TotalLength;

                ComputeFrame(spline.SampleAtDistance(d0), out Vector3 p0, out Vector3 r0, out Vector3 u0);
                ComputeFrame(spline.SampleAtDistance(d1), out Vector3 p1, out Vector3 r1, out Vector3 u1);

                Vector3 l0 = p0 - r0 * 0.62f + u0 * 0.16f;
                Vector3 rr0 = p0 + r0 * 0.62f + u0 * 0.16f;
                Vector3 l1 = p1 - r1 * 0.62f + u1 * 0.16f;
                Vector3 rr1 = p1 + r1 * 0.62f + u1 * 0.16f;

                Vector3 bl0 = p0 - r0 * 0.62f - u0 * 0.10f;
                Vector3 br0 = p0 + r0 * 0.62f - u0 * 0.10f;
                Vector3 bl1 = p1 - r1 * 0.62f - u1 * 0.10f;
                Vector3 br1 = p1 + r1 * 0.62f - u1 * 0.10f;

                AddFlatQuad(colSt, l0, l1, rr1, rr0, Vector2.Zero, Colors.White);
                AddFlatQuad(colSt, br0, br1, bl1, bl0, Vector2.Zero, Colors.White);
                AddFlatQuad(colSt, bl0, bl1, l1, l0, Vector2.Zero, Colors.White);
                AddFlatQuad(colSt, rr0, rr1, br1, br0, Vector2.Zero, Colors.White);
            }

            ArrayMesh colMesh = colSt.Commit();
            var body = new StaticBody3D { Name = "SplineBeltCollider" };
            body.SetMeta("structure_id", structureId);
            body.SetMeta("belt_spline_id", structureId);
            body.AddChild(new CollisionShape3D { Shape = colMesh.CreateTrimeshShape() });
            root.AddChild(body);
            return;
        }

        int pSegs = Mathf.Clamp(Mathf.CeilToInt(spline.TotalLength / 2.2f), 2, 24);
        float pSegLen = spline.TotalLength / pSegs;

        for (int i = 0; i < pSegs; i++)
        {
            float dMid = ((i + 0.5f) / pSegs) * spline.TotalLength;
            SplineSample s = spline.SampleAtDistance(dMid);
            ComputeFrame(s, out Vector3 pos, out Vector3 right, out Vector3 up);
            Vector3 forward = new(s.Tx, s.Ty, s.Tz);

            var body = new StaticBody3D { Name = $"SplineCol_{i}" };
            body.SetMeta("structure_id", structureId);
            body.Transform = new Transform3D(new Basis(right, up, -forward), pos);
            body.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = new Vector3(0.82f, 0.82f, pSegLen + 0.15f) }
            });
            root.AddChild(body);
        }
    }

    /*
     * Emits the three faces (inner lip, top cap, outer skirt) of one raised belt guard rail
     * on side (-1 left, +1 right), flipping winding for the left side.
     */
    private static void AddRailStrip(
        SurfaceTool st,
        Vector3 p0, Vector3 r0, Vector3 u0,
        Vector3 p1, Vector3 r1, Vector3 u1,
        float side,
        Vector2 noUv,
        Color color)
    {
        Vector3 deck0 = p0 + r0 * (side * 0.52f) + u0 * 0.14f;
        Vector3 in0 = p0 + r0 * (side * 0.52f) + u0 * 0.22f;
        Vector3 out0 = p0 + r0 * (side * 0.62f) + u0 * 0.22f;
        Vector3 bot0 = p0 + r0 * (side * 0.62f) - u0 * 0.06f;

        Vector3 deck1 = p1 + r1 * (side * 0.52f) + u1 * 0.14f;
        Vector3 in1 = p1 + r1 * (side * 0.52f) + u1 * 0.22f;
        Vector3 out1 = p1 + r1 * (side * 0.62f) + u1 * 0.22f;
        Vector3 bot1 = p1 + r1 * (side * 0.62f) - u1 * 0.06f;

        if (side > 0)
        {
            AddFlatQuad(st, deck0, deck1, in1, in0, noUv, color * 0.86f);
            AddFlatQuad(st, in0, in1, out1, out0, noUv, color * 1.05f);
            AddFlatQuad(st, out0, out1, bot1, bot0, noUv, color * 0.90f);
        }
        else
        {
            AddFlatQuad(st, in0, in1, deck1, deck0, noUv, color * 0.86f);
            AddFlatQuad(st, out0, out1, in1, in0, noUv, color * 1.05f);
            AddFlatQuad(st, bot0, bot1, out1, out0, noUv, color * 0.90f);
        }
    }

    /*
     * Computes an orthonormal world-up-aligned (pos, right, up) Frenet-like frame
     * from a SplineSample's position and tangent, with a vertical-tangent fallback.
     */
    private static void ComputeFrame(SplineSample s, out Vector3 pos, out Vector3 right, out Vector3 up)
    {
        pos = new Vector3(s.X, s.Y, s.Z);
        Vector3 forward = new Vector3(s.Tx, s.Ty, s.Tz).Normalized();
        right = forward.Cross(Vector3.Up).Normalized();
        if (right.LengthSquared() < 0.001f) right = Vector3.Right;
        up = right.Cross(forward).Normalized();
    }

    /*
     * Emits a two-triangle quad with per-vertex UVs.
     */
    private static void AddUvQuad(
        SurfaceTool st,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD,
        Color color)
    {
        AddUvTri(st, a, b, c, uvA, uvB, uvC, color);
        AddUvTri(st, a, c, d, uvA, uvC, uvD, color);
    }

    /*
     * Emits a two-triangle quad sharing a single constant UV across all four corners.
     */
    private static void AddFlatQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv, Color color)
    {
        AddUvTri(st, a, b, c, uv, uv, uv, color);
        AddUvTri(st, a, c, d, uv, uv, uv, color);
    }

    /*
     * Emits a single flat-shaded triangle with a computed face normal, color, and per-vertex UVs.
     */
    private static void AddUvTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC, Color color)
    {
        Vector3 n = (c - a).Cross(b - a).Normalized();
        st.SetNormal(n);
        st.SetColor(color);
        st.SetUV(uvA);
        st.AddVertex(a);
        st.SetUV(uvB);
        st.AddVertex(b);
        st.SetUV(uvC);
        st.AddVertex(c);
    }
}
