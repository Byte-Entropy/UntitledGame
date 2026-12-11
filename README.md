# Craftory

A low-poly 3D automation game built in **Godot 4 (.NET / C#)**.

## Aesthetic & Design Direction
- **Visual Style:** Low-poly PS2 / Source-era atmosphere (*Voices of the Void* mood and overcast palette) paired with flatter, continuous, flat-shaded triangulated terrain (*Astroneer*-style visible facets, no caves for now).
- **Camera:** Seamless **1st-person** and **3rd-person** POV (`V` to toggle).
- **Architecture:** Headless pure C# simulation (`src/Simulation`) decoupled from Godot 3D rendering (`src/Rendering`), interaction (`src/Interaction`), and audio (`src/Audio`).

## Project Layout
```text
craftory/
├── assets/audio/footsteps/   # Pre-baked lo-fi biome footstep WAV clips
├── scenes/                   # Main.tscn and playable scenes
├── shaders/                  # Shared low-poly world shader
└── src/
    ├── Audio/                # Biome-aware footstep playback
    ├── Interaction/          # 1st/3rd-person player controller & tools
    ├── Rendering/            # Chunked terrain meshes, palettes, procedural models
    └── Simulation/           # Pure C# world grid, tick loop, logistics, FSMs
tools/
└── generate_footsteps.py     # Offline DSP generator for lo-fi footstep WAVs
```

## Roadmap
- [x] **Step 1 — Foundation & World Terrain:** Pure C# continuous `WorldGrid` heightfield, fixed-seed chunked flat-shaded terrain with live `[Tool]` editor preview, PS2/VotV world shader, 1st/3rd-person low-poly pill controller with fall respawn, and pre-baked lo-fi biome footsteps.
- [ ] **Step 2 — Placement & Interaction:** Look-raycast build cursor, grid/foundation snapping, and placing/removing test structures.
- [ ] **Step 3 — Resource Nodes:** Satisfactory-style ground rock/crack ore deposits (silver iron, rusted-green copper, dark coal).
- [ ] **Step 4 — Deterministic Tick Scheduler:** Fixed `20 TPS` headless `SimulationWorld` (`Extractors -> Machines -> Logistics`).
- [ ] **Step 5 — Logistics System:** Data-driven belts with backwards backpressure and `MultiMeshInstance3D` item rendering.
- [ ] **Step 6 — Machine FSM & Procedural Kitbashing:** `Idle` / `Working` / `Blocked` / `Starved` states and code-generated low-poly machines (miner, smelter, belt).

## Controls
- `WASD` — Move | `Shift` — Sprint | `Space` — Jump
- `Mouse` — Look (`Esc` to release cursor, `Left-Click` to recapture)
- `V` — Toggle 1st-person / 3rd-person POV
- `Scroll Wheel` — Adjust 3rd-person follow distance
