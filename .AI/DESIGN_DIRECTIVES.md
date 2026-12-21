# Craftory — UI & Visual Design Directives

Craftory uses a single, cohesive **Late-90s / Cold War Industrial Hardware** UI chassis across the entire game (never per-era UI themes). All new or modified UI MUST use `craftory/src/UI/IndustrialTheme.cs`.

## 1. Geometry & Surface Materiality (Strict)
- **Zero Rounded Corners:** `corner_radius = 0` everywhere. Use **45° chamfered / cut-corner polygons** via `CutCornerPanel` (`Chamfer = 6..12px`).
- **No Drop Shadows, Blur Glows, or Neon:** Depth comes strictly from:
  - **1–2px hard bevel highlights** (top/left lighter `#2b3236`, bottom/right darker `#0d1012`).
  - **Corner brass rivets** (`ShowRivets = true` on outer plates).
  - **Subtle brushed-metal horizontal lines** (`ShowBrushedLines = true` on outer plates).
  - **Recessed dark instrument wells** (`IsRecessed = true`, `#121618`) separated by thin brass divider rules (`IndustrialTheme.CreateBrassRule()`).

## 2. Color Palette (`IndustrialTheme`)
- **Gunmetal:** `#1e2326` (base plate), `#2b3236` (raised/bevel), `#121618` (recessed well), `#0d1012` (hard shadow edge).
- **Brass / Ochre Accent:** `#c89b3c` (primary border, active highlights, rivets, keycaps), `#8c6820` (aged brass trim & rules).
- **Steel Text:** `#d4d8d4` (primary), `#7f8a8c` (muted/secondary).
- **Desaturated Industrial Signals:**
  - Fluids / Steam / Pipes: `#4da3a8` (`SignalFluid`)
  - Solids / Conveyors / Heat: `#c9743a` (`SignalSolid`)
  - Running / OK / Spawn: `#66a870` (`SignalOk`)
  - Starved / Unpowered / Blocked: `#b84a46` (`SignalWarn`)

## 3. Typography & Readouts
- **Headers / Titles / Tabs / Status Tags:** Condensed uppercase industrial sans (`IndustrialTheme.HeaderFont` via `CreateHeaderLabel`).
- **Live 20 TPS Telemetry (Numbers, %, Flow, Distances, Coords):** Tabular monospace (`IndustrialTheme.MonoFont` via `CreateMonoLabel`) so digits never jitter.
- **No Raw Text-Bar Fallbacks:** Prefer 2-tone SVG icon chips (`IndustrialTheme.GetSvgIcon`), segmented `AnalogBarGauge`s, stamped `KeycapBadge`s (`CreateKeycap`), and recessed telemetry wells over plain prose lines.
- **Zero Duplicate `%` Labels:** Never stack Godot's built-in `ProgressBar` percentage over a caption; always use `AnalogBarGauge` with a single right-aligned mono readout.
