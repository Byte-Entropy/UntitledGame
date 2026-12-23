using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural ArrayMesh and Shape3D collider factory for modular structural pieces
 * (floors, walls, roofs, stairs, straight/corner belts, belt posts, levers) and machine bounds.
 */
public static class StructureMeshFactory
{
    public const float CellSize = 2.5f;
    public const float FloorThickness = 0.36f;
    public const float RoofThickness = 0.28f;
    public const float WallHeight = 2.25f;

    /*
     * Dispatches to the procedural ArrayMesh builder for static structural types,
     * falling back to a bounding-box ghost proxy for full machine types.
     */
    public static ArrayMesh BuildStructureMesh(StructureType type) => type switch
    {
        StructureType.Floor => BuildFloorMesh(),
        StructureType.Belt => BuildBeltMesh(),
        StructureType.Wall => BuildWallMesh(),
        StructureType.Roof => BuildRoofMesh(),
        StructureType.Stairs => BuildStairsMesh(),
        StructureType.FluidPipe => FluidPipeFactory.BuildStraightPipeMesh(),
        _ => BuildMachineGhostProxy(type)
    };

    /*
     * Builds a simple box ArrayMesh matching CreateColliderShape for machine placement previews.
     */
    private static ArrayMesh BuildMachineGhostProxy(StructureType type)
    {
        var st = BeginMesh();
        Shape3D shape = CreateColliderShape(type, out Vector3 offset);
        Vector3 size = shape is BoxShape3D box ? box.Size : new Vector3(2.4f, 2.4f, 2.4f);
        AddBox(st, offset, size, new Color(0.55f, 0.60f, 0.64f));
        return st.Commit();
    }

    /*
     * Returns the physics Shape3D (a wedge ConvexPolygonShape3D for stairs, BoxShape3D
     * otherwise) and local-space center offset for any StructureType.
     */
    public static Shape3D CreateColliderShape(StructureType type, out Vector3 offset)
    {
        if (type == StructureType.Stairs)
        {
            offset = Vector3.Zero;
            float hw = CellSize * 0.5f;
            float hd = CellSize * 0.5f;
            return new ConvexPolygonShape3D
            {
                Points = new[]
                {
                    new Vector3(-hw, 0.0f, hd),
                    new Vector3(hw, 0.0f, hd),
                    new Vector3(-hw, 0.0f, -hd),
                    new Vector3(hw, 0.0f, -hd),
                    new Vector3(-hw, WallHeight, -hd),
                    new Vector3(hw, WallHeight, -hd)
                }
            };
        }

        Vector3 size;
        switch (type)
        {
            case StructureType.Floor:
                size = new Vector3(CellSize, FloorThickness, CellSize);
                offset = new Vector3(0.0f, FloorThickness * 0.5f, 0.0f);
                break;
            case StructureType.Belt:
                size = new Vector3(1.26f, 0.24f, CellSize);
                offset = new Vector3(0.0f, 0.12f, 0.0f);
                break;
            case StructureType.Wall:
                size = new Vector3(CellSize, WallHeight, 0.28f);
                offset = new Vector3(0.0f, WallHeight * 0.5f, -CellSize * 0.5f + 0.14f);
                break;
            case StructureType.Roof:
                size = new Vector3(CellSize, RoofThickness, CellSize);
                offset = new Vector3(0.0f, RoofThickness * 0.5f, 0.0f);
                break;
            case StructureType.FluidPipe:
                size = new Vector3(0.90f, 0.90f, CellSize);
                offset = new Vector3(0.0f, 0.48f, 0.0f);
                break;
            case StructureType.Splitter:
            case StructureType.Merger:
                size = new Vector3(2.0f, 1.25f, 2.0f);
                offset = new Vector3(0.0f, 0.625f, 0.0f);
                break;
            case StructureType.PipeJunction:
                size = new Vector3(1.5f, 1.3f, 1.5f);
                offset = new Vector3(0.0f, 0.65f, 0.0f);
                break;
            case StructureType.SupportPole:
                size = new Vector3(1.3f, 1.35f, 0.6f);
                offset = new Vector3(0.0f, 0.675f, 0.0f);
                break;
            case StructureType.ManualBloomery:
                size = new Vector3(3.8f, 4.9f, 3.8f);
                offset = new Vector3(0.0f, 2.45f, 0.0f);
                break;
            case StructureType.WaterBoiler:
                size = new Vector3(3.8f, 6.3f, 5.2f);
                offset = new Vector3(0.0f, 3.15f, 0.0f);
                break;
            case StructureType.WaterPump:
                size = new Vector3(3.2f, 3.6f, 3.2f);
                offset = new Vector3(0.0f, 1.8f, 0.0f);
                break;
            case StructureType.WaterTower:
                size = new Vector3(4.8f, 11.2f, 4.8f);
                offset = new Vector3(0.0f, 5.6f, 0.0f);
                break;
            case StructureType.SteamMiner:
            case StructureType.ElectricMiner:
            case StructureType.LaserOpticMiner:
                size = new Vector3(4.6f, 5.8f, 4.6f);
                offset = new Vector3(0.0f, 2.9f, 0.0f);
                break;
            case StructureType.SteamTurbine:
                size = new Vector3(3.8f, 3.4f, 5.4f);
                offset = new Vector3(0.0f, 1.7f, 0.0f);
                break;
            case StructureType.PowerPylon:
                size = new Vector3(2.4f, 7.6f, 2.4f);
                offset = new Vector3(0.0f, 3.8f, 0.0f);
                break;
            case StructureType.LaserRelay:
                size = new Vector3(2.9f, 6.0f, 2.9f);
                offset = new Vector3(0.0f, 3.0f, 0.0f);
                break;
            case StructureType.PortalGate:
                size = new Vector3(5.6f, 6.2f, 3.4f);
                offset = new Vector3(0.0f, 3.1f, 0.0f);
                break;
            case StructureType.Smelter:
                size = new Vector3(6.8f, 4.4f, 6.8f);
                offset = new Vector3(0.0f, 2.2f, 0.0f);
                break;
            case StructureType.ChemicalReactor:
                size = new Vector3(6.8f, 7.2f, 9.8f);
                offset = new Vector3(0.0f, 3.6f, 0.0f);
                break;
            case StructureType.PcbAssembler:
                size = new Vector3(6.8f, 5.4f, 9.8f);
                offset = new Vector3(0.0f, 2.7f, 0.0f);
                break;
            case StructureType.StorageDepot:
                size = new Vector3(3.6f, 2.9f, 4.4f);
                offset = new Vector3(0.0f, 1.45f, 0.0f);
                break;
            case StructureType.SlagSink:
                size = new Vector3(3.3f, 3.2f, 3.3f);
                offset = new Vector3(0.0f, 1.6f, 0.0f);
                break;
            case StructureType.PipeValve:
                size = new Vector3(1.2f, 1.8f, 1.8f);
                offset = new Vector3(0.0f, 0.9f, 0.0f);
                break;
            default:
                size = new Vector3(CellSize, FloorThickness, CellSize);
                offset = new Vector3(0.0f, FloorThickness * 0.5f, 0.0f);
                break;
        }

        return new BoxShape3D { Size = size };
    }

    /*
     * Builds a 2.5m foundation slab ArrayMesh with a recessed foundation skirt extending below Y=0.
     */
    private static ArrayMesh BuildFloorMesh()
    {
        var st = BeginMesh();
        Color titaniumTop = new(0.56f, 0.59f, 0.63f);
        Color titaniumSkirt = new(0.40f, 0.43f, 0.46f);

        AddBox(st, new Vector3(0.0f, FloorThickness * 0.5f, 0.0f), new Vector3(CellSize, FloorThickness, CellSize), titaniumTop);
        AddBox(st, new Vector3(0.0f, -0.58f, 0.0f), new Vector3(CellSize - 0.16f, 1.16f, CellSize - 0.16f), titaniumSkirt);

        return st.Commit();
    }

    /*
     * Builds a straight single-cell conveyor belt ArrayMesh with a slight center arch
     * and [0..1] V coordinates on the top track for scrolling belt shader animation.
     */
    private static ArrayMesh BuildBeltMesh()
    {
        var st = BeginMesh();
        Color chassis = new(0.46f, 0.50f, 0.54f);
        Color rail = new(0.60f, 0.64f, 0.68f);

        const int segs = 4;
        float segLen = CellSize / segs;
        float startZ = CellSize * 0.5f;

        for (int i = 0; i < segs; i++)
        {
            float z0 = startZ - i * segLen;
            float z1 = z0 - segLen;
            float zMid = (z0 + z1) * 0.5f;
            float arch = Mathf.Sin(((i + 0.5f) / segs) * Mathf.Pi) * 0.025f;

            AddBox(st, new Vector3(0.0f, 0.08f + arch * 0.5f, zMid), new Vector3(1.12f, 0.14f, segLen + 0.02f), chassis);
            AddBox(st, new Vector3(-0.58f, 0.17f + arch, zMid), new Vector3(0.10f, 0.14f, segLen + 0.02f), rail);
            AddBox(st, new Vector3(0.58f, 0.17f + arch, zMid), new Vector3(0.10f, 0.14f, segLen + 0.02f), rail);

            float y0 = 0.19f + Mathf.Sin((i / (float)segs) * Mathf.Pi) * 0.025f;
            float y1 = 0.19f + Mathf.Sin(((i + 1) / (float)segs) * Mathf.Pi) * 0.025f;
            float v0 = i / (float)segs;
            float v1 = (i + 1) / (float)segs;

            AddUvQuad(
                st,
                new Vector3(-0.52f, y0, z0),
                new Vector3(-0.52f, y1, z1),
                new Vector3(0.52f, y1, z1),
                new Vector3(0.52f, y0, z0),
                new Vector2(0.0f, v0),
                new Vector2(0.0f, v1),
                new Vector2(1.0f, v1),
                new Vector2(1.0f, v0),
                Colors.White
            );
        }

        return st.Commit();
    }

    /*
     * Builds a 90-degree curved conveyor belt ArrayMesh turning left or right around
     * the inner cell corner, with radially swept scrolling track UVs and side rails.
     */
    public static ArrayMesh BuildBeltCornerMesh(bool turnRight)
    {
        var st = BeginMesh();
        Color chassis = new(0.46f, 0.50f, 0.54f);
        Color rail = new(0.60f, 0.64f, 0.68f);

        const int segs = 6;
        float half = CellSize * 0.5f;
        float rCenter = half;
        float rTrackIn = rCenter - 0.52f;
        float rTrackOut = rCenter + 0.52f;
        float rRailIn = rCenter - 0.59f;
        float rRailOut = rCenter + 0.59f;

        Vector3 pivot = turnRight ? new Vector3(half, 0.0f, half) : new Vector3(-half, 0.0f, half);

        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs;
            float t1 = (i + 1) / (float)segs;

            float a0 = turnRight ? Mathf.Pi + t0 * (Mathf.Pi * 0.5f) : -t0 * (Mathf.Pi * 0.5f);
            float a1 = turnRight ? Mathf.Pi + t1 * (Mathf.Pi * 0.5f) : -t1 * (Mathf.Pi * 0.5f);

            Vector3 dir0 = new(Mathf.Cos(a0), 0.0f, Mathf.Sin(a0));
            Vector3 dir1 = new(Mathf.Cos(a1), 0.0f, Mathf.Sin(a1));

            Vector3 pIn0 = pivot + dir0 * rTrackIn + Vector3.Up * 0.19f;
            Vector3 pOut0 = pivot + dir0 * rTrackOut + Vector3.Up * 0.19f;
            Vector3 pIn1 = pivot + dir1 * rTrackIn + Vector3.Up * 0.19f;
            Vector3 pOut1 = pivot + dir1 * rTrackOut + Vector3.Up * 0.19f;

            if (turnRight)
            {
                AddUvQuad(st, pOut0, pOut1, pIn1, pIn0, new Vector2(0f, t0), new Vector2(0f, t1), new Vector2(1f, t1), new Vector2(1f, t0), Colors.White);
            }
            else
            {
                AddUvQuad(st, pIn0, pIn1, pOut1, pOut0, new Vector2(0f, t0), new Vector2(0f, t1), new Vector2(1f, t1), new Vector2(1f, t0), Colors.White);
            }

            Vector3 midDir = (dir0 + dir1).Normalized();
            Vector3 midChassis = pivot + midDir * rCenter + Vector3.Up * 0.08f;
            AddBox(st, midChassis, new Vector3(0.95f, 0.14f, 0.58f), chassis);

            Vector3 railInPos = pivot + midDir * rRailIn + Vector3.Up * 0.17f;
            Vector3 railOutPos = pivot + midDir * rRailOut + Vector3.Up * 0.17f;
            AddBox(st, railInPos, new Vector3(0.14f, 0.16f, 0.36f), rail);
            AddBox(st, railOutPos, new Vector3(0.14f, 0.16f, 0.48f), rail);
        }

        return st.Commit();
    }

    /*
     * Builds a dual-strut support leg ArrayMesh extending downward by postHeight below an elevated belt.
     */
    public static ArrayMesh BuildBeltPostMesh(float postHeight)
    {
        var st = BeginMesh();
        Color postMetal = new(0.38f, 0.41f, 0.44f);
        Color footMetal = new(0.28f, 0.30f, 0.33f);

        float h = Mathf.Max(0.2f, postHeight);
        AddBox(st, new Vector3(-0.45f, -h * 0.5f, 0.0f), new Vector3(0.14f, h, 0.14f), postMetal);
        AddBox(st, new Vector3(0.45f, -h * 0.5f, 0.0f), new Vector3(0.14f, h, 0.14f), postMetal);
        AddBox(st, new Vector3(0.0f, -h + 0.08f, 0.0f), new Vector3(1.16f, 0.16f, 0.32f), footMetal);

        return st.Commit();
    }

    /*
     * Builds a small red toggle lever ArrayMesh attached to interactive machine controls.
     */
    public static ArrayMesh BuildRedLeverMesh()
    {
        var st = BeginMesh();
        Color boxDark = new(0.22f, 0.24f, 0.26f);
        Color leverRed = new(0.86f, 0.16f, 0.14f);
        Color knobRed = new(0.96f, 0.28f, 0.22f);

        AddBox(st, new Vector3(0.0f, 0.12f, 0.0f), new Vector3(0.22f, 0.24f, 0.28f), boxDark);
        AddBox(st, new Vector3(0.0f, 0.34f, -0.05f), new Vector3(0.06f, 0.32f, 0.06f), leverRed);
        AddBox(st, new Vector3(0.0f, 0.50f, -0.08f), new Vector3(0.12f, 0.12f, 0.12f), knobRed);

        return st.Commit();
    }

    /*
     * Builds a single-cell wall panel ArrayMesh with side pillars aligned to the -Z cell edge.
     */
    private static ArrayMesh BuildWallMesh()
    {
        var st = BeginMesh();
        Color wallMetal = new(0.57f, 0.60f, 0.64f);
        Color pillarMetal = new(0.46f, 0.49f, 0.53f);
        float zPos = -CellSize * 0.5f + 0.14f;

        AddBox(st, new Vector3(0.0f, WallHeight * 0.5f, zPos), new Vector3(CellSize, WallHeight, 0.24f), wallMetal);
        AddBox(st, new Vector3(-CellSize * 0.5f + 0.10f, WallHeight * 0.5f, zPos), new Vector3(0.20f, WallHeight, 0.30f), pillarMetal);
        AddBox(st, new Vector3(CellSize * 0.5f - 0.10f, WallHeight * 0.5f, zPos), new Vector3(0.20f, WallHeight, 0.30f), pillarMetal);

        return st.Commit();
    }

    /*
     * Builds a single-cell ribbed industrial roof slab ArrayMesh.
     */
    private static ArrayMesh BuildRoofMesh()
    {
        var st = BeginMesh();
        Color roofMetal = new(0.52f, 0.55f, 0.60f);
        Color ribMetal = new(0.42f, 0.45f, 0.49f);

        AddBox(st, new Vector3(0.0f, RoofThickness * 0.5f, 0.0f), new Vector3(CellSize, RoofThickness, CellSize), roofMetal);
        AddBox(st, new Vector3(-0.75f, RoofThickness + 0.04f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);
        AddBox(st, new Vector3(0.0f, RoofThickness + 0.04f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);
        AddBox(st, new Vector3(0.75f, RoofThickness + 0.04f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);

        return st.Commit();
    }

    /*
     * Builds an 8-step solid staircase ArrayMesh rising from +Z to -Z over WallHeight.
     */
    private static ArrayMesh BuildStairsMesh()
    {
        var st = BeginMesh();
        Color treadMetal = new(0.55f, 0.58f, 0.62f);
        Color stringerMetal = new(0.42f, 0.45f, 0.49f);

        const int steps = 8;
        float stepH = WallHeight / steps;
        float stepD = CellSize / steps;
        float startZ = CellSize * 0.5f;

        for (int i = 0; i < steps; i++)
        {
            float y = (i + 0.5f) * stepH;
            float z = startZ - (i + 0.5f) * stepD;
            float fullH = (i + 1) * stepH;

            AddBox(st, new Vector3(0.0f, fullH * 0.5f, z), new Vector3(CellSize - 0.24f, fullH, stepD + 0.02f), treadMetal);
            AddBox(st, new Vector3(-CellSize * 0.5f + 0.08f, y + 0.14f, z), new Vector3(0.16f, stepH + 0.28f, stepD + 0.04f), stringerMetal);
            AddBox(st, new Vector3(CellSize * 0.5f - 0.08f, y + 0.14f, z), new Vector3(0.16f, stepH + 0.28f, stepD + 0.04f), stringerMetal);
        }

        return st.Commit();
    }

    /*
     * Initializes a SurfaceTool configured for flat-shaded triangle geometry.
     */
    private static SurfaceTool BeginMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
    }

    /*
     * Emits a two-triangle quad with explicit per-vertex UVs.
     */
    private static void AddUvQuad(
        SurfaceTool st,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector2 uvA,
        Vector2 uvB,
        Vector2 uvC,
        Vector2 uvD,
        Color color)
    {
        AddUvTri(st, a, b, c, uvA, uvB, uvC, color);
        AddUvTri(st, a, c, d, uvA, uvC, uvD, color);
    }

    /*
     * Emits a flat-shaded triangle with a computed outward normal, color, and UVs.
     */
    private static void AddUvTri(
        SurfaceTool st,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector2 uvA,
        Vector2 uvB,
        Vector2 uvC,
        Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        st.SetNormal(normal);
        st.SetColor(color);
        st.SetUV(uvA);
        st.AddVertex(a);
        st.SetUV(uvB);
        st.AddVertex(b);
        st.SetUV(uvC);
        st.AddVertex(c);
    }

    /*
     * Appends an axis-aligned box with subtle directional face shading (brighter top, darker bottom).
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
        AddQuad(st, p010, p110, p111, p011, color * 1.05f);
        AddQuad(st, p001, p101, p100, p000, color * 0.84f);
        AddQuad(st, p010, p011, p001, p000, color * 0.94f);
        AddQuad(st, p111, p110, p100, p101, color * 0.94f);
    }

    /*
     * Appends a two-triangle non-UV quad using sentinel (-1, -1) UVs.
     */
    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTri(st, a, b, c, color);
        AddTri(st, a, c, d, color);
    }

    /*
     * Emits a flat-shaded triangle with sentinel UV (-1, -1) so the belt shader treats it as static metal.
     */
    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = (c - a).Cross(b - a).Normalized();
        Vector2 noUv = new(-1.0f, -1.0f);
        st.SetNormal(normal);
        st.SetColor(color);
        st.SetUV(noUv);
        st.AddVertex(a);
        st.SetUV(noUv);
        st.AddVertex(b);
        st.SetUV(noUv);
        st.AddVertex(c);
    }
}
