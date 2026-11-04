using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// EVA 小绿人的右键 PAW 开关。
    /// 由 MM patch（Patches\RescueSmoke_EVA.cfg）加到 kerbalEVA* 上：
    /// 点「开启求救烟雾」后生成跟随小绿人的锥形烟柱并持续冒烟，
    /// 再点「关闭求救烟雾」停止跟随并在 <c>fadeOut</c> 秒内自然淡出。
    /// </summary>
    public class ModuleRescueSmoke : PartModule
    {
        /// <summary>烟柱底部直径（米）。</summary>
        [KSPField]
        public float bottomWidth = 1f;

        /// <summary>烟柱顶部直径（米）。</summary>
        [KSPField]
        public float topWidth = 10f;

        /// <summary>烟柱高度（米）。</summary>
        [KSPField]
        public float height = 22f;

        /// <summary>关闭后淡出时长（秒）。</summary>
        [KSPField]
        public float fadeOut = 15f;

        /// <summary>颜色字符串 "r,g,b"（0..1），默认 #FF6600。</summary>
        [KSPField]
        public string smokeColor = "1,0.42,0.05";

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

        /// <summary>模块加载：去重、按持久化状态尝试恢复、刷新按钮文字。</summary>
        public override void OnStart(StartState state)
        {
            base.OnStart(state);

            // KSP 1.12 里 Squad 与 SquadExpansion/Serenity 各有一份同名 kerbalEVA 定义，
            // MM patch 会对两份都应用，EVA part 上可能出现多个本模块 → PAW 里出现多个同名按钮。
            // 这里只保留一个，避免重复菜单项。
            RemoveDuplicateModules();

            if (smokeActive)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null || !HasAtmosphere())
                {
                    smokeActive = false;
                    Debug.Log("[RescueSmoke] smokeActive reset: no addon or no atmosphere");
                }
                else
                {
                    _volume = addon.StartSmoke(part, BuildConfig());
                    if (_volume == null)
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

        /// <summary>移除 part 上重复的 <see cref="ModuleRescueSmoke"/>（保留第一个）。</summary>
        private void RemoveDuplicateModules()
        {
            if (part == null || part.Modules == null)
            {
                return;
            }

            int seen = 0;
            for (int i = part.Modules.Count - 1; i >= 0; i--)
            {
                PartModule module = part.Modules[i];
                if (module == null || !(module is ModuleRescueSmoke))
                {
                    continue;
                }

                seen++;
                if (seen > 1)
                {
                    Debug.Log("[RescueSmoke] removing duplicate module on " +
                              (part.partInfo != null ? part.partInfo.name : "?"));
                    part.RemoveModule(module);
                }
            }
        }

        private void Update()
        {
            if (!smokeActive)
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
                AutoShutdown("这里没有空气，烟雾无法形成");
                return;
            }

            // 场景清理/意外销毁后自动补建，保持「开启后持续」的语义。
            if (_volume == null)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null)
                {
                    return;
                }

                _volume = addon.StartSmoke(part, BuildConfig());
                if (_volume == null)
                {
                    smokeActive = false;
                    RefreshEventName();
                    RefreshPaw();
                }
            }
        }

        /// <summary>PAW 开关事件。</summary>
        [KSPEvent(guiActive = true, guiActiveUnfocused = true, guiName = "开启求救烟雾")]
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
                ScreenMessages.PostScreenMessage("这里没有空气，烟雾无法形成", 3f, ScreenMessageStyle.UPPER_CENTER);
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
            if (Events == null)
            {
                return;
            }

            Events["ToggleRescueSmoke"].guiName = smokeActive ? "关闭求救烟雾" : "开启求救烟雾";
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
