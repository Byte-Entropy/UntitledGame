# Skill: Add an Item, Fluid, Consumable, or Chemical Reaction

## 1. Add Item, Fluid, or Consumable (`craftory/src/Domain/Catalogs/ItemCatalog.cs`)
- Add entry to `ItemId` enum:
  - Raw ores: `1..19` (if adding a mineable ore, also map it in `OreType` and `ItemCatalog.FromOre` / `ToOre`).
  - Processed solids/PCBs/powders: `20..39`
  - **Fluids / Gases:** `40..49` — `ItemCatalog.IsFluid(ItemId)` and the fluid arm of `GetMeshKind(ItemId)` use explicit `is` / `IsFluid` checks (not a blind `>= 40` range), so every new fluid/gas **must** be added explicitly to `IsFluid(ItemId)` (and to `FactoryMachine.AcceptsFluidInput(ItemId)` for any machine that consumes it).
  - **Consumables (edible solids):** `50+` — add a positive heal value in `ItemCatalog.GetHealAmount(ItemId)` (`IsConsumable(ItemId)` derives from it).
  - **Pure C# Domain Rule:** Keep everything under `craftory/src/Domain/` completely free of `using Godot;` so simulation code stays testable by `Craftory.Suite`.
- Update in `ItemCatalog`:
  - `GetMeshKind(ItemId)` → picks one of the 5 `MultiMeshInstance3D` silhouettes (`RawOreChunk`, `Ingot`, `Powder`, `PlatePcb`, `Canister`).
  - `GetColorRgb(ItemId)` → tints both 3D belt items AND SVG Field Guide badges automatically.
  - `GetDisplayName(ItemId)` → UI, tooltips, and SVG label.
  - `GetSmeltOutput(ItemId)` (if it smelts directly in single-input fallback smelting).

## 2. Add Reaction (`craftory/src/Domain/Catalogs/RecipeCatalog.cs`)
- Append a `new RecipeDef(id, title, era, machine, inputs[], outputs[], durationTicks, powerMw)` to `RecipeCatalog.All`.
  - `powerMw > 0` = power draw (`-X MW` violet badge).
  - `powerMw < 0` = power generation (`+X MW` green badge).
  - `durationTicks` must be `> 0`.
- **Fluid Input Whitelist:** If a recipe uses a new fluid input (or feeds an existing fluid into a machine that doesn't yet accept it), also whitelist that fluid in `FactoryMachine.AcceptsFluidInput(ItemId)` (`craftory/src/Domain/Factory/FactoryMachine.cs`), otherwise `SupplyFluid()` will reject it.
- **Port Parity Requirement:** `Craftory.Suite` (`IntegrityAuditor`) verifies that the target machine's `AttachPortMarkers` entry in `craftory/src/Drivers/Factory/PrefabRegistry.cs` has:
  - at least as many `Port_BeltIn_*` markers as the recipe's distinct solid inputs, and
  - at least 1 `Port_PipeIn_*` marker if any input is a fluid (`ItemCatalog.IsFluid(item)`).
  - **Manual Output Check:** `IntegrityAuditor` only enforces input ports — manually confirm the machine also exposes `Port_BeltOut_*` for solid/slag outputs (e.g. `Port_BeltOut_1` for `Slag` byproducts) and `Port_PipeOut_*` for fluid outputs.
- **Zero extra UI work required:** `craftory/src/UI/Menus/EncyclopediaMenu.cs` + `craftory/src/UI/Framework/SvgFlowchartBuilder.cs` automatically render a crisp SVG flowchart for every `RecipeDef` in `RecipeCatalog.All` under its Era tab, drawing **amber conveyor arrows** for solids (`!IsFluid`) and **cyan pipe arrows** for fluids (`IsFluid`).

## 3. Verify
```powershell
dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
& e:\coding\UntitledGame\run_suite.ps1 -Mode test -NoLogFile
& e:\coding\UntitledGame\run_suite.ps1 -Mode audit -NoLogFile
```
