# Skill: World Generation, Player Movement & Traversal Hooks

## 1. Infinite Procedural World (`InfiniteWorldGenerator.cs` + `WorldTerrainView.cs`)
- **Chunk Size:** `32x32` tiles (`TileSize = 2.0f` → `64m x 64m` chunks).
- **Async Streaming:** `WorldTerrainView` dispatches `Generator.GenerateChunk(cx, cz, size)` via `Task.Run`, enqueues into `ConcurrentQueue<WorldChunkData>`, and commits up to `MaxCommitsPerFrame = 2` on the main thread.
- **Radial Biome Layout:**
  - `r < 175m`: Guaranteed **Lush Spawn Basin** (Plains, gentle height, starter `Ilmenite`, `Silicon`, `Coal`, `FreshWater` ponds).
  - `172m..262m`: **Rite-of-Passage Ridge** with 3 carved passes.
  - `r > 262m`: Smooth exponential-blended Voronoi biome patches (**Alpine Mountains**, **Salt Flats**, **Volcanic Crags**) with distance-scaled harshness and ~7.5% rare outer **Lush Oases**.
- **Water:** Global `WaterLevel`. Shallow bank foam is strictly `< 0.55m` depth in `WaterMeshBuilder.cs`.

## 2. Player Movement & Traversal (`PlayerController.cs` + `PlayerFsm.cs`)
- **Fixed Physics Tick:** `PlayerFsm` tracks roll i-frames, damage grace ticks, stamina, and health independently of FPS.
- **Current Movement:** 1st/3rd person toggle, double jump (2nd jump audio cue), slide (`C`, slope boost + friction stop), Souls-style double-Shift roll (drains stamina), auto-step over foundations, smooth spline belt riding (step-up & passive footsteps suppressed while riding), `N` noclip debug.
- **Planned Era 0–4 Suit Traversal Hooks (`ProgressionState.HasSuitUpgrade(id)`):**
  - `SteamVentBoost` (Era 0): Upward impulse over venting pipes/boilers.
  - `WallRun` & `GrappleHook` (Era 1): Side raycast (`0.8m`) zeroes gravity + `12°` camera tilt + resets double jump; grapple anchors to `PowerPylon`s / cliffs.
  - `MagBoots` (Era 2): Vertical metal wall-run + zero-friction belt surfing.
  - `LaserSurf` & `RefractionBlink` (Era 3): Zip-line along `PowerNetwork.ActiveLaserLinks` + short wall blink.
  - `PortalGun` (Era 4): Velocity basis transform from entry to exit portal with `0.15s` re-trigger grace.
