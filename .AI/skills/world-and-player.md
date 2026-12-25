# Skill: World Generation, Player Movement & Traversal Hooks

## 1. Infinite Procedural World (`craftory/src/Domain/World/InfiniteWorldGenerator.cs` + `craftory/src/Drivers/Terrain/WorldTerrainView.cs` / `WorldTerrainView.Streaming.cs`)
- **Chunk Size:** `32x32` tiles (`DefaultTileSize = 2.5f` → `80m x 80m` chunks).
- **Async Streaming:** `WorldTerrainView.Streaming.cs` splits nearby simulation chunks (`SimRadiusChunks = 2`: colliders, grass, trees, deposits) from distant visual chunks (`RenderRadiusChunks = 5`: terrain + water only), runs `Generator.GenerateChunk(...)` on background threads, and time-slices main-thread commit steps within `CommitBudgetMs = 2.5f` (`BurstCommitBudgetMs = 8.0f` on initial/teleport load).
- **Radial Biome Layout:**
  - `r < 175m`: Guaranteed **Lush Spawn Basin** (Plains, gentle height, starter `Ilmenite`, `Silicon`, `Coal`, `FreshWater` ponds).
  - `172m..262m`: **Rite-of-Passage Ridge** (peak at `212m`) with 3 carved passes.
  - `r > 262m`: Smooth exponential-blended Voronoi biome patches (**Alpine Mountains**, **Salt Flats**, **Volcanic Crags**) with distance-scaled harshness and ~7.5% rare outer **Lush Oases**.
- **Water:** Global `DefaultWaterLevel = 0.25f`. Shallow bank foam is strictly `< 0.55m` depth in `craftory/src/Drivers/Terrain/WaterMeshBuilder.cs`.

## 2. Player Movement & Traversal (`craftory/src/Gameplay/Player/PlayerController*.cs` + `craftory/src/Domain/Player/PlayerFsm.cs`)
- **Fixed Physics Tick:** `PlayerFsm` tracks roll i-frames, damage grace ticks, stamina, and health independently of FPS.
- **Core Movement (`PlayerController.Movement.cs`):** 1st/3rd person toggle, double jump (2nd jump audio cue), slide (`C`, slope boost + friction stop), Souls-style double-Shift roll (drains stamina), auto-step over foundations, smooth spline belt riding (step-up & passive footsteps suppressed while riding), `N` noclip debug.
- **Era 0–4 Suit Traversal Abilities (`PlayerController.SuitAbilities.cs` + `ProgressionState.HasSuitUpgrade(id)` in `craftory/src/Domain/Player/ProgressionState.cs`):**
  - `SteamVentBoost` (Era 0): Upward impulse (`16.5 m/s`) over working boilers, bloomeries, smelters, or turbines.
  - `WallRun` & `GrappleHook` (Era 1): Side raycast zeroes gravity + camera tilt + resets double jump; grapple anchors to `PowerPylon`s / cliffs.
  - `MagBoots` (Era 2): Vertical metal wall-run + zero-friction belt surfing.
  - `LaserSurf` & `RefractionBlink` (Era 3): Zip-line along `PowerNetwork.ActiveLaserLinks` + short wall blink.
  - `PortalGun` (Era 4): Velocity basis transform from entry to exit portal with re-trigger grace.
