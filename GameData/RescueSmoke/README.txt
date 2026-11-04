Rescue Smoke 0.1.0 — 橙色求救烟雾
==================================

功能
- 出舱（EVA）后右键小绿人，在 PAW 菜单点「发射求救烟雾」。
- 在脚下/水面生成橙色体积烟柱（真体积光线步进渲染），约 4 分钟后消散。
- 可反复触发，同时最多 8 团；只在有大气的地方可用。
- 支持白天/夜晚光照：朝阳面亮、背阳面暗，夜里烟会变暗。

安装
- 把 RescueSmoke 文件夹放到 <KSP>\GameData\ 下。
- 需要 ModuleManager（本机已装；其它环境需自备）。

配置
- GameData\RescueSmoke\PluginData\RescueSmoke.cfg：
  colorR/colorG/colorB（0..1）、duration（秒）、width/height（米）、
  steps（步进数：32/48/64 对应低/中/高）、maxSmokes（1..16）、
  windScale（风影响倍率）、followPlayer（预留）。
- 也可直接改 Patches\RescueSmoke_EVA.cfg 里的 MM 字段（同名同义）。

性能
- 单团占屏 1/4 时 GPU 帧时间增量目标 ≤ 2 ms；8 团同屏 ≤ 6 ms。
- 同时 6 团以上时新烟团自动降到 steps=32。

回滚
- 删除 GameData\RescueSmoke 整个文件夹即可，不改动任何其它文件。

已知限制
- 体积渲染依赖本 mod 自带的 shader bundle；加载失败时回退为简单半透明盒。
- 未做 FloatingOrigin 重锚的极端长距离场景（飞离 10 km 以上再回来）可能有位置漂移。
