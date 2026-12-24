<details name="readme-language" open>
<summary><strong>🇨🇳 中文</strong></summary>

# Rescue Smoke v5.0.0 — 真体积 EVA 求救烟雾与海事双闪求救信标

![Rescue Smoke v5.0.0](docs/images/cover.png)

> **别让迫降或落水的小绿人在海浪中失去踪影。**
> 为 **Kerbal Space Program 1.12.x** 的 EVA 搜救行动打造的真体积国际信号橙求救烟雾与海事双闪求救信标。

**下载：** [GitHub Releases](https://github.com/ThreeMACH/RescueSmoke/releases/latest) · [SpaceDock](https://spacedock.info/mod/4789/Rescue%20Smoke)

---

### 概览

无论小绿人是刚刚溅落在风暴中的海面、弹射降落在山地，还是在 Laythe 等待救援，**Rescue Smoke v5.0.0** 都能把每一位 EVA 小绿人变成清晰醒目的求救信标。

模组采用自研半分辨率 3D 噪声光线步进与考虑深度的双边上采样，渲染从 **0.1 m 直至 5 km** 都清晰可见、会随风翻滚变化的真体积烟柱；以极低开销（**CPU 约 0.1 ms**、1440p/1600p **120+ FPS**）让远程空中与海上搜救真正可玩。

### 核心特性

- **远程真体积求救烟雾**
  - 从烟雾罐喷口到远处地平线全程连续真体积渲染，采用高饱和度国际求救信号橙；喷射阶段与随风扩散阶段呈现两段式翻涌烟团。
  - **原版风格浓烟地面投影：** 高浓度烟柱会在跑道、地形和载具表面投下柔和冷色日光阴影，与 KSP 原生光照自然融合（内置头盔透明面罩防穿透，可在游戏内开关）。
  - 完整支持 **D3D11（4x MSAA + HDR）** 与 **OpenGL**。

- **战术 EVA 求生装备**
  - **背包脊柱安装式烟雾罐：** 紧贴 EVA 背包并随行走、游泳动作平滑跟随；贴近头盔的绕流避免穿模，打开 EVA 降落伞时自动向后仰倒顺尾流拉烟。
  - **点火火星与海事求救频闪灯：** 程序化点火瞬间火星与持续喷口火星（水下或真空自动熄灭），并集成高可视度海事双闪求救灯。

- **落水自动点燃与遇难遗留信标**
  - **落水自动激活：** 溅落海面时自动点燃求救烟雾——随波起伏时无需慌忙右键操作。
  - **遇难遗留信标：** 开烟期间若小绿人不幸遇难，烟雾罐会脱离并落在陆地或随海浪漂浮，持续燃烧 **120 秒**标示遇难地点，然后自动燃尽。

- **真实风场、海洋与跨星球物理**
  - **水下两相烟柱：** 浸没的烟雾罐会先释放上升气泡烟柱，破水后喷发为随风飘散的求救浓烟。
  - **动态大气与真空回退：** 完全由实时当地大气密度与重力驱动，适配所有原版及 Mod 星球；真空中自动切换为**仅闪光灯模式**。
  - **无缝 Mod 兼容：** 开箱即兼容 `WindUnifier`、`Keystone (NaturalWeather)`、`FAR`、`KerbalWeatherProject`、`OceanWaves`、`Scatterer` 及原版海洋。

- **游戏内中英双语设置与性能预设**
  - 打开 **设置 → 难度选项 → 求救烟雾**，即可一键切换 **1 极速 / 2 均衡 / 3 高画质 / 4 极致** 四档预设，并可实时调整浓度、粗细、持续时间、风力影响、地面投影、渲染分辨率与光线步进采样数。

### 实机截图

以下为文章展示用 WebP；点击图片可查看 2560×1600 原始 PNG（位于 `docs/screenshots/originals/`）。

#### 16 米/秒侧风下的远程真体积烟柱

[![16 米/秒侧风下的远程真体积烟柱](docs/screenshots/01-wind-16ms.webp)](docs/screenshots/originals/01-wind-16ms.png)

#### 背包烟雾罐与海事求救频闪灯

[![背包烟雾罐与海事求救频闪灯](docs/screenshots/02-launcher-and-strobe.webp)](docs/screenshots/originals/02-launcher-and-strobe.png)

#### 落水后的水下气泡烟柱（Nature's Fury 海洋）

[![落水后的水下气泡烟柱（Nature's Fury 海洋）](docs/screenshots/03-natures-fury-underwater-bubbles.webp)](docs/screenshots/originals/03-natures-fury-underwater-bubbles.png)

#### 破水喷发与随风飘散（Nature's Fury 海洋）

*水下烟雾先以气泡形式上升，破水后喷发为随风飘散的求救烟柱。*

[![破水喷发与随风飘散（Nature's Fury 海洋）](docs/screenshots/04-natures-fury-surface-then-wind.webp)](docs/screenshots/originals/04-natures-fury-surface-then-wind.png)

#### Scatterer 海面表现（1）

[![Scatterer 海面表现（1）](docs/screenshots/05-scatterer-ocean-1.webp)](docs/screenshots/originals/05-scatterer-ocean-1.png)

#### Scatterer 海面表现（2）

[![Scatterer 海面表现（2）](docs/screenshots/06-scatterer-ocean-2.webp)](docs/screenshots/originals/06-scatterer-ocean-2.png)

### 安装与使用

- **KSP 版本：** 1.12.x（实测 1.12.5）
- **必需依赖：** `ModuleManager`
- **安装：** 将 `RescueSmoke-v5.0.0.zip` 内的 `GameData/RescueSmoke` 解压到 KSP 根目录的 `GameData/`。
- **使用：** 让小绿人出舱（EVA），右键点击小绿人并选择 **开启求救烟雾**（落水即可自动激活）。

### 校验信息

- **文件：** `RescueSmoke-v5.0.0.zip`（`1,069,173` 字节）
- **SHA256：** `13FCC4E35144444956B4F5A2E1250FB20931913620C5145A8C100F2AA84BF5A7`

### 许可证与源码

- **许可证：** MIT — 完整 MIT 许可全文随包附于 `GameData/RescueSmoke/LICENSE`，仓库中的 [LICENSE](LICENSE) 也可查看。
- **源码：** [ThreeMACH/RescueSmoke](https://github.com/ThreeMACH/RescueSmoke)
- **下载：** [GitHub Releases](https://github.com/ThreeMACH/RescueSmoke/releases) · [SpaceDock](https://spacedock.info/mod/4789/Rescue%20Smoke)

### 从源码构建

- `RescueSmoke.csproj` 目标框架为 `.NET Framework 4.7.2`（`net472`），编译时引用 KSP 1.12.x 的 `Assembly-CSharp.dll` 及 UnityEngine 程序集。
- 示例：`dotnet build RescueSmoke.csproj -c Release -p:KspDir="<你的 KSP 根目录>"`。
- `ShaderSource/` 为 V5 着色器源码；随包发布的 D3D11 / OpenGL AssetBundle 使用 Unity 2019.4.18f1 构建。`Tools/GenerateV5Textures.py` 用于生成运行时噪声贴图。

### 致谢

由 **ThreeMACH** 开发；实现、测试与文档由 **DeepSeek V4.1 Flash** 与 **Gemini Neon** 协助完成。

</details>

<details name="readme-language">
<summary><strong>🇬🇧 English</strong></summary>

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

</details>
