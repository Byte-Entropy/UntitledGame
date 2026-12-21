# Craftory — Project Structure & File Map

## 1. Scene Tree (`craftory/scenes/Main.tscn`)
Root `Main (Node3D)`:
- `WorldEnvironment` — Overcast sky + `CameraAttributesPractical` (far DOF blur toggled by `GameSettings`).
- `Sun (DirectionalLight3D)` — Main shadow-casting directional light.
- `WorldTerrain (WorldTerrainView.cs)` — Infinite async `32x32` chunk streaming, terrain, water, grass, ore deposits, scanner beacons.
- `Player (PlayerController.cs)` — 1st/3rd person movement, slide/roll/double-jump, belt riding, mining, audio.
- `SimulationRunner (SimulationRunner.cs)` — Drives `SimulationWorld.Advance(delta)` at `20 TPS` in `_PhysicsProcess`.
- `HazardNodeSpawner (HazardNodeSpawner.cs)` — Static pulsing test hazards.
- `FactoryVisualManager (FactoryVisualManager.cs)` — `MultiMeshInstance3D` belt item rendering (5 silhouettes), machine LOD/animations, pipe fluid cores, fluid X-ray look cutaway.
- `BuildController (BuildController.cs)` — Raycast build/dismantle (`X`), spline belt/pipe placement, port snapping, auto support poles, `MMB` copy, `F` interact.
- `PauseMenu (PauseMenu.cs)` — `Esc` menu: Resume, Rebindable Controls, Sound, Video & Options (`GameSettings`).
- `DebugOverlay (DebugOverlay.cs)` — `F3` telemetry (FPS, coords, speed, biome).
- `InteractionHud (InteractionHud.cs)` — Health/stamina bars, crosshair, hotbar (`ToolIconView`), status prompts, dismantle progress.
- `MineralScannerMenu (MineralScannerMenu.cs)` — `V` ore scanner wheel.
- `InventoryMenu (InventoryMenu.cs)` — `Tab` 3D character preview + inventory list.
- `BuildWheelMenu (BuildWheelMenu.cs)` — `Q` hold-by-default (optionally toggle) 6-category radial menu: `STRUCTURES`, `CONVEYORS`, `PIPES`, `EXTRACTORS`, `PROCESSING`, `POWER`.
- `EncyclopediaMenu (EncyclopediaMenu.cs)` — `H` Field Guide with integrated Era 0–4 Milestones tab, ordered SVG process flowcharts (`SvgFlowchartBuilder`), Power tab, and Mineral Schematic Cards.
- `WorldMapMenu (WorldMapMenu.cs)` — `M` interactive pan/zoom World Survey Map revealing discovered chunks in a 2-chunk radius around the player.
- `MachineInspectorMenu (MachineInspectorMenu.cs)` — `F` live machine/pipe UI (state, recipe selector, pressure/fluid bars, real inventory transfers, manual Water Pump crank, Pipe Flush, clear Slag, collect outputs).
- `SaveManager (SaveManager.cs)` — JSON Save/Load (`user://craftory_save.json`, `SaveVersion = 1`) + 90s autosave (`PendingLoadOnStart` flag from standalone `scenes/TitleScreen.tscn`).
- `UiMenuStack (UiMenuStack.cs)` — Centralized modal menu stack so mouse stays visible while any menu/machine UI is open and `Esc` closes the top menu before opening `PauseMenu`.
- `CompassRadarHud (CompassRadarHud.cs)` — Top compass strip + top-right mini-radar (Spawn Basin, mineral veins, placed machines).
- `AssetBaker (AssetBaker.cs)` — `[Tool]` offline `.res`/`.scn` asset baker.

## 2. Source Tree (`craftory/src/`)

### `src/Simulation/` (Pure C# — NO `using Godot;`)
| File | Responsibility |
| :--- | :--- |
| `SimulationWorld.cs` | Master `20 TPS` loop: Hazards → `PowerNetwork` → `FactoryMachine`s (parallel when ≥16) → `PortalGate`s → Belt outputs → `SplineBelt`s → `SplinePipe`s. |
| `SimulationRunner.cs` | Godot `Node` bridge calling `World.Advance(delta)` in `_PhysicsProcess`. |
| `StructureType.cs` | `StructureType` enum, `BuildMode` enum, `PlacedStructure` helpers (`IsMachine`, `IsRoutingBlock`, `IsSplineType`, `ToMachineKind`, `GetDisplayName`). |
| `ItemCatalog.cs` | `ItemId` enum (ores, refined metals/PCBs, fluids `>= 40`), `ItemMeshKind` (5 silhouettes), `IsFluid`, RGB colors, display names, basic smelt map. |
| `RecipeCatalog.cs` | Ordered Era 0–4 `RecipeDef` table (multi-solid + fluid inputs/outputs, tick duration, MW draw/gen). Drives both simulation and SVG Field Guide. |
| `ProgressionState.cs` | Era 0–4 milestones, Suit Traversal upgrade flags, `SandboxUnlockAll = true` in debug builds. |
| `PowerNetwork.cs` | Proximity `PowerPylon` (`35m` machine / `45m` link), `SteamTurbine` (`+40 MW`), `LaserRelay` (`250m` link), satisfaction ratio. |
| `FactoryMachine.cs` | `MachineKind` & `MachineState` FSM (`Idle/Working/Blocked/Starved`), buffers, steam/power checks, fuel/slag, `PortalGate` transfer. |
| `ConnectionPort.cs` | `PortType` (`BeltIn`, `BeltOut`, `PipeIn`, `PipeOut`, `PipeBi`, `Pole`) + `PortRegistry`. |
| `CubicHermiteSpline.cs` | Cubic Hermite curve + 64-sample arc-length LUT for arbitrary-angle belts & pipes. |
| `SplineBelt.cs` | 1D arc-length item queue with backpressure & `ReverseInPlace()`. |
| `SplinePipe.cs` | Fluid propagation (`Steam/FreshWater/Brine/Chlorine`), head lift (`14m`), flow rate, `PipeIn` delivery to machines. |
| `BeltRouter.cs` | Round-robin `Splitter` & `Merger` routing via `PortRegistry`. |
| `InfiniteWorldGenerator.cs` | Seeded infinite height/biome sampler: Spawn Basin (`r < 175m`), Rite-of-Passage Ridge (`172–262m`), smooth exponential Voronoi biomes + rare Lush Oases. |
| `WorldChunkData.cs` / `GridTile.cs` / `MineralDeposit.cs` | Per-chunk terrain heights, tiles, water/shore flags, infinite ore deposits. |
| `PlayerFsm.cs` / `HazardNode.cs` / `ToolType.cs` | Fixed-tick player combat/roll i-frames, hazard pulses, hotbar tool enum. |

### `src/Rendering/`
| File | Responsibility |
| :--- | :--- |
| `PrefabRegistry.cs` | Loads baked `.res`/`.scn` or builds runtime prefabs + attaches `Marker3D` ports (`Port_<Type>_<Idx>`). |
| `FactoryVisualManager.cs` | 5 `MultiMeshInstance3D` belt item pools, machine LOD & active-only animations, pipe/boiler fluid core visibility, camera raycast for `fluid_xray_pos`. |
| `SplineLogisticsMeshBuilder.cs` | Swept belt mesh (with closed inner rails + 4-sided prism collider), pipe outer shell, pipe inner fluid core. |
| `WorldTerrainView.cs` / `TerrainMeshBuilder.cs` / `WaterMeshBuilder.cs` / `PlainsGrassRenderer.cs` | Async chunk streaming (`Task.Run` + `ConcurrentQueue`), terrain/water/grass mesh builders. |
| `Structures/MeshBuilderUtil.cs` | `AddBox`, `AddFrustumY`, `AddCylinderZ`, `AddStrut`, material loaders (`LoadMetalMaterial`, `LoadFluidShellMaterial`, `LoadWorldMaterial`). |
| `Structures/*Factory.cs` | `ManualBloomeryFactory`, `WaterBoilerFactory`, `MinerMeshFactory`, `ProcessingMachineFactory`, `RoutingStructuresFactory`, `PowerStructuresFactory`, `FluidPipeFactory`. |

### `src/Interaction/`, `src/UI/`, `src/Audio/`, `src/Tools/`
- `BuildController.cs`, `PlayerController.cs`, `GameSettings.cs`, `KeybindConfig.cs`.
- `BuildWheelMenu.cs`, `EncyclopediaMenu.cs`, `SvgFlowchartBuilder.cs`, `PauseMenu.cs`, `InteractionHud.cs`, `InventoryMenu.cs`, `MineralScannerMenu.cs`, `DebugOverlay.cs`, `ToolIconView.cs`.
- `FootstepPlayer.cs` (pre-baked lo-fi bitcrushed biome footsteps + jump/damage cues).
- `AssetBaker.cs` (offline `[Tool]` baker to `res://assets/baked/`).

## 3. Shaders (`craftory/shaders/`) & Globals (`project.godot`)
**Global Uniforms (`[shader_globals]` in `project.godot`):**
- `fluid_xray_enabled` (`bool`), `fluid_xray_pos` (`vec3`), `fluid_xray_radius` (`float`, `1.05`), `pixelated_mode` (`bool`).

**Shaders:**
- `lowpoly_world.gdshader` — Faceted terrain, deposits, items, fluid cores.
- `metal_structure.gdshader` — Triplanar metal plates, seams, bolts (floors, walls, machine chassis).
- `fluid_shell.gdshader` — Same as `metal_structure` + world-space X-ray cutaway sphere with cyan rim (ONLY on fluid tank/pipe outer skins).
- `conveyor_belt.gdshader` — Animated chevron track (`UV.x >= 0`) + triplanar metal plates on rails/underside (`UV.x < 0`).
- `lowpoly_water.gdshader` — Translucent faceted waves, depth tint, thin shoreline foam ring.
- `plains_grass.gdshader` — 5-blade wind wave ribbons with smooth distance shrink (`62m..94m`).

## 4. Port Naming Convention (`PrefabRegistry.cs`)
Every attachable `Marker3D` child on a prefab follows:
- `Port_BeltIn_<n>`, `Port_BeltOut_<n>`
- `Port_PipeIn_<n>`, `Port_PipeOut_<n>`, `Port_PipeBi_<n>`
- `Port_Pole_<n>`

`BuildController.RegisterPortsFromPrefab` automatically parses these names and registers them in `SimulationWorld.Ports` using the marker's `-GlobalBasis.Z` as port direction.
