# Skill: Shader, Mesh Winding & Popping Rules

## 1. Godot `SurfaceTool` Winding Order (Prevent Inside-Out Meshes!)
In Godot 4, front faces are **clockwise** when viewed from outside:
- Normal computed by `MeshBuilderUtil.AddTri(st, a, b, c)` is `(c - a).Cross(b - a)`.
- **Cylinders along Z (`AddCylinderZ`)**:
  - Side quad: `AddQuad(st, f0, b0, b1, f1)` (where `frontC = -hz`, `backC = +hz`).
  - Caps: `AddTri(st, frontC, f0, f1)` (`-Z`), `AddTri(st, backC, b1, b0)` (`+Z`).
- **Swept Spline Tubes (`SplineLogisticsMeshBuilder.BuildPipeSplineMesh`)**:
  - `ComputeFrame` produces `(right, up, forward)` with `right = forward.Cross(Up)`.
  - Outward-facing quad: `AddFlatQuad(st, p0 + o0a, p0 + o0b, p1 + o1b, p1 + o1a)`.
- **Spline Colliders (`AttachSplineColliders`)**:
  - Belts MUST emit a closed 4-sided prism (top, bottom, left, right) into `SplineBeltCollider` so raycasting from underneath still hits `structure_id` for Dismantle (`X`) and Copy (`MMB`).

## 2. Global Shader Parameters (`craftory/project.godot` + `GameSettings.cs`)
Never hardcode per-material copies of global visual toggles — use `global uniform`:
- `global uniform bool pixelated_mode;` — Supported by all 6 shaders (quantizes UVs/world cells and snaps RGB to 16 levels).
- `global uniform bool fluid_xray_enabled;`
- `global uniform vec3 fluid_xray_pos;` (updated per frame by `FactoryVisualManager.UpdateFluidXRayCutaway`)
- `global uniform float fluid_xray_radius;` (default `1.05m`)

## 3. Fog & Anti-Popping Distance Budget
Keep all shaders and cull radii aligned so nothing pops in front of the fog:
- **Sky horizon & fog color:** `(0.45, 0.50, 0.47)`
- **Shader fog:** `fog_start = 26.0`, `fog_end = 104.0`
- **Grass shrink (`plains_grass.gdshader`):** `grass_fade_start = 62.0`, `grass_fade_end = 94.0`
- **Grass visibility range (`WorldTerrainView.cs`):** `VisibilityRangeEnd = 100.0f`
- **Machine visual cull (`FactoryVisualManager.cs`):** `VisualCullDistance = 122.0f`, `AnimateLodDistance = 42.0f`
- **Terrain chunk stream (`WorldTerrainView.cs`):** `LoadRadiusChunks = 3` (`~192m`), `UnloadRadiusChunks = 4` (`~256m`).
