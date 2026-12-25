# Craftory — Static Context & Architecture Reference (For Coding Gem)

> **Purpose:** Compact static knowledge file for a top-level C# mentor / architect Gem.
> Gives complete context on Craftory's structure, invariants, APIs, and extension patterns in ~1/6 the tokens of a raw signature dump. The user implements code themselves — prefer concise architectural guidance, exact file/method targets, idiomatic C# patterns, and explanations of *why* over dumping whole files.

---

## 1. Tech Stack & Repo Basics
- **Game:** Craftory — low-poly 3D industrial automation & survival game (faceted flat-shaded vertex colors, inverted-hull outlines, late-90s industrial metal/brass UI).
- **Engine:** Godot **4.8 Mono** (`.NET 10.0`, C#, Forward+, Jolt Physics, D3D12 on Windows).
- **Repo Root:** `e:\coding\UntitledGame` | **Godot Project:** `e:\coding\UntitledGame\craftory` | **Branch:** `v2-remake`.
- **Shell:** Windows PowerShell 5.1 (use `;`, never `&&`/`||`).
- **Build & Verify:**
  - `dotnet build craftory/Craftory.csproj --nologo -v minimal` (must be **0 warnings, 0 errors**)
  - `.\run_suite.ps1 -Mode all -Level both` (pure-C# regression tests + benchmarks + static integrity audit in `tools/Craftory.Suite/`, must report `ERR=0`)

## 2. Hard Invariants & Conventions
1. **Zero Godot in `src/Domain/`:** Everything in `craftory/src/Domain/` is **100% pure C#** (zero `using Godot;`). That lets `tools/Craftory.Suite/` compile and test the entire factory/world simulation standalone and keeps the `20 TPS` tick deterministic.
2. **Decoupled Tick vs. Frame:** Simulation runs at a fixed `20 TPS` (`0.05s`) via `SimulationRunner._PhysicsProcess` → `SimulationWorld.Advance(delta)`. Rendering (`FactoryVisualManager`, `WorldTerrainView`) is **read-only** and runs in `_Process`.
3. **Active-Only Machine Animations:** Never animate pistons, drills, rotors, beams, fireboxes, or steam puffs unless `machine.State == MachineState.Working`.
4. **Comment Style:** Use `/* ... */` multi-line block comments (not `/// <summary>`) above classes and methods explaining role, caller, and flow; use brief `//` inline comments for non-obvious math, vectors, magic numbers, or ordering rules.
5. **Partial Classes:** Large files (`500+` lines) are split by responsibility into `partial class` files inside their own folder (e.g., `BuildController.*.cs`, `PlayerController.*.cs`, `FactoryMachine.Tick.cs`, `FactoryVisualManager.Machines.cs`, `WorldTerrainView.Streaming.cs`).
6. **UI Style:** Late-90s Cold War industrial gunmetal & brass (`IndustrialTheme`), **no rounded corners** (`corner_radius = 0`), chamfered `CutCornerPanel`s, `AnalogBarGauge`s, tabular monospace live readouts, and cached inline SVG icons. Every modal menu inherits `MenuLayerBase` (registers with `UiMenuStack` so `[Esc]` closes the top menu and manages mouse capture).
7. **Outlines:** Discrete 3D objects (machines, structures, trees, boulders, deposits, bushes, palms, cactuses, wildlife, dog, player) get `object_outline.gdshader` via `OutlineUtil.WithOutline(...)` or `OutlineUtil.ApplyOutlineRecursive(...)`. Flat terrain stays un-outlined.

---

## 3. SOAR-Style Folder Layout (`craftory/src/`)

Notice: **Folder paths** were reorganized into SOAR-style layers, while **C# namespaces** remain the original `Craftory.*` names so existing code stays simple:

| Folder | Namespace(s) | Role |
|---|---|---|
| `src/Core/` | `Craftory.Core`, `Craftory.Simulation`, `Craftory.Interaction` | Boot/composition & runtime services: `GameBootstrap.cs` (attached to `Main`), `SimulationRunner.cs`, `SaveManager.cs`, `Res.cs`, `Config/` (`GameSettings.cs`, `KeybindConfig.cs`, `FrameProfiler.cs`). |
| `src/Domain/` | `Craftory.Simulation` | **Pure C# (zero Godot refs):** `World/` (`InfiniteWorldGenerator`, `WorldChunkData`, `WorldGrid`, `GridTile`, `MineralDeposit`), `Factory/` (`SimulationWorld`, `FactoryMachine` + `.Tick`, `PowerNetwork`, `ISimulationTickable`, `HazardNode`), `Logistics/` (`SplineBelt`, `SplinePipe`, `BeltRouter`, `ConnectionPort`, `CubicHermiteSpline`), `Catalogs/` (`ItemCatalog`, `RecipeCatalog`, `BuildCostCatalog`, `StructureType`, `ToolType`), `Player/` (`PlayerFsm`, `PlayerAppearance`, `ProgressionState`, `SaveData`). |
| `src/Gameplay/` | `Craftory.Interaction`, `Craftory.Rendering` | Godot input, physics & entities: `Player/` (`PlayerController` + `.Movement`, `.SuitAbilities`, `.CombatInventory`, `PlayerScreenshot`), `Building/` (`BuildController` + `.Placement`, `.Splines`, `.Dismantle`, `.Persistence`), `Ecosystem/` (`CompanionDog`, `BiomeWildlifeManager`, `FruitBushManager`, `HazardNodeSpawner`). |
| `src/Drivers/` | `Craftory.Rendering`, `Craftory.Audio` | Godot rendering & audio adapters: `Terrain/` (`WorldTerrainView` + `.Streaming`, `TerrainMeshBuilder`, `WaterMeshBuilder`, `PlainsGrassRenderer`, `WorldPalette`, `MineralDepositView`, `ScannerBeacon`), `Factory/` (`FactoryVisualManager` + `.Machines`, `PrefabRegistry`, `SplineLogisticsMeshBuilder`), `Audio/` (`IndustrialAudioManager`, `FootstepPlayer`). |
| `src/AssetPipeline/` | `Craftory.Tools`, `Craftory.Rendering`, `Craftory.Rendering.Structures`, `Craftory.Rendering.Items` | Procedural mesh builders & offline baker: `AssetBaker.cs`, `Prefabs/` (`StructureMeshFactory`, `PlayerModelFactory`, `ItemMeshFactory`, `CloudLayerFactory`), `Structures/` (`AssetCatalog`, `MeshBuilderUtil`, `OutlineUtil`, `FluidPipeFactory`, `ManualBloomeryFactory`, `MinerMeshFactory`, `PowerStructuresFactory`, `ProcessingMachineFactory`, `RoutingStructuresFactory`, `WaterBoilerFactory`). |
| `src/UI/` | `Craftory.UI` | `Framework/` (`IndustrialTheme`, `MenuLayerBase`, `UiMenuStack`, `SvgFlowchartBuilder`), `Hud/` (`InteractionHud`, `CompassRadarHud`, `DebugOverlay`, `ToolIconView`), `Menus/` (`InventoryMenu`, `MachineInspectorMenu`, `BuildWheelMenu`, `EncyclopediaMenu`, `PauseMenu`, `WorldMapMenu`, `MineralScannerMenu`, `TitleMenu`, `LoadingScreen`, `DebugConsole`). |

**Other Key Paths:**
- `craftory/scenes/TitleScreen.tscn` (entry scene) → `craftory/scenes/Main.tscn` (main gameplay scene).
- `craftory/shaders/`: `lowpoly_world`, `lowpoly_water`, `metal_structure`, `conveyor_belt`, `fluid_shell`, `object_outline`, `overcast_canopy`, `plains_grass`, `glorp_overlay`.
- `craftory/assets/audio/`: `footsteps/*.wav` (generated offline by `tools/generate_footsteps.py`), `sfx/*.wav` (`notification.wav`, `task_complete.wav`).
- `craftory/assets/external/`: third-party `Animals/` (glTF), `Sound/` (Ovani — gitignored), `Water/`.
- `tools/Craftory.Suite/`: `RegressionTests.cs`, `BenchmarkRunner.cs`, `IntegrityAuditor.cs` (checks recipe vs. `PrefabRegistry` port counts & hygiene!).

---

## 4. Scene Tree & Event Flow (`Main.tscn`)
Root `Main` (`GameBootstrap`) holds flat sibling nodes wired by `[Export] NodePath` + C# events:
- `SimulationRunner` → owns `SimulationWorld` (`World`).
- `WorldTerrain` (`WorldTerrainView`) → fires `FootprintMasked(Vector3 center, float half)` (culled by `FruitBushManager.CullUnderBox`), `WeatherToast(string)`. Exposes `IsRaining`, `IsPosMasked(wx, wz, pad)`, `SampleHeightAtWorld(x, z)`, `SampleBiomeAtWorld(x, z)`, `CullGrassUnderBox(center, half)`.
- `Player` (`PlayerController`) → fires `DepositMined`, `InventoryChanged`, `EquipmentChanged`, `BeltLeverPulled`, `PlayerDamaged`, `AttackDodged`, `PlayerRespawned`, `AppearanceChanged`, `StatusToast`.
- `BuildController` → fires `StructureChanged`, `BuildModeChanged`, `ActionToast`, `MachineInspectRequested`, `PipeInspectRequested`.
- `FactoryVisualManager` → owns child managers `IndustrialAudioManager`, `CompanionDog` (`DogToast`), `FruitBushManager` (`BushToast`), `BiomeWildlifeManager` (`WildlifeToast`). Wires their toasts to `InteractionHud.ShowToast`.
- `SaveManager` → atomic JSON save/load (`user://craftory_save.json` via `.tmp` swap) + background autosave.
- `Hud` / `Menus` → `InteractionHud`, `CompassRadarHud`, `DebugOverlay`, `InventoryMenu`, `MachineInspectorMenu`, `BuildWheelMenu`, `EncyclopediaMenu`, `PauseMenu`, `WorldMapMenu`, `MineralScannerMenu`, `LoadingScreen`, `DebugConsole`.

---

## 5. The 20 TPS Simulation Tick (`SimulationWorld.RunSingleTick`)
Strict deterministic order (never break this order):
1. `HazardNode.StepTick()` — 20-tick pulse/telegraph window (`ISimulationTickable`).
2. `PowerNetwork.Step(this)` — zero-alloc BFS from `Working` generators across `PowerPylon` (45m) and unobstructed `LaserRelay` (250m) links; sets `m.IsPowered`.
3. `FactoryMachine.StepTick()` — runs in `Parallel.For` when `>= 16` machines (`ISimulationTickable`).
4. `StepPortalGates()` — teleports items between paired powered `PortalGate`s.
5. `PushMachineOutputsToConnectedBelts()` — pushes product (`BeltOut_0`) and bloomery slag (`BeltOut_1`).
6. `SplineBelt.StepTick(this)` — advances items tail-to-head for clean backpressure, delivers via `TryDeliverFromPort`.
7. `SplinePipe.StepAll(this)` — equalizes fluid pressure, head lift, and valve flow.
8. Fires `TickCompleted?.Invoke(CurrentTick)`.

---

## 6. Key Public Enums & Contracts (Exact Names)
- **`StructureType`:** `Floor=0, Belt=1, Wall=2, Roof=3, Stairs=4, FluidPipe=5, Splitter=6, Merger=7, PipeJunction=8, SupportPole=9, ManualBloomery=10, WaterBoiler=11, SteamMiner=12, ElectricMiner=13, LaserOpticMiner=14, Smelter=15, ChemicalReactor=16, PcbAssembler=17, SteamTurbine=18, PowerPylon=19, LaserRelay=20, PortalGate=21, WaterPump=22, WaterTower=23, StorageDepot=24, SlagSink=25, PipeValve=26`.
- **`BuildMode`:** `Single, AutoConnect, Vertical, Horizontal, Grid`.
- **`ItemId`:**
  - Raw ores (`1..13`): `Ilmenite, Silicon, Coal, Copper, Sphalerite, Galena, Molybdenite, Halite, Lithium, Trona, Cobalt, Cassiterite, Tantalite`.
  - Refined/PCB (`20..36`): `SpongeTitanium, TitaniumIngot, CopperIngot, TinIngot, LeadIngot, BrassIngot, CobaltIngot, SiliconWafer, SodaAsh, FiberglassBoard, ThroughHolePcb, SmdPcb, Slag, MolybdenumLube, TantalumPowder, LiCoCell, SodiumHydroxide`.
  - **Fluids (`40..43`, checked by `ItemCatalog.IsFluid`):** `FreshWater, Brine, Steam, Chlorine`.
  - **Edible solids (`50..52`, checked by `ItemCatalog.IsConsumable`):** `WildBerry (+18 HP), RawMeat (+35 HP), CactusFruit (+24 HP)`.
- **`TerrainBiome`:** `Plains, Mountains, SaltFlats, Volcanic` (radial progression around `(0, 0)` with Rite-of-Passage ridge & rare desert oases `sample.IsOasis`).
- **`HatStyle`:** `Hardhat=0, HeadlampCap=1, WelderVisor=2, None=3, GlorpAntennae=4`.
- **`WeatherMode`:** `Auto, Clear, Rain, Snow, Ash, Glorp` (1-in-50 chance on rain cycle → 120s Glorp storm with `glorp_overlay.gdshader`).
- **`ISimulationTickable`:** `void StepTick();` (implemented by `FactoryMachine`, `HazardNode`).
- **`MenuLayerBase`:** `abstract partial class : CanvasLayer` with `SetOpen(bool)`, `IsOpen`, `protected virtual OnOpened()`, `OnClosed()`, auto-registering with `UiMenuStack`.

---

## 7. "How Do I Add X?" Recipes (Zero-Guesswork)

| Feature | Exact Touchpoints |
|---|---|
| **New Item or Consumable** | 1) `Domain/Catalogs/ItemCatalog.cs`: add enum value (`<40` solid, `40..43` fluid range if fluid, `>=50` consumable/other), `GetMeshKind`, `GetColorRgb`, `GetDisplayName`, `GetHealAmount`. 2) `UI/Framework/IndustrialTheme.cs`: add SVG silhouette in `GetItemIcon`. |
| **New Crafting Recipe** | `Domain/Catalogs/RecipeCatalog.cs` — append `RecipeDef`. Automatically populates `MachineInspectorMenu` and `EncyclopediaMenu` (SVG flowcharts). Also verify machine has enough `BeltIn`/`PipeIn` ports in `PrefabRegistry.cs` (`IntegrityAuditor` checks this!). |
| **New Machine / Structure** | 1) `StructureType.cs` 2) `BuildCostCatalog.cs` 3) `FactoryMachine.cs` + `.Tick.cs` 4) `AssetPipeline/Structures/*Factory.cs` (procedural mesh) 5) `Drivers/Factory/PrefabRegistry.cs` (`BuildPrefabInstance`, `AttachPortMarkers`, `AttachStatusLight`, optional `AttachChimneySteamPuffs`) 6) `UI/Framework/IndustrialTheme.cs` (`GetStructureIcon`) 7) `UI/Menus/BuildWheelMenu.cs`. |
| **New Modal UI Menu** | Subclass `MenuLayerBase`, build UI with `CutCornerPanel` / `IndustrialTheme.StyleIndustrialButton`, override `OnOpened()`/`OnClosed()`, wire hotkey checking `if (!_isOpen && UiMenuStack.IsAnyMenuOpen) return;`. Add node to `Main.tscn`. |
| **New One-Shot Audio SFX** | Add `private AudioStream _myStream` in `Drivers/Audio/IndustrialAudioManager.cs`, load in `_Ready()` with `LoadExternalOrFallback("res://assets/audio/sfx/...", _uiClick)`, add `public static void PlayMySfx() => Instance?.PlayUiOneShot(...)` (or `PlayOneShot`). **Do not** create extra `AudioStreamPlayer` nodes unless overlapping playback is required. |
| **New Persistent Save Field** | 1) Add property with sensible default to `Domain/Player/SaveData.cs` (`CraftorySaveData`). 2) Write it in `SaveManager.CaptureSnapshot()`. 3) Restore (clamping enums/ranges) in `SaveManager.LoadGame()`. |
| **New Cat Hat / Cosmetic** | 1) `Domain/Player/PlayerAppearance.cs` (enum + label + `Cycle*()` modulo). 2) `AssetPipeline/Prefabs/PlayerModelFactory.cs` (mesh under `HardHatMount`). 3) `Core/SaveManager.cs` (update `Math.Clamp` upper bound). |
| **New World Flora / Prop** | Add to `Gameplay/Ecosystem/FruitBushManager.cs` (chunk-hashed deterministic spawn, wrap material with `OutlineUtil.WithOutline`, skip `_terrain.IsPosMasked(wx, wz, pad)`, remove inside `CullUnderBox`). |
| **New Console Command** | Add branch in `UI/Menus/DebugConsole.cs`. |

---

## 8. Shaders, Globals & Port Naming Convention
- **Global Shader Uniforms (`project.godot` `[shader_globals]`):** `fluid_xray_enabled` (`bool`), `fluid_xray_pos` (`vec3`), `fluid_xray_radius` (`float`, `1.05`), `pixelated_mode` (`bool`).
- **Shaders (`craftory/shaders/`):** `lowpoly_world` (terrain/items/deposits/fluid cores), `metal_structure` (triplanar plates/seams/bolts), `fluid_shell` (`metal_structure` + X-ray cutaway sphere), `conveyor_belt` (scrolling chevrons `UV.x >= 0`, metal rails `UV.x < 0`), `lowpoly_water`, `plains_grass`, `object_outline` (inverted-hull `NextPass`), `overcast_canopy`, `glorp_overlay` (screen-space green storm wash).
- **Port Naming (`PrefabRegistry.cs` → `BuildController.RegisterPortsFromPrefab`):** Attach `Marker3D` children named `Port_BeltIn_<n>`, `Port_BeltOut_<n>`, `Port_PipeIn_<n>`, `Port_PipeOut_<n>`, `Port_PipeBi_<n>`, or `Port_Pole_<n>`. Port direction is read from the marker's `-GlobalBasis.Z`.

## 9. Common Godot 4 C# Pitfalls in This Repo
- **Calling `GlobalPosition` / `GlobalBasis` before `AddChild()`:** Throws `!is_inside_tree()` and silently returns `Transform3D()` (causes objects/ragdolls to spawn at `(0,0,0)`). Always `AddChild(node)` **first**, then set `GlobalPosition`/`GlobalBasis`/`Reparent`.
- **`using System;` vs. `Godot.Environment`:** Always qualify `Godot.Environment` when `System` is imported.
- **Instantiating `Node` subclasses in `static` helpers:** Never do `private static readonly IndustrialAudioManager _sfxPlayer = new();` — call `IndustrialAudioManager.Play...()` statically through the scene-tree `Instance`.
- **Single-slot `IsFluid` range bug:** Keep fluids strictly within `FreshWater..Chlorine` (40..43) so newly added solids with higher enum values aren't treated as fluids.
- **Editing `Main.tscn`:** Always preserve Godot `uid://` and `unique_id` values when modifying scenes by hand.
- **Background chunk generation:** `InfiniteWorldGenerator` & `TerrainMeshBuilder.BuildChunkMeshData` run on worker threads — never touch Godot scene-tree nodes off the main thread; return plain arrays and commit inside `PumpChunkPipeline()`.
