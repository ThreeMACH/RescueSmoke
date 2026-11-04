using System;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// EVA 小绿人的右键 PAW 触发器。
    /// 由 MM patch（Patches\RescueSmoke_EVA.cfg）加到 kerbalEVA* 上，
    /// 点击「发射求救烟雾」后先做大气检查，再交给 <see cref="RescueSmokeAddon"/> 生成烟源。
    /// 本任务只做触发 + 日志占位，渲染在 Task 3/4 实现。
    /// </summary>
    public class ModuleRescueSmoke : PartModule
    {
        /// <summary>颜色字符串 "r,g,b"（0..1），默认 #FF6600。</summary>
        [KSPField]
        public string smokeColor = "1,0.42,0.05";

        /// <summary>烟团生命周期（秒）。</summary>
        [KSPField]
        public float duration = 240f;

        /// <summary>体积盒宽度（米）。</summary>
        [KSPField]
        public float width = 8f;

        /// <summary>体积盒高度（米）。</summary>
        [KSPField]
        public float height = 16f;

        /// <summary>光线步进数（8..128）。</summary>
        [KSPField]
        public int steps = 48;

        /// <summary>同时存在的烟团上限（1..16）。</summary>
        [KSPField]
        public int maxSmokes = 8;

        private const int MinSteps = 8;
        private const int MaxSteps = 128;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;

        /// <summary>模块加载日志（用于确认 MM patch 真的挂到 EVA 上了）。</summary>
        public override void OnStart(StartState state)
        {
            base.OnStart(state);

            // KSP 1.12 里 Squad 与 SquadExpansion/Serenity 各有一份同名 kerbalEVA 定义，
            // MM patch 会对两份都应用，EVA part 上可能出现多个本模块 → PAW 里出现多个同名按钮。
            // 这里只保留一个，避免重复菜单项。
            RemoveDuplicateModules();

            if (part != null && part.partInfo != null)
            {
                Debug.Log("[RescueSmoke] module loaded on " + part.partInfo.name);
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

        /// <summary>PAW 事件：发射求救烟雾。真空/无大气时拒绝并提示。</summary>
        [KSPEvent(guiActive = true, guiActiveUnfocused = true, guiName = "发射求救烟雾", active = true)]
        public void FireRescueSmoke()
        {
            if (part == null || part.vessel == null)
            {
                Debug.LogWarning("[RescueSmoke] FireRescueSmoke ignored: part or vessel is null");
                return;
            }

            Vessel vessel = part.vessel;
            CelestialBody body = vessel.mainBody;
            if (body == null || !body.atmosphere || vessel.altitude >= body.atmosphereDepth)
            {
                ScreenMessages.PostScreenMessage("这里没有空气，烟雾无法形成", 3f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon == null)
            {
                Debug.LogWarning("[RescueSmoke] FireRescueSmoke ignored: RescueSmokeAddon.Instance is not ready");
                return;
            }

            addon.Spawn(part, BuildConfig());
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

            if (duration > 0f && !float.IsNaN(duration) && !float.IsInfinity(duration))
            {
                cfg.duration = duration;
            }

            if (width > 0f && !float.IsNaN(width) && !float.IsInfinity(width))
            {
                cfg.width = width;
            }

            if (height > 0f && !float.IsNaN(height) && !float.IsInfinity(height))
            {
                cfg.height = height;
            }

            cfg.steps = Clamp(steps, MinSteps, MaxSteps);
            cfg.maxSmokes = Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes);

            return cfg;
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
