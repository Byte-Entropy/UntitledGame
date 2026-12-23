using Craftory.Rendering.Structures;
using Godot;

namespace Craftory.Rendering.Items;

/*
 * Geometric silhouette archetypes for loose items rendered on belts and in world drops.
 */
public enum ItemSilhouette : byte
{
    RawOreChunk = 0,
    Ingot = 1,
    Powder = 2,
    PlatePcb = 3,
    Canister = 4
}

/*
 * Procedural 3D mesh factory for flat-shaded item silhouettes used on belts and baked assets.
 */
public static class ItemMeshFactory
{
    /*
     * Dispatches to the matching silhouette builder and returns its flat-shaded ArrayMesh.
     */
    public static ArrayMesh BuildItemMesh(ItemSilhouette silhouette) => silhouette switch
    {
        ItemSilhouette.RawOreChunk => BuildRawOreChunkMesh(),
        ItemSilhouette.Ingot => BuildIngotMesh(),
        ItemSilhouette.Powder => BuildPowderMesh(),
        ItemSilhouette.PlatePcb => BuildPlatePcbMesh(),
        ItemSilhouette.Canister => BuildCanisterMesh(),
        _ => BuildRawOreChunkMesh()
    };

    /*
     * Builds an irregular 6-sided faceted bipyramid representing a raw ore chunk.
     */
    public static ArrayMesh BuildRawOreChunkMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();

        // Irregular top/bottom peaks and equatorial ring vertices
        Vector3 top = new(0.03f, 0.24f, -0.02f);
        Vector3 bot = new(-0.02f, -0.02f, 0.02f);
        Vector3[] ring =
        {
            new(0.22f, 0.12f, 0.02f),
            new(0.09f, 0.15f, 0.21f),
            new(-0.16f, 0.10f, 0.17f),
            new(-0.23f, 0.14f, -0.06f),
            new(-0.06f, 0.11f, -0.22f),
            new(0.16f, 0.09f, -0.15f)
        };

        for (int i = 0; i < ring.Length; i++)
        {
            int next = (i + 1) % ring.Length;
            float shadeTop = (i & 1) == 0 ? 1.0f : 0.90f;
            float shadeBot = (i & 1) == 0 ? 0.84f : 0.76f;

            MeshBuilderUtil.AddTri(st, top, ring[i], ring[next], new Color(shadeTop, shadeTop, shadeTop));
            MeshBuilderUtil.AddTri(st, bot, ring[next], ring[i], new Color(shadeBot, shadeBot, shadeBot));
        }

        return st.Commit();
    }

    /*
     * Builds a tapered trapezoidal bar mesh for smelted metal ingots.
     */
    public static ArrayMesh BuildIngotMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();

        // Bottom and tapered top corner vertices
        const float bx = 0.22f;
        const float bz = 0.12f;
        const float tx = 0.17f;
        const float tz = 0.085f;
        const float h = 0.11f;

        Vector3 b0 = new(-bx, 0.0f, -bz);
        Vector3 b1 = new(bx, 0.0f, -bz);
        Vector3 b2 = new(bx, 0.0f, bz);
        Vector3 b3 = new(-bx, 0.0f, bz);

        Vector3 t0 = new(-tx, h, -tz);
        Vector3 t1 = new(tx, h, -tz);
        Vector3 t2 = new(tx, h, tz);
        Vector3 t3 = new(-tx, h, tz);

        // Top, bottom, and four angled side faces
        MeshBuilderUtil.AddQuad(st, t0, t1, t2, t3, Colors.White);
        MeshBuilderUtil.AddQuad(st, b3, b2, b1, b0, new Color(0.75f, 0.75f, 0.75f));
        MeshBuilderUtil.AddQuad(st, t1, t0, b0, b1, new Color(0.90f, 0.90f, 0.90f));
        MeshBuilderUtil.AddQuad(st, t3, t2, b2, b3, new Color(0.86f, 0.86f, 0.86f));
        MeshBuilderUtil.AddQuad(st, t0, t3, b3, b0, new Color(0.82f, 0.82f, 0.82f));
        MeshBuilderUtil.AddQuad(st, t2, t1, b1, b2, new Color(0.88f, 0.88f, 0.88f));

        return st.Commit();
    }

    /*
     * Builds a low conical mound mesh for crushed powders and dusts.
     */
    public static ArrayMesh BuildPowderMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, height: 0.14f, bottomRadius: 0.24f, topRadius: 0.04f, sides: 7, color: Colors.White);
        return st.Commit();
    }

    /*
     * Builds a flat rectangular substrate with surface-mounted chips for plates and PCBs.
     */
    public static ArrayMesh BuildPlatePcbMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        // Main board substrate
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.025f, 0.0f), new Vector3(0.38f, 0.045f, 0.28f), Colors.White);
        // Surface-mounted IC chips
        MeshBuilderUtil.AddBox(st, new Vector3(-0.08f, 0.056f, 0.0f), new Vector3(0.11f, 0.020f, 0.11f), new Color(0.78f, 0.78f, 0.78f));
        MeshBuilderUtil.AddBox(st, new Vector3(0.10f, 0.052f, -0.05f), new Vector3(0.08f, 0.016f, 0.05f), new Color(0.88f, 0.88f, 0.88f));
        return st.Commit();
    }

    /*
     * Builds a hexagonal upright cylinder with top and bottom end-caps for fluid canisters.
     */
    public static ArrayMesh BuildCanisterMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        // Main canister body
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.04f, 0.0f), height: 0.26f, bottomRadius: 0.13f, topRadius: 0.13f, sides: 6, color: Colors.White);
        // Bottom and top end-cap rims
        MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, height: 0.045f, bottomRadius: 0.145f, topRadius: 0.145f, sides: 6, color: new Color(0.76f, 0.76f, 0.76f));
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.295f, 0.0f), height: 0.045f, bottomRadius: 0.145f, topRadius: 0.145f, sides: 6, color: new Color(0.76f, 0.76f, 0.76f));
        return st.Commit();
    }
}
