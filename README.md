# Infinite Procedural Open World & Day/Night System

[![Unity](https://img.shields.io/badge/Unity-URP_Terrain-black.svg?style=flat&logo=unity)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-FBM_Streaming-blue.svg)](https://docs.microsoft.com/dotnet/csharp/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

A **seamless infinite open-world terrain streaming framework** for Unity (C# / URP) featuring **multi-octave FBM noise**, **zero-leak `TerrainData` recycling**, **procedural height/slope splatmap texturing**, **deterministic pooled prop spawning**, and a **continuous 24-hour Day & Night lighting cycle** (`SunlightSimulation`).

| 24-Hour Day & Night Cycle (`SunlightSimulation`) | Infinite Chunk Streaming Flyover (`TerrainGenerator`) |
| :---: | :---: |
| ![Day Night Timelapse](Docs/Images/day-night-timelapse.gif) | ![Chunk Streaming](Docs/Images/chunk-streaming.gif) |

| Daytime (Noon) | Golden Hour (Sunset) | Moonlit Night |
| :---: | :---: | :---: |
| ![Day](Docs/Images/world-day.png) | ![Sunset](Docs/Images/world-sunset.png) | ![Night](Docs/Images/world-night.png) |

---

## Key Features

### 1. Seamless Infinite Terrain Streaming (`TerrainGenerator` & `HeightGenerator`)
- **Configurable Streaming Grid**: Streams a `(2 * gridRadius + 1) x (2 * gridRadius + 1)` window around the player (e.g., 3x3 or 5x5 chunks), handling diagonal crossings and teleports smoothly.
- **Zero-Leak Chunk Recycling**: Each `ChunkManager` reuses a single `TerrainData` instance and height/alphamap buffers in-place—zero runtime GC spikes or memory leaks.
- **Seamless Borders & All-Quadrant Noise**: Inclusive border height sampling + `Terrain.SetNeighbors` stitching + positive seed offsetting eliminate chunk seams and negative-coordinate Perlin mirroring.
- **Procedural Splatmaps (`TerrainTextureFactory`)**: Automatically paints **Dirt, Grass, Exposed Rock, and Warm Sand** layers driven by elevation, slope angle, and tileable procedural albedo/normal maps.
- **Live ScriptableObject Config (`InfiniteTerrainConfig`)**: Edit noise octaves, persistence, lacunarity, height curves, and slope thresholds live in Edit Mode or Play Mode.

### 2. Deterministic Pooled Prop Spawning (`ObjectsManager` & `ObjectInfo`)
- **Reproducible World Seed**: Uses a deterministic hash `(chunkX, chunkZ, worldSeed, propType)` so revisiting any chunk restores its exact trees, rocks, and grass.
- **Analytical Placement & Pooling**: Places props via analytical height/normal sampling with slope limits, spawn-area clearance, and `SetActive` object pooling (no raycast misses or runtime `Instantiate` hitches).

![Objects Info](https://github.com/pilubaxis/ProceduralWorld/assets/98563755/d6fd21ab-7c55-40b0-be9a-d611e1b1b7ab)

### 3. Continuous 24-Hour Day & Night Cycle (`SunlightSimulation`)
- **360° Sun & Moon Orbit**: Smooth directional sun and opposite moon light transitions with zero discontinuities at midnight (`00:00 / 24:00`).
- **Dynamic Atmosphere**: Smoothly blends Golden Hour sun colors, 3-stage trilight ambient lighting (Day / Twilight / Night), exponential fog color, and runtime procedural skybox exposure.
- **Edit Mode & Play Mode Preview**: Runs via `[ExecuteAlways]` so scrubbing `timeOfDay` in the Inspector updates lighting live.

---

## Architecture Overview

```mermaid
flowchart TD
    CFG[InfiniteTerrainConfig<br/>ScriptableObject] --> TG[TerrainGenerator<br/>Chunk Window & SetNeighbors]
    TG --> CM[ChunkManager<br/>Pooled Terrain Tile]
    CM --> HG[HeightGenerator<br/>Multi-Octave FBM & Splatmaps]
    TTF[TerrainTextureFactory<br/>Procedural Albedo/Normals] --> HG
    TG --> OM[ObjectsManager<br/>Deterministic Object Pool]
    OI[ObjectInfo<br/>Prop Rules SO] --> OM
    SUN[SunlightSimulation<br/>24h Sun/Moon + Ambient + Fog] --> HUD[WorldExplorationHUD<br/>Chunk & Time Controls]
    TG --> HUD
```

---

## Quick Start & Controls

1. Open the `ProceduralWorld/` folder in **Unity** (URP).
2. Open [`ProceduralWorld/Assets/Scenes/SampleScene.unity`](ProceduralWorld/Assets/Scenes/SampleScene.unity) (or run **Tools > Procedural World > Upgrade & Validate SampleScene**).
3. Press **Play** and explore:
   - **`W A S D` + `Shift` + `Space`** — Walk, sprint, and jump across infinite chunks.
   - **`Q` / `E`** (or **`[` / `]`**) — Scrub time of day backward / forward.
   - **`T`** — Pause / resume the 24-hour day/night cycle.
   - **`R`** — Regenerate the world with a new random seed.
   - **`Esc`** — Unlock / lock mouse cursor.

---

## Third-Party Free Assets Referenced
- [Polygon Trees](https://assetstore.unity.com/packages/3d/vegetation/trees/polygon-trees-224068) (Free Unity Asset Store pack)
- [Customizable Skybox](https://assetstore.unity.com/packages/2d/textures-materials/sky/customizable-skybox-174576) (Free Unity Asset Store pack)

---

## License
Released under the [MIT License](LICENSE).
