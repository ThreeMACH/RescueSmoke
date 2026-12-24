# Rescue Smoke v5.0.0（KSP 1.12 真体积求救烟雾）

![Rescue Smoke v5.0.0](docs/images/cover.png)

为 Kerbal Space Program 1.12.x 打造的 EVA 真体积求救烟雾与求救信号灯模组，采用半分辨率 3D 噪声光线步进 + 双边深度上采样，在极低性能开销下呈现高饱和度国际信号橙体积烟雾。

**下载 / Download：** [GitHub Releases](https://github.com/ThreeMACH/RescueSmoke/releases/latest) · [SpaceDock](https://spacedock.info/mod/4789/Rescue%20Smoke)

---

## 核心特性 / Features

- **真体积连续烟柱（True 3D Volumetric Plume）**：全程 0.1 m 至 5.0 km 连续真体积渲染，采用半分辨率双边深度上采样、静态蓝噪声抗抖动与高亮国际信号橙三段色阶，完整支持 D3D11（含 4x MSAA + HDR）与 OpenGL 双平台。
- **KSP 原版风格浓烟地面投影**：烟雾达到浓度阈值后自动在跑道、地形与物体表面投下与 KSP 原版一致的柔和冷色日光阴影（实时对齐 `Sun.Instance.sunLight`、内置头盔透明面罩防穿透屏蔽，并可一键开关）。
- **喷口烟火火星粒子**：还原真实烟雾弹高温染料升华效果，点火瞬间喷出一簇明亮火星、持续发烟期间零星飞溅，水下与真空环境下自动熄灭。
- **风场与海洋实时联动**：
  - 优先联动 `WindUnifier`（支持关风/零风归零），并兼容 `Keystone (NaturalWeather)`、`FAR`、`KerbalWeatherProject` 等风场模组；
  - 支持水下 / 海面两相发射形态：水下喷出紧凑橙色染色气泡气柱与程序化上升水泡，破水后瞬间沸腾扩散并随海风飘散；内置实时动态海面高度适配器，兼容 `OceanWaves (Nature's Fury)`、`Scatterer` 及原版海洋。
- **跨星球通用物理自适应**：完全基于实时大气密度与当地重力计算浮力、射流衰减、风耦合与扩散，兼容所有原版与 Mod 星球；真空环境下自动切换为**纯求救闪光灯模式**（不冒烟、零烟雾 GPU 开销）。
- **背包一体化战术烟雾棒与求救频闪灯**：
  - 紧贴小绿人背包左后壁，跟随胸椎骨骼与行走/游泳动画同步运动；
  - 集成海事双闪求救频闪灯与背向聚光灯（昼夜自适应烟雾反光，不穿头盔漏光）；
  - 贴合式头盔球面绕流 + 像素级 SDF 防穿模；开滑翔伞时自动绕卡扣枢轴原地平滑转向后下方顺尾流拉烟；登舱或关闭时平滑收回；
  - **遇难现场遗留信标**：小绿人开烟期间若不幸遇难，烟雾棒会真实坠地斜躺或随动态海浪漂浮，持续冒烟并双闪求救灯 120 秒后自动燃尽回收；
  - **落水自动激活**：支持遇水自动点燃求救烟雾与双闪信标（可在难度选项中开关）。
- **中英双语设置与 4 级性能画质预设**：在 **设置 → 难度选项 → 求救烟雾（Rescue Smoke）** 顶部提供 **1 极速 / 2 均衡 / 3 高画质 / 4 极致** 四档一键预设，并可自由微调浓烟地面投影、浓度、粗细、高度、风力影响、自阴影、渲染分辨率、采样步数、最大可见距离、落水自动发烟及调试浮窗开关（默认关闭）。

---

## 实机截图 / Screenshots

以下为实机截图；页面使用 WebP 展示图以加快加载，标题同时链接到 2560×1600 原始 PNG。

### 16米每秒风速下表现

[![16米每秒风速下表现](docs/screenshots/01-wind-16ms.webp)](docs/screenshots/originals/01-wind-16ms.png)

### 烟雾发射器和定位灯

[![烟雾发射器和定位灯](docs/screenshots/02-launcher-and-strobe.webp)](docs/screenshots/originals/02-launcher-and-strobe.png)

### NaturesFury海入水后烟雾棒有气泡

[![NaturesFury海入水后烟雾棒有气泡](docs/screenshots/03-natures-fury-underwater-bubbles.webp)](docs/screenshots/originals/03-natures-fury-underwater-bubbles.png)

### NaturesFury海烟雾会先向上浮出水面再受风影响

[![NaturesFury海烟雾会先向上浮出水面再受风影响](docs/screenshots/04-natures-fury-surface-then-wind.webp)](docs/screenshots/originals/04-natures-fury-surface-then-wind.png)

### Scatterer海面表现 (1)

[![Scatterer海面表现 (1)](docs/screenshots/05-scatterer-ocean-1.webp)](docs/screenshots/originals/05-scatterer-ocean-1.png)

### Scatterer海面表现 (2)

[![Scatterer海面表现 (2)](docs/screenshots/06-scatterer-ocean-2.webp)](docs/screenshots/originals/06-scatterer-ocean-2.png)

---

## 安装要求 / Installation

- **KSP 版本**：1.12.x（测试于 1.12.5）
- **必需依赖**：`ModuleManager`
- **安装方法**：将压缩包内的 `GameData/RescueSmoke` 文件夹复制到你的 KSP 根目录下的 `GameData/` 中即可。

## 使用方法 / Usage

1. 控制小绿人出舱（EVA），右键点击小绿人打开部件操作菜单（PAW）；
2. 点击 **「开启求救烟雾 / Enable Rescue Smoke」** 即可点亮求救烟雾棒与双闪求救灯；
3. 如需调节画质或风力响应，按 `Esc` → 设置 → 难度选项 → **求救烟雾 / Rescue Smoke** 实时调整。

## 从源码构建 / Building from source

- `RescueSmoke.csproj` 目标框架为 `.NET Framework 4.7.2`（`net472`），编译时引用 KSP 1.12.x 的 `Assembly-CSharp.dll` 及 UnityEngine 程序集。
- 示例：`dotnet build RescueSmoke.csproj -c Release -p:KspDir="<你的 KSP 根目录>"`。
- `ShaderSource/` 为 V5 着色器源码，随包发布的 D3D11 / OpenGL AssetBundle 使用 Unity 2019.4.18f1 构建；`Tools/GenerateV5Textures.py` 用于生成运行时噪声贴图。

## 许可证 / License

**MIT** — 完整许可见 [LICENSE](LICENSE)；发布压缩包内的 `GameData/RescueSmoke/LICENSE` 也包含同一份 MIT 许可全文。

## 致谢 / Credits

Developed by **ThreeMACH**. Implementation, testing and documentation assisted by **DeepSeek V4.1 Flash** (https://github.com/deepseek-ai).
