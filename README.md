# Rescue Smoke

Orange distress smoke for EVA Kerbals in Kerbal Space Program — a true volumetric plume that follows the Kerbal and bends with real weather wind.

![Rescue Smoke](docs/screenshots/01-rain-runway.jpg)

## Features

- Toggle from the EVA part action window; the state persists in the save and restores on load.
- Volumetric raymarched plume: turbulent breakup, vertical streaks, dense source and fading tail.
- Anchored to the Kerbal backpack and follows with smooth, CPU-throttled motion.
- Wind-aware: WindUnifier, NaturalWeather/Keystone, FAR, KerbalWeatherProject, Nature's Fury or VEFX; light default wind otherwise.
- In-game difficulty options: plume height (10–60 m) and max wind lean (0–90°).
- Up to 8 concurrent plumes with automatic quality scaling, day/night lighting.

## Install

1. Install [Module Manager](https://github.com/sarbian/ModuleManager).
2. Copy `GameData/RescueSmoke` into your KSP `GameData` folder.
3. Optional: install [WindUnifier](https://github.com/ThreeMACH/WindUnifier) for a unified wind between weather mods.

## Requirements

- KSP 1.12.x (tested 1.12.5, Unity 2019.4.18f1)
- Module Manager

## Recommended

- WindUnifier (unified wind), NaturalWeather/Keystone, KerbalWeatherProject, FerramAerospaceResearch, Nature's Fury

## Screenshots

| | |
|---|---|
| ![rain](docs/screenshots/01-rain-runway.jpg) | ![chute](docs/screenshots/04-parachute-plume.jpg) |
| ![air](docs/screenshots/02-airborne-plume.jpg) | ![ksc](docs/screenshots/03-ksc-tower-plume.jpg) |

## License

MIT — see [LICENSE](LICENSE).

## Credits

Developed by **ThreeMACH**. Implementation, testing and documentation generated with **DeepSeek V4.1 Flash** (https://github.com/deepseek-ai).

