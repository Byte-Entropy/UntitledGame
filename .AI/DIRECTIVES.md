# Craftory — Project Directives & Invariants

## 1. Tech Stack & Environment
- **Engine:** Godot **4.7.2 Mono** (`.NET 8.0`, C#, Forward+, Jolt Physics, D3D12 on Windows).
- **Repo Root:** `e:\coding\UntitledGame` (Godot project root: `e:\coding\UntitledGame\craftory`).
- **Active Branch:** `v2-remake`.
- **Shell:** Windows PowerShell 5.1 — **never** use `&&` or `||`; chain commands with `;`.
- **Build & Verify Command (must pass with 0 warnings, 0 errors before committing):**
  ```powershell
  dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
  ```
- **NuGet:** `craftory/nuget.config` pins `https://api.nuget.org/v3/index.json` so `Godot.NET.Sdk/4.7.2` resolves cleanly.

## 2. Coding & Asset Rules
- **No Comments:** Do **not** add XML `///` summary comments or inline `//` comments in `.cs` or `.gdshader` files (user preference). Keep code self-documenting via clear identifiers.
- **Zero-Blender Procedural Visuals:** All 3D meshes are built in C# via `SurfaceTool` / `ArrayMesh` (and optionally baked to `res://assets/baked/` via `AssetBaker.cs`) with flat-shaded vertex colors and procedural `.gdshader` materials.
- **Decoupled Simulation vs Rendering:**
  - `src/Simulation/` MUST stay **pure C#** (zero `Godot` namespace references) so the `20 TPS` factory loop runs deterministically and off-thread.
  - `src/Rendering/`, `src/Interaction/`, and `src/UI/` read simulation state and never drive crafting/logistics logic from frame rate (`_Process`).
- **Active-Only Machine Animations:** Never animate pistons, drills, rotors, laser beams, emissive fireboxes, or portal fields unless `machine.State == MachineState.Working`.
- **Debug Build Progression Rule:** Keep `ProgressionState.SandboxUnlockAll = true` while in debug/development builds so all eras and machines remain testable until save/load and campaign gating are implemented.
- **Scene Editing (`Main.tscn`):** Always `read_file` on `craftory/scenes/Main.tscn` before editing to preserve Godot-generated `uid://` and `unique_id` values.
- **UI Scaling:** Project uses `window/stretch/mode="canvas_items"` and `aspect="expand"`. Use crisp vector rendering (`StyleBoxFlat` with rounded corners + `AntiAliasing = true`, `CanvasItem._Draw` antialiased polylines, or runtime SVGs via `Image.LoadSvgFromString`).

## 3. Git Hygiene
- Commit in logical, self-contained milestones on `v2-remake` after `dotnet build` succeeds with 0 warnings and 0 errors.
- Avoid leaving untracked temporary files inside `craftory/`.
