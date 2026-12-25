# Craftory — Project Structure & File Map (SOAR-Style Layout)

## 1. Scene Tree (`craftory/scenes/Main.tscn`)
Root `Main` (`Node3D` — `src/Core/GameBootstrap.cs`):
- `WorldEnvironment` / `Sun (DirectionalLight3D)` — Overcast sky, fog, sun tint (shifts green during Glorp weather).
- `WorldTerrain` (`src/Drivers/Terrain/WorldTerrainView.cs`) — Async `32x32` chunk streaming, terrain/water/grass/props, weather (`Auto/Clear/Rain/Snow/Ash/Glorp`), mineral beacons.
- `Player` (`src/Gameplay/Player/PlayerController.cs`) — 1st/3rd-person Cat Engineer, movement/slide/roll/suit abilities, mining/combat, inventory, articulated ragdoll.
- `SimulationRunner` (`src/Core/SimulationRunner.cs`) — Drives `SimulationWorld.Advance(delta)` at `20 TPS` in `_PhysicsProcess`.
- `SaveManager` (`src/Core/SaveManager.cs`) — Atomic JSON Save/Load (`user://craftory_save.json`) + 90s autosave (`PendingLoadOnStart` from `TitleScreen.tscn`).
- `BuildController` (`src/Gameplay/Building/BuildController.cs`) — Build/dismantle (`X`), Hermite spline belts/pipes, port snapping, inline addons, `MMB` copy, `[F]` interact.
- `FactoryVisualManager` (`src/Drivers/Factory/FactoryVisualManager.cs`) — Belt item `MultiMeshInstance3D`s, machine LOD/active-only animations, pipe fluid cores + X-ray cutaway, laser beams, pylon cables. Owns `IndustrialAudioManager`, `CompanionDog`, `FruitBushManager`, and `BiomeWildlifeManager`.
- `HazardNodeSpawner` (`src/Gameplay/Ecosystem/HazardNodeSpawner.cs`) — Stationary pulsing combat hazards.
- `AssetBaker` (`src/AssetPipeline/AssetBaker.cs`) — Offline `[Tool]` baker writing `.res`/`.scn` to `res://assets/baked/`.
- **HUD (`src/UI/Hud/`):** `InteractionHud`, `CompassRadarHud`, `DebugOverlay` (`F3`).
- **Menus (`src/UI/Menus/`):** `PauseMenu` (`Esc`), `InventoryMenu` (`Tab`, extends `MenuLayerBase`), `BuildWheelMenu` (`Q`), `MineralScannerMenu` (`V`), `EncyclopediaMenu` (`H`), `WorldMapMenu` (`M`), `MachineInspectorMenu` (`F`), `LoadingScreen`, `DebugConsole` (`` ` `` / `F2`).

## 2. Source Tree (`craftory/src/`)

| Folder | Key Files |
|---|---|
| `src/Core/` | `GameBootstrap.cs`, `SimulationRunner.cs`, `SaveManager.cs`, `Res.cs`, `Config/` (`GameSettings.cs`, `KeybindConfig.cs`, `FrameProfiler.cs`). |
| `src/Domain/` *(Pure C#, ZERO Godot refs)* | `World/` (`InfiniteWorldGenerator`, `WorldChunkData`, `WorldGrid`, `GridTile`, `MineralDeposit`) · `Factory/` (`SimulationWorld`, `FactoryMachine` + `.Tick.cs`, `PowerNetwork`, `ISimulationTickable`, `HazardNode`) · `Logistics/` (`SplineBelt`, `SplinePipe`, `BeltRouter`, `ConnectionPort`, `CubicHermiteSpline`) · `Catalogs/` (`ItemCatalog`, `RecipeCatalog`, `BuildCostCatalog`, `StructureType`, `ToolType`) · `Player/` (`PlayerFsm`, `PlayerAppearance`, `ProgressionState`, `SaveData`). |
| `src/Gameplay/` | `Player/` (`PlayerController` + `.Movement.cs`, `.SuitAbilities.cs`, `.CombatInventory.cs`, `PlayerScreenshot.cs`) · `Building/` (`BuildController` + `.Placement.cs`, `.Splines.cs`, `.Dismantle.cs`, `.Persistence.cs`) · `Ecosystem/` (`CompanionDog`, `BiomeWildlifeManager`, `FruitBushManager`, `HazardNodeSpawner`). |
| `src/Drivers/` | `Terrain/` (`WorldTerrainView` + `.Streaming.cs`, `TerrainMeshBuilder`, `WaterMeshBuilder`, `PlainsGrassRenderer`, `WorldPalette`, `MineralDepositView`, `ScannerBeacon`) · `Factory/` (`FactoryVisualManager` + `.Machines.cs`, `PrefabRegistry`, `SplineLogisticsMeshBuilder`) · `Audio/` (`IndustrialAudioManager`, `FootstepPlayer`). |
| `src/AssetPipeline/` | `AssetBaker.cs`, `Prefabs/` (`StructureMeshFactory`, `PlayerModelFactory`, `ItemMeshFactory`, `CloudLayerFactory`), `Structures/` (`AssetCatalog`, `MeshBuilderUtil`, `OutlineUtil`, `FluidPipeFactory`, `ManualBloomeryFactory`, `MinerMeshFactory`, `PowerStructuresFactory`, `ProcessingMachineFactory`, `RoutingStructuresFactory`, `WaterBoilerFactory`). |
| `src/UI/` | `Framework/` (`IndustrialTheme`, `MenuLayerBase`, `UiMenuStack`, `SvgFlowchartBuilder`), `Hud/`, `Menus/`. |

## 3. Shaders (`craftory/shaders/`) & Globals (`project.godot`)
**Global Uniforms (`[shader_globals]` in `project.godot`):**
- `fluid_xray_enabled` (`bool`), `fluid_xray_pos` (`vec3`), `fluid_xray_radius` (`float`, `1.05`), `pixelated_mode` (`bool`).

**Shaders:**
- `lowpoly_world.gdshader` — Faceted terrain, deposits, items, fluid cores.
- `metal_structure.gdshader` — Triplanar metal plates, seams, bolts (floors, walls, machine chassis).
- `fluid_shell.gdshader` — Same as `metal_structure` + world-space X-ray cutaway sphere with cyan rim (fluid tank/pipe outer skins only).
- `conveyor_belt.gdshader` — Animated chevron track (`UV.x >= 0`) + triplanar metal plates on rails/underside (`UV.x < 0`).
- `lowpoly_water.gdshader` — Translucent faceted waves, depth tint, thin shoreline foam ring.
- `plains_grass.gdshader` — 5-blade wind wave ribbons with smooth distance shrink (`62m..94m`).
- `object_outline.gdshader` — Inverted-hull dark outline `NextPass` applied via `OutlineUtil`.
- `overcast_canopy.gdshader` — Soft overcast cloud dome overhead.
- `glorp_overlay.gdshader` — Full-screen green Glorp storm post-process overlay.

## 4. Port Naming Convention (`PrefabRegistry.cs`)
Every attachable `Marker3D` child on a prefab follows:
- `Port_BeltIn_<n>`, `Port_BeltOut_<n>`
- `Port_PipeIn_<n>`, `Port_PipeOut_<n>`, `Port_PipeBi_<n>`
- `Port_Pole_<n>`

`BuildController.RegisterPortsFromPrefab` automatically parses these names and registers them in `SimulationWorld.Ports` using the marker's `-GlobalBasis.Z` as port direction.
