# Craftory

A low-poly 3D automation game built in **Godot 4 (.NET / C#)**.

## Aesthetic & Design Direction
- **Visual Style:** Low-poly PS2 / Source-era atmosphere (*Voices of the Void* mood and overcast palette) paired with continuous, flat-shaded triangulated terrain (*Astroneer*-style visible facets) and GPU wind-blown `MultiMeshInstance3D` plains grass.
- **Camera & Movement:** Seamless **1st-person** and **3rd-person** POV (scroll wheel or `F5`), auto step-up over foundations, downhill momentum sliding (`C` + `Space` jump boost), double jump, and Souls-style roll dash with i-frames (double-tap `Shift`).
- **Fixed-Tickrate Architecture:** Pure C# simulation (`src/Simulation`) decoupled from rendering. Godot runs `_PhysicsProcess` at a fixed `60 TPS` (`max_physics_steps_per_frame = 8`) for the tick-counted **Player FSM** (locomotion, roll i-frames, damage grace window), while `SimulationWorld` advances factory logic on a deterministic `20 TPS` fixed-timestep accumulator.

## 4 Biomes & 13 Real-World Minerals
| Biome | Primary Minerals | Industrial Role |
| :--- | :--- | :--- |
| **Plains / River Valley** *(Center)* | **Ilmenite** (Titanium), **Silicon** (Quartz), **Coal** | Starter Tier: Sponge titanium, fuel, silica wafers |
| **Alpine Mountains** *(North)* | **Copper**, **Sphalerite** (Zinc), **Galena** (Lead), **Molybdenite** | Early-to-Mid Tier: Brass valves, copper wiring, early lead solder, high-temp lube |
| **Salt Flats / Coastal Basin** *(South-East)* | **Halite** (Rock Salt), **Lithium** (Brine), **Trona** (Soda Ash) | Mid-to-Late Tier: Chlorine refining (Kroll process), fiberglass PCBs, battery brine |
| **Volcanic / Pegmatite Crags** *(South-West)* | **Cobalt**, **Cassiterite** (Tin), **Tantalite** (Tantalum) | Late-Game Tier: Lead-free RoHS solder, SMD capacitors, superalloys |

## Project Layout
```text
craftory/
├── assets/audio/footsteps/   # Pre-baked lo-fi biome footstep & double-jump WAV clips
├── scenes/                   # Main.tscn
├── shaders/                  # lowpoly_world, metal_structure, conveyor_belt, plains_grass
└── src/
    ├── Audio/                # Biome-aware footstep playback
    ├── Interaction/          # PlayerController, BuildController, KeybindConfig
    ├── Rendering/            # Chunked terrain, mineral disks, grass MultiMesh, structures, beacons
    ├── Simulation/           # Pure C# WorldGrid, MineralDeposit, PlayerFsm, SimulationWorld
    └── UI/                   # PauseMenu (rebindable Controls), DebugOverlay, HUD, Wheel, Scanner, Inventory
tools/
└── generate_footsteps.py     # Offline DSP generator (Pink/White -> ADSR -> Bitcrush -> LPF -> HPF)
```

## Roadmap
- [x] **Step 1 — World & Biomes:** Fixed-seed `160×160` 4-biome terrain with live `[Tool]` editor preview, `MultiMeshInstance3D` wind-blown plains grass, and pre-baked lo-fi biome footsteps.
- [x] **Step 2 — Movement, UI & Minerals:** 1st/3rd POV, slide/jump/double-jump/roll, `V` Mineral Scanner with PS2 green arrow beacons, `Tab` Inventory with live 3D character preview, `F3` Debug Overlay, `Esc` Pause Menu with rebindable Controls, and 13 infinite ground-crack mineral nodes (`Chisel` mining).
- [x] **Step 3 — Building System (`Mallet`):** Radial `Q` Build Wheel (`Floor`, `Belt`, `Wall`, `Roof`, `Stairs`), strict edge snapping, `R` Build Modes (`Single`, `Horizontal`, `Vertical`, `Grid`, `AutoConnect` for belts), `Ctrl` alignment guides, `Alt` gridless, animated player-carrying corner belts with auto posts + red reverse lever, and `X` Dismantle Mode (`Ctrl` multi-select, `G` filter, 2s hold progress bar).
- [x] **Step 4 — Fixed-Tickrate Core & Player FSM:** `60 TPS` tick-counted `PlayerFsm` (damage + roll i-frames) and `20 TPS` headless `SimulationWorld` runner.
- [ ] **Step 5 — Logistics & Machines:** Belt item ring buffers with backwards backpressure, `MultiMeshInstance3D` item rendering, and Steam-era manual extractors/boilers evolving into automated electrical machines.

## Default Controls *(Rebindable via `Esc` → Controls)*
- `WASD` — Move | `Shift` — Sprint | `Shift ×2` — Roll (i-frames) | `Space` — Jump / Double Jump | `C` — Crouch / Slide
- `Scroll Wheel` / `F5` — Switch 1st / 3rd POV
- `1`–`6` — Hotbar (`1`: Chisel, `2`: Mallet)
- `Q` — Build Wheel (with Mallet) | `R` — Build Mode | `E` — Rotate | `Ctrl` — Alignment Snap / Multi-Select | `Alt` — Gridless | `X` — Dismantle Mode (`G` type filter, hold `LMB` 2s)
- `V` — Mineral Scanner | `Tab` — Inventory & 3D Character | `F3` — Debug Overlay | `N` — Noclip | `Esc` — Pause & Config
