Rescue Smoke 0.2.0 — 橙色求救烟雾（v5 真实信号烟观感）
=======================================================

功能
- 出舱（EVA）后右键小绿人，在 PAW 菜单点「开启求救烟雾」。
- 烟柱锚定在小绿人的背包上（从背包位置喷出），小绿人移动时跟随（0.12 s 平滑）；
  静止时跳过锚点/盒体更新以节省 CPU，材质里的噪声流动动画仍照常播放。
- 再点「关闭求救烟雾」停止跟随，烟柱留在原地并在 fadeOut（默认 15 秒）内自然淡出。
- 真实橙色信号烟观感（v5）：多尺度球团/菜花堆叠（2–4 m 大团 + 0.5–1.5 m 菜花
  + 0.2–0.5 m 细节），团块之间有密度起伏和暗缝，不再是光滑锥体。
  底部 0–4.8 m 几乎实心；源点细（约 0.35–0.5 m），2–4 m 高度内快速张开到 6–8 m 宽；
  顶部再额外 +60% 横向散开并破碎，被风吹成斜柱。
  颜色：深核 #C2410C（0.761,0.255,0.047）/ 主体 #FF5A00（1,0.35,0）/
  受光亮边 #FFB066（1,0.69,0.40）；受光面偏暖亮、背光面偏深红。
  （烟柱默认底部 0.7 m、顶部 9 m、高 22 m。）
  风只让烟柱顶部倾斜（微风约 5 m/13°，风暴/龙卷风最多 10 m/约 24°），不累积横向位移。
  风源优先级（软依赖，取第一个非零；均不叠加）：
  1) WindUnifier（统一风，推荐一起装）→ 2) Keystone/NaturalWeather → 3) FAR 风槽
  → 4) KWP 气候（climate_api，Kerbin）→ 5) NaturalWeather Bridge
  → 6) VEFX Sources.Wind → 7) 默认轻风 (0.4, 0, 0.25) m/s。
  Nature's Fury 的龙卷风/风暴局部风单独比较：比上面基础风更强时覆盖，否则不参与。
  装了任意一个就有真实风；都没装也能正常用（只是倾斜不明显）。
  风速上限 80 m/s；倾斜上限随风速增大到 10 m。
  「垂直方向」指当地地表法线（由 FlightGlobals.getUpAxis 求得），不是 KSP 飞行场景的世界 y 轴。
- 同一小绿人可反复开关；同时最多 8 团（全局上限）；只在有大气的地方可用。
- 支持白天/夜晚光照：朝阳面亮、背阳面暗，夜里烟会变暗。

安装
- 把 RescueSmoke 文件夹放到 <KSP>\GameData\ 下。
- 需要 ModuleManager（本机已装；其它环境需自备）。

配置
- 优先级：GameData\RescueSmoke\PluginData\RescueSmoke.cfg（全局 cfg）存在且含 RESCUE_SMOKE
  节点时，StartSmoke 一律使用全局 cfg，覆盖 PartModule 的 [KSPField]；只有全局 cfg
  缺失或解析失败时，才回落到 Patches\RescueSmoke_EVA.cfg 里的 MM patch 字段。
- GameData\RescueSmoke\PluginData\RescueSmoke.cfg：
  colorR/colorG/colorB（0..1，默认 1/0.35/0，即主体 #FF5A00）、
  bottomWidth/topWidth（底部/顶部直径，米）、
  height（米）、fadeOut（关闭淡出秒数 3..60）、
  steps（步进数：32/48/64 对应低/中/高）、maxSmokes（1..16）。
  followPlayer 为旧键，v3 固定跟随 EVA，保留仅为兼容旧配置。
- Patches\RescueSmoke_EVA.cfg 里的 MM 字段（同名同义）只在没有全局 cfg 时生效。
- 全局 cfg 仅在插件启动时读取一次：修改后需重启 KSP（下次进入场景）才生效。
- 旧键 width 仍可作为 topWidth 的别名读取（同时存在时 topWidth 优先）。

性能
- 目标是单团占屏 1/4 时 GPU 帧时间增量 ≤ 2 ms、8 团同屏 ≤ 6 ms；该数字尚未在
  8 团场景实测，实际以游戏内帧率为准（设计取舍为观感优先）。
- 质量档（按同屏烟源数自动降档）：1 团用配置值 48 步/5 octave；2–3 团 40/4；
  4–6 团 32/4；7 团以上 24/3。

回滚
- 删除 GameData\RescueSmoke 整个文件夹即可，不改动任何其它文件。

已知限制
- 体积渲染依赖本 mod 自带的 shader bundle；加载失败时回退为简单半透明盒。
- 未做 FloatingOrigin 重锚的极端长距离场景（飞离 10 km 以上再回来）可能有位置漂移。
- 小绿人被回收时烟柱在原地淡出；场景切换时由插件立即清空烟源，不会跨场景跟随。
