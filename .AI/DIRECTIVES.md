# Craftory — Project Directives & Invariants

## 1. Tech Stack & Environment
- **Engine:** Godot **4.8 Mono** (`.NET 10.0`, C#, Forward+, Jolt Physics, D3D12 on Windows).
- **Repo Root:** `e:\coding\UntitledGame` (Godot project root: `e:\coding\UntitledGame\craftory`).
- **Active Branch:** `v2-remake`.
- **Shell:** Windows PowerShell 5.1 — **never** use `&&` or `||`; chain commands with `;`.
- **Build & Verify Command (must pass with 0 warnings, 0 errors before committing):**
  ```powershell
  dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
  ```
- **NuGet:** `craftory/nuget.config` pins `https://api.nuget.org/v3/index.json` so `Godot.NET.Sdk/4.8.0` resolves cleanly.

## 2. Coding & Asset Rules
- **Readable Code, Multi-Line Comments & Partial Classes:**
  - Prefer **`/* ... */` multi-line block comments** (rather than `/// <summary>` XML tags) on classes and key functions explaining what the function does, who calls it, and how data flows through it.
  - Split large classes (`500+` lines) into focused `partial class` files by responsibility (e.g. `BuildController.Placement.cs`, `PlayerController.Movement.cs`, `FactoryMachine.Tick.cs`).
  - Use clean interfaces / abstract base classes (`ISimulationTickable`, `MenuLayerBase`) where they eliminate duplicated boilerplate and clarify contracts.
  - Keep `docs/ARCHITECTURE.md` up to date when adding major systems.
- **Zero-Blender Procedural Visuals:** All 3D meshes are built in C# via `SurfaceTool` / `ArrayMesh` (and optionally baked to `res://assets/baked/` via `AssetBaker.cs`) with flat-shaded vertex colors and procedural `.gdshader` materials.
- **Decoupled SOAR-Style Layout (`src/Domain/` vs. `src/Drivers/` vs. `src/AssetPipeline/`):**
  - `src/Domain/` MUST stay **pure C#** (zero `Godot` namespace references) so the `20 TPS` factory loop and `tools/Craftory.Suite/` run deterministically without the engine.
  - `src/Core/` holds composition/boot/persistence (`GameBootstrap`, `SimulationRunner`, `SaveManager`, `Config/`).
  - `src/Gameplay/` holds Godot input/physics controllers (`Player/`, `Building/`, `Ecosystem/`).
  - `src/Drivers/` holds Godot rendering/audio adapters (`Terrain/`, `Factory/`, `Audio/`).
  - `src/AssetPipeline/` holds procedural mesh builders & `AssetBaker.cs`.
  - `src/UI/` is split into `Framework/`, `Hud/`, and `Menus/`.
- **Active-Only Machine Animations:** Never animate pistons, drills, rotors, laser beams, emissive fireboxes, or portal fields unless `machine.State == MachineState.Working`.
- **Debug Build Progression Rule:** Keep `ProgressionState.SandboxUnlockAll = true` while in debug/development builds so all eras and machines remain testable until save/load and campaign gating are implemented.
- **Scene Editing (`Main.tscn`):** Always `read_file` on `craftory/scenes/Main.tscn` before editing to preserve Godot-generated `uid://` and `unique_id` values.
- **UI Scaling & Industrial Style:** Project uses `window/stretch/mode="canvas_items"` and `aspect="expand"`. **No rounded corners (`corner_radius = 0`).** Use chamfered `CutCornerPanel`s, `AnalogBarGauge`s, `IndustrialTheme` palette/fonts, `CanvasItem._Draw` polylines, or cached inline SVGs via `Image.LoadSvgFromString`. See `DESIGN_DIRECTIVES.md`.

## 3. Git Hygiene
- Commit in logical, self-contained milestones on `v2-remake` after `dotnet build` succeeds with 0 warnings and 0 errors.
- Avoid leaving untracked temporary files inside `craftory/`.
