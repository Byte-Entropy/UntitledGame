using Godot;

namespace Craftory.Rendering.Structures;

public static class WaterBoilerFactory
{
    public static Node3D CreateWaterBoiler(Material? metalMat = null)
    {
        var root = new Node3D { Name = "WaterBoiler" };
        Material mat = MeshBuilderUtil.LoadFluidShellMaterial();

        var st = MeshBuilderUtil.BeginFlatMesh();
        Color tankSteel = new(0.45f, 0.49f, 0.52f);
        Color darkFrame = new(0.26f, 0.28f, 0.31f);
        Color brassTrim = new(0.74f, 0.58f, 0.26f);
        Color pumpCopper = new(0.56f, 0.39f, 0.28f);

        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.14f, 0.0f), new Vector3(2.20f, 0.28f, 3.20f), darkFrame);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.62f, 0.52f, -0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(st, new Vector3(0.62f, 0.52f, -0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(st, new Vector3(-0.62f, 0.52f, 0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);
        MeshBuilderUtil.AddBox(st, new Vector3(0.62f, 0.52f, 0.95f), new Vector3(0.32f, 0.55f, 0.26f), darkFrame);

        Vector3 tankCenter = new(0.0f, 1.32f, 0.0f);
        MeshBuilderUtil.AddCylinderZ(st, tankCenter, 2.75f, 0.84f, 8, tankSteel);

        MeshBuilderUtil.AddCylinderZ(st, tankCenter + new Vector3(0.0f, 0.0f, -1.18f), 0.14f, 0.89f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(st, tankCenter, 0.16f, 0.89f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(st, tankCenter + new Vector3(0.0f, 0.0f, 1.18f), 0.14f, 0.89f, 8, brassTrim);

        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 1.98f, 0.82f), 1.95f, 0.28f, 0.22f, 8, darkFrame);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 3.93f, 0.82f), 0.18f, 0.28f, 0.26f, 8, brassTrim);

        MeshBuilderUtil.AddBox(st, new Vector3(0.95f, 0.62f, -0.65f), new Vector3(0.62f, 0.72f, 0.85f), pumpCopper);
        MeshBuilderUtil.AddCylinderZ(st, new Vector3(0.95f, 0.62f, -1.22f), 0.36f, 0.22f, 6, brassTrim);

        Vector3 gaugeCenter = new(0.0f, 1.44f, -1.42f);
        MeshBuilderUtil.AddCylinderZ(st, gaugeCenter, 0.12f, 0.30f, 8, brassTrim);
        MeshBuilderUtil.AddCylinderZ(st, gaugeCenter + new Vector3(0.0f, 0.0f, -0.05f), 0.04f, 0.24f, 8, new Color(0.88f, 0.86f, 0.78f));

        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerBody",
            Mesh = st.Commit(),
            MaterialOverride = mat
        });

        var fluidSt = MeshBuilderUtil.BeginFlatMesh();
        Color waterGlow = new(0.22f, 0.72f, 0.88f);
        MeshBuilderUtil.AddCylinderZ(fluidSt, tankCenter, 2.52f, 0.72f, 8, waterGlow);
        root.AddChild(new MeshInstance3D
        {
            Name = "BoilerFluidCore",
            Mesh = fluidSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var needlePivot = new Node3D
        {
            Name = "PressureNeedle",
            Position = gaugeCenter + new Vector3(0.0f, 0.0f, -0.09f)
        };
        var needleSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(needleSt, new Vector3(0.0f, 0.08f, 0.0f), new Vector3(0.032f, 0.18f, 0.02f), new Color(0.88f, 0.16f, 0.12f));
        needlePivot.AddChild(new MeshInstance3D
        {
            Mesh = needleSt.Commit(),
            MaterialOverride = MeshBuilderUtil.LoadWorldMaterial()
        });
        root.AddChild(needlePivot);

        return root;
    }
}
