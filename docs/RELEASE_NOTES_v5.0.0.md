# Rescue Smoke v5.0.0 发布文案（中英双语）

---

## 一、中文发布文案（适合 KSP 中文论坛 / 贴吧 / B站）

**标题**：`[1.12.x] Rescue Smoke v5.0.0 — 真体积 EVA 求救烟雾 & 海事双闪求救信标（极低开销 / 联动风场与海浪）`

### 简介
还在为小绿人迫降野外、落海漂流后找不到人而发愁？或者想给你的搜救任务、航空迫降演练拉满沉浸感？

**Rescue Smoke v5.0.0** 是一款为 **Kerbal Space Program 1.12.x** 打造的**真体积 EVA 求救烟雾与战术求救信标模组**。采用半分辨率 3D 噪声光线步进（Raymarch）+ 双边深度上采样，在 **2K 分辨率下实测 120+ FPS、CPU 仅 ~0.1 ms** 的极低开销下，呈现出醒目的国际救援信号橙滚滚浓烟。

### 核心亮点
- **全程真体积连续烟柱（0.1 m ~ 5 km）**：告别扁平纸片粒子，近看喷口高速喷涌翻滚、中段饱满 3D 菜花体积感、高空自然稀释消散；完整兼容 D3D11（含 4x MSAA + HDR）与 OpenGL。
- **KSP 原版风格浓烟地面投影**：烟雾达到一定浓度后自动在跑道、地形与物体表面投下与小绿人原版影子风格一致的柔和冷色日光影（自动屏蔽头盔内部防穿透，可在设置中开关）。
- **背包一体化战术烟雾棒 + 喷口火星 + 海事双闪求救灯**：
  - 紧贴小绿人背包左后壁并随行走/游泳动作自然跟随，贴合式头盔防穿模绕流；
  - 点火瞬间喷出明亮火星，持续发烟期间零星飞溅（水下/真空自动熄灭）；
  - 集成海事双闪频闪求救灯，开滑翔伞时自动绕卡扣平滑转向后下方顺尾流拉烟；
  - **落水自动激活** & **遇难遗留信标**：坠海自动点燃求救烟雾；若小绿人开烟期间遇难，烟雾棒会真实坠地或随海浪漂浮继续发烟双闪 120 秒后自动燃尽回收。
- **风场、海洋与跨星球物理自适应**：
  - 优先联动 `WindUnifier`，并兼容 `Keystone (NaturalWeather)`、`FAR`、`KerbalWeatherProject`；
  - 水下喷出紧凑染色气泡柱与上升水泡，破水后瞬间沸腾随风飘散，兼容 `OceanWaves`、`Scatterer` 及原版海洋；
  - 根据实时大气密度与重力自适应浮力、射流与扩散，支持所有原版及 Mod 星球；真空环境自动切为**纯求救闪光灯模式**。
- **游戏内中英双语设置 + 4 级性能画质预设**：
  - 按 `Esc` → 设置 → 难度选项 → **求救烟雾**，顶部一键切换 **1 极速 / 2 均衡 / 3 高画质 / 4 极致** 四档性能预设，并可实时微调浓度、粗细、高度、风力影响、地面投影等所有参数。

### 安装与使用
- **适用版本**：KSP 1.12.x（实测 1.12.5）
- **前置依赖**：`ModuleManager`
- **安装方式**：下载 `RescueSmoke-v5.0.0.zip`，将压缩包内的 `GameData/RescueSmoke` 解压至 KSP 根目录下的 `GameData/` 即可。
- **使用方法**：控制小绿人出舱（EVA），右键点击小绿人，点击 **「开启求救烟雾」** 即可。

### 校验信息
- 文件：`RescueSmoke-v5.0.0.zip`（1.02 MB）
- SHA256：`13FCC4E35144444956B4F5A2E1250FB20931913620C5145A8C100F2AA84BF5A7`

---

## 二、English Release Post (GitHub Release / SpaceDock / KSP Forum)

**Title**: `[1.12.x] Rescue Smoke v5.0.0 — True 3D Volumetric EVA Distress Smoke & Strobe Beacon`

### Overview
**Rescue Smoke v5.0.0** brings realistic, high-visibility **true 3D volumetric international-orange distress smoke** and an integrated **maritime double-flash rescue strobe** to EVA Kerbals in **Kerbal Space Program 1.12.x**.

Built on a custom half-resolution 3D-noise raymarcher with depth-aware bilateral upsampling, it delivers billowing volumetric plumes from **0.1 m up to 5 km** at ultra-low cost (**~0.1 ms CPU**, **120+ FPS** at 1440p/1600p).

### Key Features
- **True 3D Volumetric Plume**: Continuous volumetric rendering from nozzle to distant horizon with high-chroma international distress orange shading, dual-phase jet-to-wind billowing, and full D3D11 (4x MSAA + HDR) & OpenGL support.
- **Stock-Matched Ground Smoke Shadows**: Dense smoke casts soft, cool-tinted sunlight shadows onto runways, terrain, and craft matching KSP's native shadow aesthetic (with helmet cutout protection and an in-game toggle).
- **Tactical Backpack Canister, Nozzle Sparks & Strobe Beacon**:
  - Mounted cleanly on the EVA backpack spine with smooth animation tracking and close-fit helmet flow avoidance;
  - Procedural pyrotechnic ignition & sustained nozzle sparks (auto-extinguished underwater or in vacuum);
  - Integrated double-flash maritime distress strobe; automatically pitches backward under an open EVA chute;
  - **Water-Activated Ignition** & **Dropped Memorial Beacon**: Auto-ignites on ocean splashdown; if an active Kerbal is lost, the canister detaches, rests on terrain or floats on ocean waves, and burns for 120 s before cleanly expiring.
- **Wind, Ocean & Cross-Planet Physics**:
  - Integrates with `WindUnifier`, `Keystone (NaturalWeather)`, `FAR`, and `KerbalWeatherProject`;
  - Two-phase underwater bubble plume that erupts upon breaking the surface, compatible with `OceanWaves`, `Scatterer`, and stock oceans;
  - Driven purely by local atmospheric density and gravity (works on all stock and modded planets); automatically switches to **Strobe-Only Mode** in vacuum.
- **In-Game Settings (EN / ZH) & 4 Quality Presets**:
  - Open **Settings → Difficulty Options → Rescue Smoke** for instant **1: Fast / 2: Balanced / 3: High / 4: Ultra** presets plus live sliders for density, thickness, lifetime, wind scale, ground shadows, render scale, and raymarch steps.

### Installation & Usage
- **KSP Version**: 1.12.x (tested on 1.12.5)
- **Dependency**: `ModuleManager`
- **Install**: Extract `GameData/RescueSmoke` from `RescueSmoke-v5.0.0.zip` into your KSP `GameData/` folder.
- **Usage**: Go EVA, right-click the Kerbal, and click **Enable Rescue Smoke**.

### Checksum
- File: `RescueSmoke-v5.0.0.zip` (`1,069,173` bytes)
- SHA256: `13FCC4E35144444956B4F5A2E1250FB20931913620C5145A8C100F2AA84BF5A7`
