# Skill: Add or Modify a Structure / Machine

Follow this exact checklist — no repo-wide grep needed.

## 1. Register Enum & Display Metadata
- **`craftory/src/Simulation/StructureType.cs`**:
  - Add value to `StructureType` enum (keep machines `>= StructureType.ManualBloomery`).
  - Map in `PlacedStructure.ToMachineKind(StructureType)` and `PlacedStructure.GetDisplayName(StructureType)`.
- **`craftory/src/Simulation/ProgressionState.cs`**:
  - Add era mapping in `ProgressionState.GetStructureEra(StructureType)`.

## 2. Simulation Behavior
- **`craftory/src/Simulation/FactoryMachine.cs`**:
  - Add enum value to `MachineKind`.
  - Configure `CraftDurationTicks`, `PowerGenerationMw`, and `PowerDrawMw` in the constructor.
  - Add tick logic in `StepTick()` (respect `IsPowered` for electric machines, `FluidInputItem == ItemId.Steam` for steam machines).
  - If power-related (`PowerPylon` / `LaserRelay` / generator), update `craftory/src/Simulation/PowerNetwork.cs` if needed.

## 3. Procedural Mesh & Fluid Cutaway Rules
- Add builder method in the appropriate factory under `craftory/src/Rendering/Structures/`:
  - `PowerStructuresFactory.cs` (power/portals), `ProcessingMachineFactory.cs`, `MinerMeshFactory.cs`, `WaterBoilerFactory.cs`, `RoutingStructuresFactory.cs`.
- **Fluid Vessels Rule:** Split solid chassis (base, gauges, pipe nozzles/flanges) onto `MeshBuilderUtil.LoadMetalMaterial()` and ONLY the outer tank wall onto `MeshBuilderUtil.LoadFluidShellMaterial()`. Keep inner fluid core `Visible = false` by default!

## 4. Prefab & Attachment Ports
- **`craftory/src/Rendering/PrefabRegistry.cs`**:
  - Add case in `BuildPrefabInstance(...)`.
  - Add `Marker3D` ports in `AttachPortMarkers(...)` using exact names: `Port_BeltIn_0`, `Port_BeltOut_0`, `Port_PipeIn_0`, `Port_PipeOut_0`, `Port_PipeBi_0`, `Port_Pole_0`.
  - Remember: `BuildController` auto-registers any `Port_*` marker and auto-places any `PlacedStructure.IsMachine(type)` without extra placement code.

## 5. Animations & Visual State
- **`craftory/src/Rendering/FactoryVisualManager.cs`**:
  - Add case in `AnimateMachineNode(...)`.
  - **Strict rule:** Only rotate/bob/glow/show beams when `working == true` (`m.State == MachineState.Working`).

## 6. Build Wheel & Field Guide
- **`craftory/src/UI/BuildWheelMenu.cs`**:
  - Add `StructureType` to the right category row in `CategoryItems` (`Structures`, `Conveyors`, `Pipes`, `Extractors`, `Processing`, `Power`), `SyncToStructure`, and `GetShortLabel`.
- **`craftory/src/UI/SvgFlowchartBuilder.cs`**:
  - Add a compact SVG icon case in `AppendMachineThumbnail` and short name in `GetMachineShortName`.

## 7. Verify
```powershell
dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
```
