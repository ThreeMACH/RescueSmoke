using System;
using System.Collections.Generic;
using System.Globalization;

namespace RescueSmoke
{
    /// <summary>
    /// 求救烟雾的可调参数。纯 C#，不依赖 UnityEngine / KSP（裁决 R1/R2），
    /// 这样 net8 测试工程可以直接链接、直接跑。
    /// 以后由 ModuleRescueSmoke 把 ConfigNode 转成字典再调用 <see cref="Load"/>。
    /// </summary>
    public sealed class RescueSmokeConfig
    {
        /// <summary>颜色 R 分量（0..1），默认 #FF5A00。</summary>
        public float r = 1f;

        /// <summary>颜色 G 分量（0..1）。</summary>
        public float g = 0.35f;

        /// <summary>颜色 B 分量（0..1）。</summary>
        public float b = 0f;

        /// <summary>旧版生命周期字段（秒）；v3 不再驱动生命周期，保留解析以兼容旧 cfg。</summary>
        public float duration = 240f;

        /// <summary>烟柱底部直径（米），默认 0.35（细而浓的源点）。</summary>
        public float bottomWidth = 0.35f;

        /// <summary>烟柱顶部直径（米），默认 9。</summary>
        public float topWidth = 9f;

        /// <summary>旧键 <c>width</c> 的兼容别名，读写都落到 <see cref="topWidth"/>。</summary>
        public float width
        {
            get { return topWidth; }
            set { topWidth = value; }
        }

        /// <summary>烟柱高度（米），默认 30。</summary>
        public float height = 30f;

        /// <summary>风驱动顶部倾斜的上限（米），默认 15；0 表示不受风影响，钳到 0..30。</summary>
        public float windLeanMax = 15f;

        /// <summary>关闭后淡出时长（秒），默认 15，钳到 3..60。</summary>
        public float fadeOut = 15f;

        /// <summary>光线步进数（低 32 / 中 48 / 高 64，允许 8..128）。</summary>
        public int steps = 48;

        /// <summary>同时存在的烟团上限（1..16）。</summary>
        public int maxSmokes = 8;

        /// <summary>风偏移倍率，0 表示不受风影响。</summary>
        public float windScale = 1f;

        /// <summary>烟柱是否跟随玩家（默认否，原地升起）。</summary>
        public bool followPlayer = false;

        private const int MinSteps = 8;
        private const int MaxSteps = 128;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;
        private const float MinBottomWidth = 0.2f;
        private const float MinTopWidth = 0.5f;
        private const float MaxTopWidth = 40f;
        private const float MinHeight = 4f;
        private const float MaxHeight = 120f;
        private const float MinWindLean = 0f;
        private const float MaxWindLean = 30f;
        private const float MinFadeOut = 3f;
        private const float MaxFadeOut = 60f;

        /// <summary>
        /// 从配置键值对创建配置。缺失或非法的键保留默认值；
        /// steps 钳到 8..128，maxSmokes 钳到 1..16，windLeanMax 钳到 0..30。
        /// </summary>
        public static RescueSmokeConfig Load(IReadOnlyDictionary<string, string> values)
        {
            RescueSmokeConfig cfg = new RescueSmokeConfig();
            if (values == null)
            {
                return cfg;
            }

            string text;

            if (TryGet(values, "color", out text))
            {
                float cr;
                float cg;
                float cb;
                if (SmokeColors.TryParse(text, out cr, out cg, out cb))
                {
                    cfg.r = cr;
                    cfg.g = cg;
                    cfg.b = cb;
                }
            }

            // 设计 §5.6 的全局 cfg 用 colorR/colorG/colorB 三个键；单独给出的分量覆盖 color 的结果。
            if (TryGet(values, "colorR", out text))
            {
                float r;
                if (TryParseFloat(text, out r))
                {
                    cfg.r = Clamp01(r);
                }
            }

            if (TryGet(values, "colorG", out text))
            {
                float g;
                if (TryParseFloat(text, out g))
                {
                    cfg.g = Clamp01(g);
                }
            }

            if (TryGet(values, "colorB", out text))
            {
                float b;
                if (TryParseFloat(text, out b))
                {
                    cfg.b = Clamp01(b);
                }
            }

            if (TryGet(values, "duration", out text))
            {
                float duration;
                if (TryParseFloat(text, out duration) && duration > 0f)
                {
                    cfg.duration = duration;
                }
            }

            // v3：topWidth 是主键；旧键 width 作为别名先读，再由 topWidth 覆盖。
            float topWidth = cfg.topWidth;
            if (TryGet(values, "width", out text))
            {
                float legacyWidth;
                if (TryParseFloat(text, out legacyWidth) && legacyWidth > 0f)
                {
                    topWidth = legacyWidth;
                }
            }

            if (TryGet(values, "topWidth", out text))
            {
                float parsedTopWidth;
                if (TryParseFloat(text, out parsedTopWidth))
                {
                    topWidth = parsedTopWidth;
                }
            }

            cfg.topWidth = Clamp(topWidth, MinTopWidth, MaxTopWidth);

            float bottomWidth = cfg.bottomWidth;
            if (TryGet(values, "bottomWidth", out text))
            {
                float parsedBottomWidth;
                if (TryParseFloat(text, out parsedBottomWidth))
                {
                    bottomWidth = parsedBottomWidth;
                }
            }

            // 底部直径不能超过顶部直径：上界用最终 topWidth。
            cfg.bottomWidth = Clamp(bottomWidth, MinBottomWidth, cfg.topWidth);

            if (TryGet(values, "height", out text))
            {
                float height;
                if (TryParseFloat(text, out height))
                {
                    cfg.height = Clamp(height, MinHeight, MaxHeight);
                }
            }

            // 0 是合法值（= 顶部不受风影响）；负值钳到 0，NaN/Infinity/非法文本保留默认 15。
            if (TryGet(values, "windLeanMax", out text))
            {
                float windLeanMax;
                if (TryParseFloat(text, out windLeanMax))
                {
                    cfg.windLeanMax = Clamp(windLeanMax, MinWindLean, MaxWindLean);
                }
            }

            if (TryGet(values, "fadeOut", out text))
            {
                float fadeOut;
                if (TryParseFloat(text, out fadeOut))
                {
                    cfg.fadeOut = Clamp(fadeOut, MinFadeOut, MaxFadeOut);
                }
            }

            if (TryGet(values, "steps", out text))
            {
                int steps;
                if (TryParseInt(text, out steps))
                {
                    cfg.steps = Clamp(steps, MinSteps, MaxSteps);
                }
            }

            if (TryGet(values, "maxSmokes", out text))
            {
                int maxSmokes;
                if (TryParseInt(text, out maxSmokes))
                {
                    cfg.maxSmokes = Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes);
                }
            }

            if (TryGet(values, "windScale", out text))
            {
                float windScale;
                if (TryParseFloat(text, out windScale) && windScale >= 0f)
                {
                    cfg.windScale = windScale;
                }
            }

            if (TryGet(values, "followPlayer", out text))
            {
                bool followPlayer;
                if (bool.TryParse((text ?? string.Empty).Trim(), out followPlayer))
                {
                    cfg.followPlayer = followPlayer;
                }
            }

            return cfg;
        }

        private static bool TryGet(IReadOnlyDictionary<string, string> values, string key, out string text)
        {
            if (values.TryGetValue(key, out text))
            {
                return true;
            }

            text = null;
            return false;
        }

        private static bool TryParseFloat(string text, out float value)
        {
            if (!float.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }

            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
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

        private static float Clamp01(float value)
        {
            if (value < 0f)
            {
                return 0f;
            }

            if (value > 1f)
            {
                return 1f;
            }

            return value;
        }

        private static float Clamp(float value, float min, float max)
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
