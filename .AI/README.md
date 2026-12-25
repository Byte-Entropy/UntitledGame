# Craftory `.AI` Workspace Guide

Read these files before searching the codebase so edits stay fast, accurate, and low-token:

1. **`DIRECTIVES.md`** — Non-negotiable coding style, build verification, Godot 4.8 / .NET 10.0 rules, and SOAR-style architecture invariants.
2. **`DESIGN_DIRECTIVES.md`** — Strict Late-90s / Cold War Industrial Hardware UI palette, chamfered plate rules (`corner_radius = 0`), typography, and `IndustrialTheme` primitives.
3. **`PROJECT_MAP.md`** — File-by-file map of the SOAR-style `craftory/src/` layout, `shaders/`, `scenes/Main.tscn`, global shader uniforms, and `Port_<Type>_<n>` conventions.
4. **`skills/`** — Focused, step-by-step modification checklists:
   - `skills/add-structure-or-machine.md` — Adding or modifying machines, power structures, routing blocks, and prefabs.
   - `skills/add-item-or-recipe.md` — Adding ores, processed items, fluids, chemical reactions, and SVG Field Guide entries.
   - `skills/shader-and-mesh-rules.md` — Triangle winding rules, `fluid_shell` vs `metal_structure`, fog/cull distances, and pixelated mode.
   - `skills/world-and-player.md` — Infinite async terrain chunks, radial Voronoi biomes, player movement/FSM, and traversal upgrades.

> For a single compact static reference suitable for an external coding Gem, use **`docs/CRAFTORY_GEM_CONTEXT.md`**. For visual Mermaid diagrams and end-to-end traces, see **`docs/ARCHITECTURE.md`**.
