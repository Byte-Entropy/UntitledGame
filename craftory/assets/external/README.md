# External Commercial-Safe Asset Drop-In Guide

Craftory automatically checks these folders at startup and seamlessly upgrades from its built-in procedural fallbacks when files are present. All three packs below are verified commercial/Steam-safe (royalty-free / CC0).

## 1. Low-Poly Animated Animals (`animals/`)
- **Pack:** Quaternius — *Ultimate Animated Animal Pack* (CC0 1.0 Public Domain)
- **Drop-in paths:**
  - `res://assets/external/animals/dog.glb` (Companion Dog)
  - `res://assets/external/animals/deer.glb` (Plains passive wildlife)
  - `res://assets/external/animals/fox.glb` (Plains passive wildlife)
  - `res://assets/external/animals/wolf.glb` (Mountains / Volcanic territorial predator)

## 2. Sound Effects (`audio/`)
- **Pack:** Ovani Sound — *Sound FX Starter Pack Vol. 1* (Royalty-Free Commercial; raw `.wav`/`.ogg` files are `.gitignore`d so they are only embedded inside exported `.pck` builds)
- **Drop-in paths:**
  - `res://assets/external/audio/place_clank.wav`
  - `res://assets/external/audio/pipe_flush.wav`
  - `res://assets/external/audio/ui_click.wav`
  - `res://assets/external/audio/steam_boost.wav`
  - `res://assets/external/audio/dog_bark.wav`
  - `res://assets/external/audio/wind_loop.wav`

## 3. Stylized Water Shader (`water/`)
- **Pack:** EmacE Art — *Stylized Water Shader* (EmacEArt Commercial-Free License)
- **Drop-in path:**
  - `res://assets/external/water/stylized_water.gdshader`
