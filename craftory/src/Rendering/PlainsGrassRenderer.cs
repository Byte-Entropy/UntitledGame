using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

public static class PlainsGrassRenderer
{
    public static Node3D BuildChunkedPlainsGrass(WorldGrid grid, int seed, int chunkSize = 32, int tuftsPerPlainsChunk = 3400)
    {
        var root = new Node3D { Name = "PlainsGrassRoot" };

        ArrayMesh sharedTuftMesh = BuildGrassTuftMesh();
        var shader = GD.Load<Shader>("res://shaders/plains_grass.gdshader");
        var sharedMat = new ShaderMaterial { Shader = shader };

        var clumpNoise = new FastNoiseLite
        {
            Seed = seed + 4099,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.045f
        };

        int chunksX = Mathf.CeilToInt((float)grid.Width / chunkSize);
        int chunksZ = Mathf.CeilToInt((float)grid.Height / chunkSize);

        for (int cz = 0; cz < chunksZ; cz++)
        {
            for (int cx = 0; cx < chunksX; cx++)
            {
                int startX = cx * chunkSize;
                int startZ = cz * chunkSize;
                int endX = Mathf.Min(startX + chunkSize, grid.Width);
                int endZ = Mathf.Min(startZ + chunkSize, grid.Height);

                if (!ChunkHasPlains(grid, startX, startZ, endX, endZ)) continue;

                var rng = new RandomNumberGenerator { Seed = (ulong)((seed ^ 0x2F6E2B1) + cx * 73856093 + cz * 19349663) };
                var transforms = new List<Transform3D>(tuftsPerPlainsChunk);
                var colors = new List<Color>(tuftsPerPlainsChunk);

                float minWX = startX * grid.TileSize;
                float maxWX = endX * grid.TileSize;
                float minWZ = startZ * grid.TileSize;
                float maxWZ = endZ * grid.TileSize;

                int attempts = tuftsPerPlainsChunk * 3;
                for (int i = 0; i < attempts && transforms.Count < tuftsPerPlainsChunk; i++)
                {
                    float wx = rng.RandfRange(minWX, maxWX);
                    float wz = rng.RandfRange(minWZ, maxWZ);

                    var (gx, gz) = grid.WorldToGrid(wx, wz);
                    if (!grid.InBounds(gx, gz)) continue;

                    GridTile tile = grid.GetTile(gx, gz);
                    if (tile.Biome != TerrainBiome.Plains || tile.IsWater || tile.Slope > 0.30f) continue;

                    float density = (clumpNoise.GetNoise2D(wx, wz) + 1.0f) * 0.5f;
                    if (rng.Randf() > density * 0.95f + 0.12f) continue;

                    float wy = grid.SampleHeightAtWorld(wx, wz);
                    if (wy < grid.WaterLevel + 0.15f) continue;

                    float yaw = rng.RandfRange(0.0f, Mathf.Tau);
                    float tiltX = rng.RandfRange(-0.14f, 0.14f);
                    float tiltZ = rng.RandfRange(-0.14f, 0.14f);
                    float scaleXZ = rng.RandfRange(0.75f, 1.45f);
                    float scaleY = rng.RandfRange(0.65f, 1.65f);

                    Basis basis = Basis.FromEuler(new Vector3(tiltX, yaw, tiltZ)).Scaled(new Vector3(scaleXZ, scaleY, scaleXZ));
                    transforms.Add(new Transform3D(basis, new Vector3(wx, wy - 0.03f, wz)));

                    float shade = rng.RandfRange(0.80f, 1.16f);
                    colors.Add(new Color(shade, shade, shade * 0.95f));
                }

                if (transforms.Count == 0) continue;

                var multiMesh = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = true,
                    Mesh = sharedTuftMesh,
                    InstanceCount = transforms.Count
                };

                for (int i = 0; i < transforms.Count; i++)
                {
                    multiMesh.SetInstanceTransform(i, transforms[i]);
                    multiMesh.SetInstanceColor(i, colors[i]);
                }

                var mmi = new MultiMeshInstance3D
                {
                    Name = $"PlainsGrass_{cx}_{cz}",
                    Multimesh = multiMesh,
                    MaterialOverride = sharedMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    VisibilityRangeEnd = 95.0f,
                    VisibilityRangeEndMargin = 18.0f,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self
                };
                root.AddChild(mmi);
            }
        }

        return root;
    }

    private static bool ChunkHasPlains(WorldGrid grid, int startX, int startZ, int endX, int endZ)
    {
        for (int z = startZ; z < endZ; z += 4)
        {
            for (int x = startX; x < endX; x += 4)
            {
                GridTile t = grid.GetTile(x, z);
                if (t.Biome == TerrainBiome.Plains && !t.IsWater) return true;
            }
        }
        return false;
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
            float h = 0.54f + (i % 2) * 0.12f;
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
