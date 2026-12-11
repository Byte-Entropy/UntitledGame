using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class StructureMeshFactory
{
    public const float CellSize = 2.5f;
    public const float FloorThickness = 0.36f;
    public const float RoofThickness = 0.28f;
    public const float WallHeight = 3.0f;

    public static ArrayMesh BuildStructureMesh(StructureType type) => type switch
    {
        StructureType.Floor => BuildFloorMesh(),
        StructureType.Belt => BuildBeltMesh(),
        StructureType.Wall => BuildWallMesh(),
        StructureType.Roof => BuildRoofMesh(),
        StructureType.Stairs => BuildStairsMesh(),
        _ => BuildFloorMesh()
    };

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
            default:
                size = new Vector3(CellSize, FloorThickness, CellSize);
                offset = new Vector3(0.0f, FloorThickness * 0.5f, 0.0f);
                break;
        }

        return new BoxShape3D { Size = size };
    }

    private static ArrayMesh BuildFloorMesh()
    {
        var st = BeginMesh();
        Color titaniumTop = new(0.56f, 0.59f, 0.63f);
        Color titaniumSkirt = new(0.40f, 0.43f, 0.46f);

        AddBox(st, new Vector3(0.0f, FloorThickness * 0.5f, 0.0f), new Vector3(CellSize, FloorThickness, CellSize), titaniumTop);
        AddBox(st, new Vector3(0.0f, -0.58f, 0.0f), new Vector3(CellSize - 0.16f, 1.16f, CellSize - 0.16f), titaniumSkirt);

        return st.Commit();
    }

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

    private static SurfaceTool BeginMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
    }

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

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTri(st, a, b, c, color);
        AddTri(st, a, c, d, color);
    }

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
