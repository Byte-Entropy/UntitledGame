# Skill: Add an Item, Fluid, or Chemical Reaction

## 1. Add Item or Fluid (`craftory/src/Simulation/ItemCatalog.cs`)
- Add entry to `ItemId` enum:
  - Raw ores: `1..19`
  - Processed solids/PCBs/powders: `20..39`
  - **Fluids / Gases:** `>= 40` (automatically detected by `ItemCatalog.IsFluid(item)`!).
- Update:
  - `GetMeshKind(ItemId)` → picks one of the 5 `MultiMeshInstance3D` silhouettes (`RawOreChunk`, `Ingot`, `Powder`, `PlatePcb`, `Canister`).
  - `GetColorRgb(ItemId)` → tints both 3D belt items AND SVG Field Guide badges automatically!
  - `GetDisplayName(ItemId)` → UI and SVG label.
  - `GetSmeltOutput(ItemId)` (if it smelts directly in `ManualBloomery` / `Smelter`).

## 2. Add Reaction (`craftory/src/Simulation/RecipeCatalog.cs`)
- Append a `new RecipeDef(id, title, era, machine, inputs[], outputs[], durationTicks, powerMw)` to `RecipeCatalog.All`.
  - `powerMw > 0` = power draw (`-X MW` violet badge).
  - `powerMw < 0` = power generation (`+X MW` green badge).
- **Zero extra UI work required:** `EncyclopediaMenu.cs` + `SvgFlowchartBuilder.cs` automatically render a crisp SVG flowchart for every `RecipeDef` in `RecipeCatalog.All` under its Era tab, drawing **amber conveyor arrows** for solids (`!IsFluid`) and **cyan pipe arrows** for fluids (`IsFluid`)!

## 3. Verify
```powershell
dotnet build e:\coding\UntitledGame\craftory\Craftory.csproj --nologo
```
