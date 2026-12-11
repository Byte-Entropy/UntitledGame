using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class PlainsGrassRenderer
{
    public static MultiMeshInstance3D BuildPlainsGrass(WorldGrid grid, int seed, int maxTufts = 9000)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed ^ 0x2F6E2B1) };
        var clumpNoise = new FastNoiseLite
        {
            Seed = seed + 4099,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.045f
        };

        var transforms = new List<Transform3D>(maxTufts);
        var colors = new List<Color>(maxTufts);

        float worldW = grid.Width * grid.TileSize;
        float worldH = grid.Height * grid.TileSize;
        int attempts = maxTufts * 4;

        for (int i = 0; i < attempts && transforms.Count < maxTufts; i++)
        {
            float wx = rng.RandfRange(4.0f, worldW - 4.0f);
            float wz = rng.RandfRange(4.0f, worldH - 4.0f);

            var (gx, gz) = grid.WorldToGrid(wx, wz);
            if (!grid.InBounds(gx, gz)) continue;

            GridTile tile = grid.GetTile(gx, gz);
            if (tile.Biome != TerrainBiome.Plains || tile.Slope > 0.28f) continue;

            float density = (clumpNoise.GetNoise2D(wx, wz) + 1.0f) * 0.5f;
            if (rng.Randf() > density * 0.92f) continue;

            float wy = grid.SampleHeightAtWorld(wx, wz);
            float yaw = rng.RandfRange(0.0f, Mathf.Tau);
            float scaleXZ = rng.RandfRange(0.75f, 1.35f);
            float scaleY = rng.RandfRange(0.65f, 1.45f);

            Basis basis = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
            transforms.Add(new Transform3D(basis, new Vector3(wx, wy - 0.03f, wz)));

            float shade = rng.RandfRange(0.84f, 1.14f);
            colors.Add(new Color(shade, shade, shade * 0.96f));
        }

        var multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = BuildGrassTuftMesh(),
            InstanceCount = transforms.Count
        };

        for (int i = 0; i < transforms.Count; i++)
        {
            multiMesh.SetInstanceTransform(i, transforms[i]);
            multiMesh.SetInstanceColor(i, colors[i]);
        }

        var shader = GD.Load<Shader>("res://shaders/plains_grass.gdshader");
        var mat = new ShaderMaterial { Shader = shader };

        return new MultiMeshInstance3D
        {
            Name = "PlainsGrassMultiMesh",
            Multimesh = multiMesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private static ArrayMesh BuildGrassTuftMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);

        for (int i = 0; i < 3; i++)
        {
            float angle = i * (Mathf.Pi / 3.0f);
            float dx = Mathf.Cos(angle) * 0.16f;
            float dz = Mathf.Sin(angle) * 0.16f;
            float h = 0.52f + (i % 2) * 0.10f;
            float leanX = -Mathf.Sin(angle) * 0.06f;
            float leanZ = Mathf.Cos(angle) * 0.06f;

            Vector3 bL = new(-dx, 0.0f, -dz);
            Vector3 bR = new(dx, 0.0f, dz);
            Vector3 mL = new(-dx * 0.55f + leanX * 0.4f, h * 0.52f, -dz * 0.55f + leanZ * 0.4f);
            Vector3 mR = new(dx * 0.55f + leanX * 0.4f, h * 0.52f, dz * 0.55f + leanZ * 0.4f);
            Vector3 tip = new(leanX, h, leanZ);

            AddBladeTri(st, bL, bR, mR, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.52f));
            AddBladeTri(st, bL, mR, mL, new Vector2(0f, 0f), new Vector2(1f, 0.52f), new Vector2(0f, 0.52f));
            AddBladeTri(st, mL, mR, tip, new Vector2(0f, 0.52f), new Vector2(1f, 0.52f), new Vector2(0.5f, 1.0f));
        }

        return st.Commit();
    }

    private static void AddBladeTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
    {
        Vector3 n = (c - a).Cross(b - a).Normalized();
        st.SetNormal(n);
        st.SetColor(Colors.White);
        st.SetUV(uvA);
        st.AddVertex(a);
        st.SetUV(uvB);
        st.AddVertex(b);
        st.SetUV(uvC);
        st.AddVertex(c);
    }
}
