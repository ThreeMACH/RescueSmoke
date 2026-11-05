using System.Collections;
using UnityEngine;
using KSP.Localization;

namespace RescueSmoke
{
    /// <summary>
    /// EVA 小绿人的右键 PAW 开关。
    /// 由 MM patch（Patches\RescueSmoke_EVA.cfg）加到 kerbalEVA* 上：
    /// 点「开启求救烟雾」后生成跟随小绿人的湍流体积烟柱并持续冒烟，
    /// 再点「关闭求救烟雾」停止跟随并在 <c>fadeOut</c> 秒内自然淡出。
    /// </summary>
    public class ModuleRescueSmoke : PartModule
    {
        /// <summary>烟柱底部直径（米），默认 0.35。</summary>
        [KSPField]
        public float bottomWidth = 0.35f;

        /// <summary>烟柱顶部直径（米）。</summary>
        [KSPField]
        public float topWidth = 9f;

        /// <summary>烟柱高度（米），默认 30；难度选项里的 height 会覆盖它。</summary>
        [KSPField]
        public float height = 30f;

        /// <summary>关闭后淡出时长（秒）。</summary>
        [KSPField]
        public float fadeOut = 15f;

        /// <summary>颜色字符串 "r,g,b"（0..1），默认 #FF5A00。</summary>
        [KSPField]
        public string smokeColor = "1,0.35,0";

        /// <summary>光线步进数（8..128）。</summary>
        [KSPField]
        public int steps = 48;

        /// <summary>同时存在的烟柱上限（1..16）。</summary>
        [KSPField]
        public int maxSmokes = 8;

        /// <summary>开关状态；存盘后读档会尝试恢复冒烟。</summary>
        [KSPField(isPersistant = true)]
        public bool smokeActive;

        private const int MinSteps = 8;
        private const int MaxSteps = 128;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;
        private const float CheckIntervalSeconds = 0.5f;

        private SmokeVolume _volume;
        private float _nextCheckTime;
        private bool _isDuplicate;

        /// <summary>模块加载：去重、按持久化状态尝试恢复、刷新按钮文字。</summary>
        public override void OnStart(StartState state)
        {
            base.OnStart(state);

            // KSP 1.12 里 Squad 与 SquadExpansion/Serenity 各有一份同名 kerbalEVA 定义，
            // MM patch 会对两份都应用，EVA part 上可能出现多个本模块 → PAW 里出现多个同名按钮。
            // 索引最小者为 keeper；其余先标为 inert，等 Part.ModulesOnStart 遍历结束后再移除
            // （遍历期间 RemoveModule 会 DestroyImmediate，导致后续模块的 OnStart 被跳过或越界）。
            ModuleRescueSmoke keeper = FindKeeper();
            if (keeper != null && keeper != this)
            {
                keeper.smokeActive |= smokeActive;
                MakeInert();
            }

            if (_isDuplicate)
            {
                return;
            }

            if (keeper == this && part != null && part.Modules != null)
            {
                bool hasDuplicate = false;
                for (int i = 0; i < part.Modules.Count; i++)
                {
                    ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                    if (module == null || module == this)
                    {
                        continue;
                    }

                    // 存档 MODULE 节点顺序与 part.Modules 一致，持久化的 smokeActive
                    // 可能挂在任意一份副本上，这里统一 OR 合并给索引最小的 keeper。
                    smokeActive |= module.smokeActive;
                    hasDuplicate = true;
                }

                if (hasDuplicate)
                {
                    StartCoroutine(RemoveDuplicatesNextFrame());
                }
            }

            if (smokeActive)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null)
                {
                    // addon 可能还没 Awake（加载顺序）：保留状态，交给 Update 的 0.5 s 巡检补恢复。
                    Debug.Log("[RescueSmoke] addon not ready; smoke restore deferred to Update");
                    _nextCheckTime = 0f;
                }
                else if (!HasAtmosphere())
                {
                    smokeActive = false;
                    Debug.Log("[RescueSmoke] smokeActive reset: no atmosphere");
                }
                else
                {
                    _volume = addon.StartSmoke(part, BuildConfig());
                    if (_volume != null)
                    {
                        _volume.Owner = this;
                    }
                    else
                    {
                        smokeActive = false;
                    }
                }
            }

            RefreshEventName();
            RefreshPaw();

            if (part != null && part.partInfo != null)
            {
                Debug.Log("[RescueSmoke] module loaded on " + part.partInfo.name +
                          " (smokeActive=" + smokeActive + ")");
            }
        }

        /// <summary>找 part 上索引最小的 <see cref="ModuleRescueSmoke"/>；它就是唯一保留的 keeper。</summary>
        private ModuleRescueSmoke FindKeeper()
        {
            if (part == null || part.Modules == null)
            {
                return null;
            }

            ModuleRescueSmoke keeper = null;
            int keeperIndex = int.MaxValue;
            for (int i = 0; i < part.Modules.Count; i++)
            {
                ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                if (module != null && i < keeperIndex)
                {
                    keeper = module;
                    keeperIndex = i;
                }
            }

            return keeper;
        }

        /// <summary>把重复模块标为 inert 并隐藏 PAW 开关，避免出现第二个同名按钮。</summary>
        private void MakeInert()
        {
            _isDuplicate = true;

            if (Events != null && Events.Contains("ToggleRescueSmoke"))
            {
                BaseEvent toggle = Events["ToggleRescueSmoke"];
                if (toggle != null)
                {
                    toggle.guiActive = false;
                    toggle.guiActiveUnfocused = false;
                }
            }
        }

        /// <summary>
        /// 等一帧再移除重复模块：KSP 1.12 的 <c>Part.ModulesOnStart</c> 先缓存模块数再遍历，
        /// 在遍历期间 <c>RemoveModule</c>（内部 DestroyImmediate）会破坏遍历。
        /// </summary>
        private IEnumerator RemoveDuplicatesNextFrame()
        {
            yield return null;

            if (part == null || part.Modules == null)
            {
                yield break;
            }

            for (int i = part.Modules.Count - 1; i >= 0; i--)
            {
                ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                if (module == null || !module._isDuplicate)
                {
                    continue;
                }

                Debug.Log("[RescueSmoke] removing duplicate module on " +
                          (part.partInfo != null ? part.partInfo.name : "?"));
                part.RemoveModule(module);
            }
        }

        private void Update()
        {
            if (_isDuplicate || !smokeActive)
            {
                return;
            }

            if (Time.time < _nextCheckTime)
            {
                return;
            }

            _nextCheckTime = Time.time + CheckIntervalSeconds;

            if (part == null || part.vessel == null)
            {
                return;
            }

            if (!HasAtmosphere())
            {
                AutoShutdown(Loc("#autoLOC_RS_NoAtmosphere", "这里没有空气，烟雾无法形成"));
                return;
            }

            // addon 延迟就绪（加载顺序）时补恢复；被上限驱逐的情况由 OnSmokeEvicted 直接复位开关，
            // 不会走到这里，所以不会出现「驱逐→补建→再驱逐」的死循环。
            if (_volume == null)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null)
                {
                    return; // 下个巡检周期再试
                }

                _volume = addon.StartSmoke(part, BuildConfig());
                if (_volume != null)
                {
                    _volume.Owner = this;
                    return;
                }

                smokeActive = false;
                RefreshEventName();
                RefreshPaw();
                ScreenMessages.PostScreenMessage(
                    Loc("#autoLOC_RS_CannotCreate", "无法生成求救烟雾（烟源数量可能已达上限）"), 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// 烟源被 maxSmokes 上限驱逐时的回调（由 <see cref="SmokeVolume.OnDestroy"/> 调用）：
        /// 复位开关并刷新 PAW，避免 0.5 s 巡检发现 _volume==null 后再次补建形成死循环。
        /// </summary>
        internal void OnSmokeEvicted(SmokeVolume volume)
        {
            if (!ReferenceEquals(_volume, volume))
            {
                return;
            }

            _volume = null;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();
            ScreenMessages.PostScreenMessage(Loc("#autoLOC_RS_LimitReached", "烟源数量已达上限，求救烟雾已关闭"), 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>PAW 开关事件。</summary>
        [KSPEvent(guiActive = true, guiActiveUnfocused = true, guiName = "#autoLOC_RS_Enable")]
        public void ToggleRescueSmoke()
        {
            if (smokeActive)
            {
                ShutdownSmoke();
            }
            else
            {
                StartSmoke();
            }
        }

        private void StartSmoke()
        {
            if (part == null || part.vessel == null)
            {
                Debug.LogWarning("[RescueSmoke] Toggle ignored: part or vessel is null");
                return;
            }

            if (!HasAtmosphere())
            {
                ScreenMessages.PostScreenMessage(Loc("#autoLOC_RS_NoAtmosphere", "这里没有空气，烟雾无法形成"), 3f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon == null)
            {
                Debug.LogWarning("[RescueSmoke] Toggle ignored: RescueSmokeAddon.Instance is not ready");
                return;
            }

            _volume = addon.StartSmoke(part, BuildConfig());
            if (_volume == null)
            {
                return;
            }

            _volume.Owner = this;
            smokeActive = true;
            RefreshEventName();
            RefreshPaw();
        }

        private void ShutdownSmoke()
        {
            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon != null && _volume != null)
            {
                addon.StopSmoke(_volume);
            }

            _volume = null;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();
        }

        /// <summary>大气失效时自动关闭（有烟源则淡出）并提示。</summary>
        private void AutoShutdown(string message)
        {
            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon != null && _volume != null)
            {
                addon.StopSmoke(_volume);
            }

            _volume = null;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();

            if (!string.IsNullOrEmpty(message))
            {
                ScreenMessages.PostScreenMessage(message, 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private void OnDestroy()
        {
            if (_volume != null)
            {
                _volume.BeginShutdown();
            }
        }

        /// <summary>刷新 PAW 按钮文字（开启/关闭）。</summary>
        private void RefreshEventName()
        {
            if (Events == null || !Events.Contains("ToggleRescueSmoke"))
            {
                return;
            }

            BaseEvent toggle = Events["ToggleRescueSmoke"];
            if (toggle != null)
            {
                toggle.guiName = Loc(smokeActive ? "#autoLOC_RS_Disable" : "#autoLOC_RS_Enable",
                    smokeActive ? "关闭求救烟雾" : "开启求救烟雾");
            }
        }

        /// <summary>
        /// 本地化：优先取 KSP 的 #autoLOC（由 GameData\RescueSmoke\Localization\*.cfg 提供），
        /// 键缺失/本地化未加载时回退到内置中文，保证任何环境都有可读文字。
        /// </summary>
        private static string Loc(string key, string fallback)
        {
            string text = Localizer.Format(key);
            return string.IsNullOrEmpty(text) || text == key || text == "?" ? fallback : text;
        }

        private void RefreshPaw()
        {
            if (part != null)
            {
                MonoUtilities.RefreshPartContextWindow(part);
            }
        }

        private bool HasAtmosphere()
        {
            if (part == null || part.vessel == null)
            {
                return false;
            }

            Vessel vessel = part.vessel;
            CelestialBody body = vessel.mainBody;
            return body != null && body.atmosphere && vessel.altitude < body.atmosphereDepth;
        }

        /// <summary>
        /// 从 [KSPField] 构造配置对象。非法值保持 <see cref="RescueSmokeConfig"/> 的默认值；
        /// steps / maxSmokes 按设计文档钳制（8..128 / 1..16）。
        /// 末尾叠加难度选项（高度 / 最大倾斜角）；全局 cfg 存在时 StartSmoke 会再覆盖一次，
        /// 并在覆盖后再应用难度选项，保证「难度选项 &gt; 全局 cfg &gt; patch 字段」。
        /// </summary>
        private RescueSmokeConfig BuildConfig()
        {
            RescueSmokeConfig cfg = new RescueSmokeConfig();

            float r;
            float g;
            float b;
            if (SmokeColors.TryParse(smokeColor, out r, out g, out b))
            {
                cfg.r = r;
                cfg.g = g;
                cfg.b = b;
            }

            if (IsPositiveFinite(bottomWidth))
            {
                cfg.bottomWidth = bottomWidth;
            }

            if (IsPositiveFinite(topWidth))
            {
                cfg.topWidth = topWidth;
            }

            if (IsPositiveFinite(height))
            {
                cfg.height = height;
            }

            if (IsPositiveFinite(fadeOut))
            {
                cfg.fadeOut = fadeOut;
            }

            cfg.steps = Clamp(steps, MinSteps, MaxSteps);
            cfg.maxSmokes = Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes);

            // 难度选项优先于 patch / cfg；无游戏（主菜单）时保持上面解析出的值。
            RescueSmokeParams.ApplyTo(cfg);

            return cfg;
        }

        private static bool IsPositiveFinite(float value)
        {
            return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }
    }
}
