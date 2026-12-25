# Craftory Architecture & Developer Guide

> A human-readable map of the codebase. Instead of a 79-class UML spaghetti graph, this guide breaks Craftory into **4 clean layers**, shows **who owns what**, traces **how data moves each frame and each 20 TPS tick**, and gives a **"Where do I edit X?"** cookbook.

---

## 1. The 4-Layer Architecture (SOAR-Style Layout)

Craftory separates **pure C# factory simulation** from **Godot rendering, input, and UI**. Dependencies only point downward:

```mermaid
flowchart TB
    subgraph UI["UI Layer (src/UI/: Framework · Hud · Menus)"]
        HUD["InteractionHud & CompassRadarHud"]
        Menus["InventoryMenu · MachineInspectorMenu · BuildWheelMenu · EncyclopediaMenu · PauseMenu · WorldMapMenu"]
        Theme["IndustrialTheme · MenuLayerBase · UiMenuStack"]
    end

    subgraph Gameplay["Gameplay Layer (src/Gameplay/: Player · Building · Ecosystem)"]
        Player["PlayerController (+ .Movement, .SuitAbilities, .CombatInventory)"]
        Builder["BuildController (+ .Placement, .Splines, .Dismantle, .Persistence)"]
        Life["CompanionDog · BiomeWildlifeManager · FruitBushManager · HazardNodeSpawner"]
    end

    subgraph Drivers["Drivers & AssetPipeline (src/Drivers/ & src/AssetPipeline/)"]
        Terrain["WorldTerrainView (+ .Streaming) (async chunks, grass, water, weather, Glorp)"]
        Vis["FactoryVisualManager (+ .Machines) (machine LOD/anim, belt MultiMeshes, cables, lasers)"]
        Audio["IndustrialAudioManager · FootstepPlayer"]
        Assets["AssetBaker · Prefabs · Structures · OutlineUtil"]
    end

    subgraph Domain["Pure C# Domain Layer (src/Domain/ — ZERO Godot refs)"]
        SimWorld["SimulationWorld (20 TPS fixed loop)"]
        Machines["FactoryMachine (+ .Tick) · RecipeCatalog · ItemCatalog · ProgressionState"]
        Logistics["SplineBelt · SplinePipe · BeltRouter · ConnectionPort · PowerNetwork"]
        WorldGen["InfiniteWorldGenerator · WorldChunkData · PlayerFsm · SaveData"]
    end

    UI --> Gameplay
    UI --> Drivers
    UI --> Domain
    Gameplay --> Drivers
    Gameplay --> Domain
    Drivers --> Domain
    Drivers --> Assets
```

### Golden Rule of the Codebase
- Everything inside `craftory/src/Domain/` is **100% pure C#** with **zero `using Godot;`**.
- `craftory/src/Core/` (`GameBootstrap.cs`, `SimulationRunner.cs`, `SaveManager.cs`, `Config/`) owns composition, the 20 TPS clock bridge, and persistence.
- That's why `tools/Craftory.Suite/` can compile and run all regression tests and benchmarks without launching Godot, and why distant factories keep running at 20 TPS even when their 3D meshes are culled.

---

## 2. Scene Tree & Who Talks to Whom (`scenes/Main.tscn`)

When you play the game (`TitleScreen.tscn` → `Main.tscn`), `Main.tscn` instantiates these sibling nodes and wires them via `[Export] NodePath` properties and C# `event`s:

```mermaid
flowchart LR
    SimRunner["SimulationRunner<br/>(owns SimulationWorld)"]
    Terrain["WorldTerrain<br/>(WorldTerrainView)"]
    Player["Player<br/>(PlayerController)"]
    Builder["BuildController"]
    Vis["FactoryVisualManager<br/>(owns Dog, Bushes, Wildlife, Audio)"]
    Save["SaveManager"]
    HUD["InteractionHud & CompassRadarHud"]
    Menus["Inventory · Inspector · Wheel · Map · Pause · LoadingScreen"]

    SimRunner -->|"20 TPS Tick"| Vis
    Player -->|"GlobalPosition"| Terrain
    Player -->|"DepositMined / InventoryChanged / StatusToast"| HUD
    Player -->|"InventoryChanged / AppearanceChanged"| Menus
    Builder -->|"Registers machines, belts, pipes"| SimRunner
    Builder -->|"Spawns visuals & tracks LOD"| Vis
    Builder -->|"MachineInspectRequested / ActionToast"| Menus
    Builder -->|"Hovered structure / bush / dog"| HUD
    Save -->|"Reads/Writes snapshot"| Player
    Save -->|"Reads/Writes snapshot"| Builder
    Save -->|"Reads/Writes snapshot"| SimRunner
    Save -->|"Reads/Writes pet name"| Vis
```

**How to trace any cross-system call in Rider / VS Code:**
1. **UI → Gameplay:** UI scripts never mutate simulation physics directly; they call methods on `PlayerController`, `BuildController`, `FactoryMachine`, or `SaveManager`.
2. **Gameplay → UI:** `PlayerController`, `BuildController`, `CompanionDog`, `FruitBushManager`, and `BiomeWildlifeManager` fire C# `event`s (`InventoryChanged`, `ActionToast`, `DogToast`, `BushToast`, `WildlifeToast`, `StatusToast`) that `InteractionHud` and menus subscribe to.

---

## 3. The 20 TPS Factory Simulation Loop (`SimulationWorld.cs`)

`SimulationRunner._PhysicsProcess(delta)` feeds time into `SimulationWorld.Advance(delta)`, which accumulates fixed `0.05s` steps (`20 TPS`) and runs systems in a **strict deterministic order**:

```mermaid
flowchart LR
    A["1. PowerNetwork.Rebuild()<br/>Recompute MW grids, pylons & laser LOS"]
    B["2. FactoryMachine.Tick()<br/>Extractors, Boilers, Smelters, Reactors, Pumps"]
    C["3. SplineBelt.Tick()<br/>Advance items tail-to-head + pull/push ports"]
    D["4. SplinePipe.Tick()<br/>Equalize fluid pressure, head lift & valves"]
    E["5. HazardNode.Tick()<br/>Pulse telegraph & radial hit window"]

    A --> B --> C --> D --> E
```

- **Why this order matters:** Power is evaluated first so machines know `IsPowered`; machines produce/consume next; then belts and pipes move items/fluids between machine `ConnectionPort`s without 1-tick stalls or teleporting.
- **Visuals are read-only:** `FactoryVisualManager._Process(delta)` simply reads `machine.State`, `belt.Items`, and `pipe.FillRatio` to update MultiMesh transforms and animations (only within `AnimateLodDistance`).

---

## 4. Common Player Flows (End-to-End Trace)

### Placing a Building or Spline
`Input (LMB)` → `BuildController.HandlePrimaryClick()` → `BuildCostCatalog` check → `SpawnStructure()` / `SpawnSpline()` → creates `FactoryMachine` / `SplineBelt` / `SplinePipe` + registers in `SimulationWorld` → spawns 3D mesh from `PrefabRegistry` → registers with `FactoryVisualManager.TrackMachineVisual()`.

### Mining, Foraging & Healing
- **Ore deposit:** `PlayerController.TryMineHoveredDeposit()` → `MineralDeposit.Mine(1)` → `PlayerController.AddItem()` → `InventoryChanged` event refreshes `InventoryMenu` & `InteractionHud`.
- **Berry bush:** `BuildController.UpdateInspectRaycast()` detects `bush_id` → `[F]` calls `FruitBushManager.TryHarvestBush()` → grants `ItemId.WildBerry`.
- **Wildlife kill:** `PlayerController` raycast hits `wildlife_id` → `BiomeWildlifeManager.HitWildlife()` → spawns physics ragdoll + grants `ItemId.RawMeat`.
- **Eating:** `InventoryMenu` `EAT` button → `PlayerController.TryConsumeFood()` → `PlayerFsm.Heal()`.

### Saving & Loading
`PauseMenu` / autosave timer → `SaveManager.SaveGameAsync()` → `CaptureSnapshot()` builds `CraftorySaveData` → atomic JSON write (`craftory_save.json.tmp` → `craftory_save.json`).
On **Continue**, `TitleMenu` sets `SaveManager.PendingLoadOnStart = true` → loads `Main.tscn` → `SaveManager.DeferredLoad()` restores seed, structures, splines, machine buffers, inventory, player appearance, companion name, and calls `PlayerController.RestoreSavedPosition()` while `LoadingScreen` waits for chunks around the player's saved coordinates.

---

## 5. "Where Do I Edit X?" Cookbook

| I want to... | Open these files |
|---|---|
| **Add a new item or food** | `src/Simulation/ItemCatalog.cs` (`ItemId`, colors, display name, `GetHealAmount`) → `src/UI/IndustrialTheme.cs` (`GetItemIcon`) |
| **Add a new crafting recipe** | `src/Simulation/RecipeCatalog.cs` (`Recipes` list — automatically shows up in `MachineInspectorMenu` and `EncyclopediaMenu`!) |
| **Add a new machine / structure** | `src/Simulation/StructureType.cs` → `src/Simulation/BuildCostCatalog.cs` → `src/Simulation/FactoryMachine.cs` → `src/Rendering/PrefabRegistry.cs` (mesh + `ConnectionPort`s) → `src/UI/IndustrialTheme.cs` (`GetStructureIcon`) |
| **Tweak player movement / slide / roll / animations** | `src/Interaction/PlayerController.cs` (physics, input, camera) + `src/Rendering/PlayerModelFactory.cs` (cat mesh + `AnimateCatModel`) + `src/Simulation/PlayerFsm.cs` (HP, i-frames, roll ticks) |
| **Change terrain, biomes, lakes, or ore rarity** | `src/Simulation/InfiniteWorldGenerator.cs` (math/noise/biomes) + `src/Rendering/WorldPalette.cs` (colors) + `src/Rendering/WorldTerrainView.Streaming.cs` (chunk streaming & props) |
| **Tweak wildlife, berry bushes, or companion dog** | `src/Rendering/BiomeWildlifeManager.cs` · `src/Rendering/FruitBushManager.cs` · `src/Rendering/CompanionDog.cs` |
| **Edit any UI menu or HUD bar** | `src/UI/IndustrialTheme.cs` (palette, fonts, SVGs) + target menu in `src/UI/` (`InventoryMenu.cs`, `InteractionHud.cs`, `MachineInspectorMenu.cs`, `BuildWheelMenu.cs`, `PauseMenu.cs`, `LoadingScreen.cs`) |
| **Change sounds or volume curves** | `src/Audio/IndustrialAudioManager.cs` (machine loops, UI/world SFX) · `src/Audio/FootstepPlayer.cs` (footsteps & slide scrape) |
| **Persist a new field in saves** | `src/Simulation/SaveData.cs` (add property) → `src/Interaction/SaveManager.cs` (`CaptureSnapshot` + `LoadGame`) |
| **Run tests / benchmarks / integrity audit** | PowerShell: `.\run_suite.ps1 -Mode all -Level both` (source in `tools/Craftory.Suite/`) |

---

## 6. SOAR-Style Directory & Partial-Class Map

- `craftory/src/Core/` — Composition root & runtime services (`GameBootstrap.cs`, `SimulationRunner.cs`, `SaveManager.cs`, `Res.cs`, and `Config/`: `GameSettings.cs`, `KeybindConfig.cs`, `FrameProfiler.cs`).
- `craftory/src/Domain/` — Pure C# game rules (ZERO Godot refs, compiled directly by `tools/Craftory.Suite/`):
  - `Domain/World/` — `InfiniteWorldGenerator`, `WorldChunkData`, `WorldGrid`, `GridTile`, `MineralDeposit`.
  - `Domain/Factory/` — `SimulationWorld`, `FactoryMachine` (+ `.Tick.cs`), `PowerNetwork`, `ISimulationTickable`, `HazardNode`.
  - `Domain/Logistics/` — `SplineBelt`, `SplinePipe`, `BeltRouter`, `ConnectionPort`, `CubicHermiteSpline`.
  - `Domain/Catalogs/` — `ItemCatalog`, `RecipeCatalog`, `BuildCostCatalog`, `StructureType`, `ToolType`.
  - `Domain/Player/` — `PlayerFsm`, `PlayerAppearance`, `ProgressionState`, `SaveData`.
- `craftory/src/Gameplay/` — Godot input, physics & world-entity controllers:
  - `Gameplay/Player/` — `PlayerController` (+ `.Movement.cs`, `.SuitAbilities.cs`, `.CombatInventory.cs`).
  - `Gameplay/Building/` — `BuildController` (+ `.Placement.cs`, `.Splines.cs`, `.Dismantle.cs`, `.Persistence.cs`).
  - `Gameplay/Ecosystem/` — `CompanionDog`, `BiomeWildlifeManager`, `FruitBushManager`, `HazardNodeSpawner`.
- `craftory/src/Drivers/` — Godot rendering & audio adapters (consume prefabs/meshes, never define game rules):
  - `Drivers/Terrain/` — `WorldTerrainView` (+ `.Streaming.cs`), `TerrainMeshBuilder`, `WaterMeshBuilder`, `PlainsGrassRenderer`, `WorldPalette`, `MineralDepositView`, `ScannerBeacon`.
  - `Drivers/Factory/` — `FactoryVisualManager` (+ `.Machines.cs`), `PrefabRegistry`, `SplineLogisticsMeshBuilder`.
  - `Drivers/Audio/` — `IndustrialAudioManager`, `FootstepPlayer`.
- `craftory/src/AssetPipeline/` — Where procedural 3D meshes & baked `.res`/`.scn` assets are built:
  - `AssetBaker.cs`, `Prefabs/` (`StructureMeshFactory`, `PlayerModelFactory`, `ItemMeshFactory`, `CloudLayerFactory`), and `Structures/` (`MinerMeshFactory`, `WaterBoilerFactory`, `ProcessingMachineFactory`, etc.).
- `craftory/src/UI/` — Shared UI framework & views:
  - `UI/Framework/` — `IndustrialTheme`, `MenuLayerBase`, `UiMenuStack`, `SvgFlowchartBuilder`.
  - `UI/Hud/` — `InteractionHud`, `CompassRadarHud`, `DebugOverlay`, `ToolIconView`.
  - `UI/Menus/` — `InventoryMenu`, `MachineInspectorMenu`, `BuildWheelMenu`, `EncyclopediaMenu`, `PauseMenu`, `WorldMapMenu`, `MineralScannerMenu`, `TitleMenu`, `LoadingScreen`, `DebugConsole`.
- `craftory/src/Audio/` — Procedural & external sound effects (`IndustrialAudioManager`, `FootstepPlayer`).
- `craftory/shaders/` — Custom `.gdshader` files (`lowpoly_world`, `metal_structure`, `object_outline`, `plains_grass`, `overcast_canopy`, `lowpoly_water`).
- `tools/Craftory.Suite/` — Standalone .NET regression tests, benchmarks, and static integrity auditor.
