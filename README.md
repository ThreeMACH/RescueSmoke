**Language / 语言:** [English](README.md) · [中文](README.zh-CN.md)

# Rescue Smoke v5.0.0 — True 3D Volumetric EVA Distress Smoke & Maritime Strobe Beacon

![Rescue Smoke v5.0.0](docs/images/cover.png)

> **Never lose a stranded Kerbal in the waves again.**
> True 3D volumetric international-orange distress smoke and a maritime double-flash rescue strobe for EVA Search & Rescue in **Kerbal Space Program 1.12.x**.

**Downloads:** [GitHub Releases](https://github.com/ThreeMACH/RescueSmoke/releases/latest) · [SpaceDock](https://spacedock.info/mod/4789/Rescue%20Smoke)

---

### Overview

Whether your crew just splashed down in a stormy ocean, bailed out over mountain terrain, or is awaiting pickup on Laythe, **Rescue Smoke v5.0.0** turns every EVA Kerbal into an unmistakable visual beacon.

Driven by a custom half-resolution 3D-noise raymarcher with depth-aware bilateral upsampling, it renders billowing, wind-reactive volumetric plumes visible from **0.1 m out to 5 km**—making long-range aerial and naval Search & Rescue actually playable at ultra-low cost (**~0.1 ms CPU**, **120+ FPS** at 1440p/1600p).

### Key Features

- **Long-Range 3D Volumetric Distress Smoke**
  - Continuous volumetric rendering from canister nozzle to distant horizon in high-chroma international distress orange, with dual-phase jet-to-wind billowing.
  - **Stock-Matched Ground Shadows:** Dense plumes cast soft, cool-tinted sunlight shadows onto runways, terrain, and vessels that blend seamlessly with KSP's native lighting (with helmet cutout protection and an in-game toggle).
  - Full **D3D11 (4x MSAA + HDR)** and **OpenGL** support.

- **Tactical EVA Survival Gear**
  - **Spine-Mounted Backpack Canister:** Sits cleanly on the EVA pack with smooth animation tracking, close-fit flow avoidance around the helmet, and automatic backward pitch when an EVA chute deploys.
  - **Pyrotechnic Sparks & Maritime Strobe:** Procedural ignition and sustained nozzle sparks (auto-extinguished underwater or in vacuum), paired with a high-visibility double-flash distress strobe.

- **Splashdown Auto-Ignition & Memorial Beacon**
  - **Water-Activated:** Automatically ignites upon ocean splashdown—no frantic right-clicking required while bobbing in the surf.
  - **Dropped Memorial Beacon:** If an active Kerbal is lost, the canister detaches, comes to rest on terrain or floats on ocean waves, and burns for **120 seconds** to mark the site before cleanly expiring.

- **Realistic Wind, Ocean & Cross-Planet Physics**
  - **Two-Phase Underwater Plume:** Submerged canisters release rising bubble plumes that erupt into wind-driven smoke upon breaking the surface.
  - **Dynamic Atmosphere & Vacuum Fallback:** Driven purely by local atmospheric density and gravity, working across all stock and modded planets. Automatically switches to **Strobe-Only Mode** in vacuum.
  - **Seamless Mod Integration:** Works out of the box with `WindUnifier`, `Keystone (NaturalWeather)`, `FAR`, `KerbalWeatherProject`, `OceanWaves`, `Scatterer`, and stock oceans.

- **In-Game Settings (EN / ZH) & Performance Presets**
  - Open **Settings → Difficulty Options → Rescue Smoke** for instant **1: Fast / 2: Balanced / 3: High / 4: Ultra** presets, plus live sliders for density, thickness, lifetime, wind scale, ground shadows, render scale, and raymarch steps.

### Screenshots

WebP display copies are shown below; click an image for its original 2560×1600 PNG under `docs/screenshots/originals/`.

#### Long-Range Volumetric Plume in 16 m/s Crosswind

[![Long-Range Volumetric Plume in 16 m/s Crosswind](docs/screenshots/01-wind-16ms.webp)](docs/screenshots/originals/01-wind-16ms.png)

#### Backpack Smoke Canister & Maritime Distress Strobe

[![Backpack Smoke Canister & Maritime Distress Strobe](docs/screenshots/02-launcher-and-strobe.webp)](docs/screenshots/originals/02-launcher-and-strobe.png)

#### Underwater Bubble Plume on Splashdown (Nature's Fury Ocean)

[![Underwater Bubble Plume on Splashdown (Nature's Fury Ocean)](docs/screenshots/03-natures-fury-underwater-bubbles.webp)](docs/screenshots/originals/03-natures-fury-underwater-bubbles.png)

#### Surface Eruption & Wind Drift (Nature's Fury Ocean)

*Submerged smoke rises as bubbles before erupting into a wind-driven distress plume upon breaking the surface.*

[![Surface Eruption & Wind Drift (Nature's Fury Ocean)](docs/screenshots/04-natures-fury-surface-then-wind.webp)](docs/screenshots/originals/04-natures-fury-surface-then-wind.png)

#### Scatterer Ocean Showcase (1)

[![Scatterer Ocean Showcase (1)](docs/screenshots/05-scatterer-ocean-1.webp)](docs/screenshots/originals/05-scatterer-ocean-1.png)

#### Scatterer Ocean Showcase (2)

[![Scatterer Ocean Showcase (2)](docs/screenshots/06-scatterer-ocean-2.webp)](docs/screenshots/originals/06-scatterer-ocean-2.png)

### Installation & Usage

- **KSP Version:** 1.12.x (tested on 1.12.5)
- **Required Dependency:** `ModuleManager`
- **Install:** Extract `GameData/RescueSmoke` from `RescueSmoke-v5.0.0.zip` into your KSP `GameData/` folder.
- **Usage:** Go EVA, right-click the Kerbal, and select **Enable Rescue Smoke** (or simply splash down for automatic activation).

### Checksum

- **File:** `RescueSmoke-v5.0.0.zip` (`1,069,173` bytes)
- **SHA256:** `13FCC4E35144444956B4F5A2E1250FB20931913620C5145A8C100F2AA84BF5A7`

### License & Source

- **License:** MIT — full license text included at `GameData/RescueSmoke/LICENSE` and in the [repository](https://github.com/ThreeMACH/RescueSmoke/blob/main/LICENSE).
- **Source Code:** [ThreeMACH/RescueSmoke](https://github.com/ThreeMACH/RescueSmoke)
- **Downloads:** [GitHub Releases](https://github.com/ThreeMACH/RescueSmoke/releases) · [SpaceDock](https://spacedock.info/mod/4789/Rescue%20Smoke)

### Building from Source

- `RescueSmoke.csproj` targets `.NET Framework 4.7.2` (`net472`) and references KSP 1.12.x `Assembly-CSharp.dll` plus UnityEngine assemblies.
- Example: `dotnet build RescueSmoke.csproj -c Release -p:KspDir="<your KSP root>"`.
- `ShaderSource/` contains the V5 shader sources; the shipped D3D11 / OpenGL AssetBundles were built with Unity 2019.4.18f1. `Tools/GenerateV5Textures.py` generates the runtime noise textures.

### Credits

Developed by **ThreeMACH**. Implementation, testing, and documentation assisted by **DeepSeek V4.1 Flash** and **Gemini Neon**.
