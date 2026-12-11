using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class StructureMeshFactory
{
    public const float CellSize = 2.5f;
    public const float WallHeight = 3.0f;

    public static ArrayMesh BuildStructureMesh(StructureType type) => type switch
    {
        StructureType.Floor => BuildFloorMesh(),
        StructureType.Belt => BuildBeltMesh(),
        StructureType.Wall => BuildWallMesh(),
        StructureType.Roof => BuildRoofMesh(),
        _ => BuildFloorMesh()
    };

    public static (Vector3 size, Vector3 offset) GetColliderBox(StructureType type) => type switch
    {
        StructureType.Floor => (new Vector3(CellSize, 0.36f, CellSize), new Vector3(0.0f, 0.18f, 0.0f)),
        StructureType.Belt => (new Vector3(1.36f, 0.36f, CellSize), new Vector3(0.0f, 0.18f, 0.0f)),
        StructureType.Wall => (new Vector3(CellSize, WallHeight, 0.28f), new Vector3(0.0f, WallHeight * 0.5f, -CellSize * 0.5f + 0.14f)),
        StructureType.Roof => (new Vector3(CellSize, 0.28f, CellSize), new Vector3(0.0f, 0.14f, 0.0f)),
        _ => (new Vector3(CellSize, 0.36f, CellSize), new Vector3(0.0f, 0.18f, 0.0f))
    };

    private static ArrayMesh BuildFloorMesh()
    {
        var st = BeginMesh();
        Color titaniumTop = new(0.56f, 0.59f, 0.63f);
        Color titaniumSkirt = new(0.40f, 0.43f, 0.46f);

        AddBox(st, new Vector3(0.0f, 0.18f, 0.0f), new Vector3(CellSize, 0.36f, CellSize), titaniumTop);
        AddBox(st, new Vector3(0.0f, -0.58f, 0.0f), new Vector3(CellSize - 0.16f, 1.16f, CellSize - 0.16f), titaniumSkirt);

        return st.Commit();
    }

    private static ArrayMesh BuildBeltMesh()
    {
        var st = BeginMesh();
        Color frameMetal = new(0.50f, 0.54f, 0.58f);
        Color railMetal = new(0.62f, 0.65f, 0.68f);
        Color beltTrack = new(0.20f, 0.22f, 0.24f);
        Color chevronColor = new(0.76f, 0.62f, 0.20f);

        AddBox(st, new Vector3(0.0f, 0.12f, 0.0f), new Vector3(1.24f, 0.24f, CellSize), frameMetal);
        AddBox(st, new Vector3(-0.62f, 0.25f, 0.0f), new Vector3(0.14f, 0.22f, CellSize), railMetal);
        AddBox(st, new Vector3(0.62f, 0.25f, 0.0f), new Vector3(0.14f, 0.22f, CellSize), railMetal);
        AddBox(st, new Vector3(0.0f, 0.27f, 0.0f), new Vector3(1.04f, 0.08f, CellSize - 0.04f), beltTrack);

        for (int i = -1; i <= 1; i++)
        {
            float z = i * 0.72f;
            AddArrowMark(st, z, 0.325f, chevronColor);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildWallMesh()
    {
        var st = BeginMesh();
        Color wallMetal = new(0.55f, 0.58f, 0.62f);
        Color pillarMetal = new(0.44f, 0.47f, 0.51f);
        float zPos = -CellSize * 0.5f + 0.14f;

        AddBox(st, new Vector3(0.0f, WallHeight * 0.5f, zPos), new Vector3(CellSize, WallHeight, 0.24f), wallMetal);
        AddBox(st, new Vector3(-CellSize * 0.5f + 0.12f, WallHeight * 0.5f, zPos), new Vector3(0.24f, WallHeight, 0.32f), pillarMetal);
        AddBox(st, new Vector3(CellSize * 0.5f - 0.12f, WallHeight * 0.5f, zPos), new Vector3(0.24f, WallHeight, 0.32f), pillarMetal);

        return st.Commit();
    }

    private static ArrayMesh BuildRoofMesh()
    {
        var st = BeginMesh();
        Color roofMetal = new(0.52f, 0.55f, 0.60f);
        Color ribMetal = new(0.42f, 0.45f, 0.49f);

        AddBox(st, new Vector3(0.0f, 0.14f, 0.0f), new Vector3(CellSize, 0.28f, CellSize), roofMetal);
        AddBox(st, new Vector3(-0.75f, 0.31f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);
        AddBox(st, new Vector3(0.0f, 0.31f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);
        AddBox(st, new Vector3(0.75f, 0.31f, 0.0f), new Vector3(0.22f, 0.08f, CellSize), ribMetal);

        return st.Commit();
    }

    private static SurfaceTool BeginMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        return st;
    }

    private static void AddArrowMark(SurfaceTool st, float zCenter, float y, Color color)
    {
        Vector3 tip = new(0.0f, y, zCenter - 0.24f);
        Vector3 left = new(-0.28f, y, zCenter + 0.18f);
        Vector3 right = new(0.28f, y, zCenter + 0.18f);
        AddTri(st, tip, right, left, color);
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
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
    }
}
