# Skill: Add or Modify a Structure / Machine

Follow this exact checklist — no repo-wide grep needed.

## 1. Register Enum, Costs & Display Metadata
- **`craftory/src/Domain/Catalogs/StructureType.cs`**:
  - Add value to `StructureType` enum (keep machines `>= StructureType.ManualBloomery`).
  - Map in `PlacedStructure.ToMachineKind(StructureType)` and `PlacedStructure.GetDisplayName(StructureType)`.
- **`craftory/src/Domain/Catalogs/BuildCostCatalog.cs`**:
  - Add a non-empty, non-fluid build cost in `BuildCostCatalog.GetCost(StructureType)` (enforced by `BuildCostCatalog_ValidNonFluidCosts` in `Craftory.Suite`).
- **`craftory/src/Domain/Player/ProgressionState.cs`**:
  - Add era mapping in `ProgressionState.GetStructureEra(StructureType)`.

## 2. Simulation Behavior
- **`craftory/src/Domain/Factory/FactoryMachine.cs`**:
  - Add enum value to `MachineKind`.
  - Configure `CraftDurationTicks`, `PowerGenerationMw`, and `PowerDrawMw` in the constructor.
  - Update `SupportsRecipeSelection`, `SupportsClockTuning`, `HasChimney`, or `IsMiner` if applicable.
  - If the machine accepts fluid inputs via pipes, add a case in `AcceptsFluidInput(ItemId)` (otherwise `SupplyFluid()` rejects incoming fluids).
- **`craftory/src/Domain/Factory/FactoryMachine.Tick.cs`**:
  - Add tick logic in `StepTick()` (respect `IsPowered` for electric machines, `FluidInputItem == ItemId.Steam` for steam machines).
- If power-related (`PowerPylon` / `LaserRelay` / generator), update `craftory/src/Domain/Factory/PowerNetwork.cs` if needed.

## 3. Procedural Mesh & Fluid Cutaway Rules
- Add builder method in the appropriate factory under `craftory/src/AssetPipeline/Structures/`:
  - `PowerStructuresFactory.cs` (power/portals), `ProcessingMachineFactory.cs`, `MinerMeshFactory.cs`, `WaterBoilerFactory.cs`, `RoutingStructuresFactory.cs`, `ManualBloomeryFactory.cs`.
- **Fluid Vessels Rule:** Split solid chassis (base, gauges, pipe nozzles/flanges) onto `MeshBuilderUtil.LoadMetalMaterial()` (or `LoadHeavyMachineMaterial()`) and ONLY the outer tank wall onto `MeshBuilderUtil.LoadFluidShellMaterial()`. Keep inner fluid core `Visible = false` by default!

## 4. Prefab & Attachment Ports
- **`craftory/src/Drivers/Factory/PrefabRegistry.cs`**:
  - Add case in `BuildPrefabInstance(...)`.
  - Add status-light height in `AttachStatusLight(...)` (for machines) and chimney puffs in `AttachChimneySteamPuffs(...)` if applicable.
  - Add `Marker3D` ports in `AttachPortMarkers(...)` using exact names: `Port_BeltIn_0`, `Port_BeltOut_0`, `Port_PipeIn_0`, `Port_PipeOut_0`, `Port_PipeBi_0`, `Port_Pole_0`. Ensure port counts satisfy any recipes assigned to this machine (`IntegrityAuditor` checks this).
  - Remember: `BuildController` auto-registers any `Port_*` marker and auto-places any `PlacedStructure.IsMachine(type)` without extra placement code.

## 5. Animations & Visual State
- **`craftory/src/Drivers/Factory/FactoryVisualManager.cs`** & **`FactoryVisualManager.Machines.cs`**:
  - Cache any animated child nodes in `MachineVisualCache` and add case in `AnimateMachineNode(...)` (`FactoryVisualManager.Machines.cs`).
  - **Strict rule:** Only rotate/bob/glow/show beams when `working == true` (`m.State == MachineState.Working`).

## 6. Build Wheel & Field Guide
- **`craftory/src/UI/Menus/BuildWheelMenu.cs`**:
  - Add `StructureType` to the right category row in `CategoryItems` (`Structures`, `Conveyors`, `Pipes`, `Extractors`, `Processing`, `Power`), `SyncToStructure`, and `GetShortLabel`.
- **`craftory/src/UI/Framework/SvgFlowchartBuilder.cs`**:
  - Add a compact SVG icon case in `AppendMachineThumbnail` and short name in `GetMachineShortName`.

## 7. Verify
```powershell
dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
& e:\coding\UntitledGame\run_suite.ps1 -Mode test -NoLogFile
& e:\coding\UntitledGame\run_suite.ps1 -Mode audit -NoLogFile
```
