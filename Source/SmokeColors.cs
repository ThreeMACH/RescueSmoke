using System;
using System.Globalization;

namespace RescueSmoke
{
    /// <summary>
    /// 解析 "r,g,b" 形式的颜色字符串（三个 0..1 浮点，逗号分隔）。
    /// 纯 C# 实现，不依赖 UnityEngine.Color（裁决 R1）。
    /// </summary>
    public static class SmokeColors
    {
        /// <summary>默认求救烟颜色 #FF6600。</summary>
        private const float DefaultR = 1f;
        private const float DefaultG = 0.42f;
        private const float DefaultB = 0.05f;

        /// <summary>
        /// 解析 "r,g,b"。成功返回 true 并输出钳制到 0..1 的分量；
        /// 失败返回 false，且 out 参数回落到默认 #FF6600。
        /// </summary>
        public static bool TryParse(string csv, out float r, out float g, out float b)
        {
            r = DefaultR;
            g = DefaultG;
            b = DefaultB;

            if (string.IsNullOrWhiteSpace(csv))
            {
                return false;
            }

            string[] parts = csv.Split(',');
            if (parts.Length != 3)
            {
                return false;
            }

            float parsedR;
            float parsedG;
            float parsedB;
            if (!TryParseComponent(parts[0], out parsedR)
                || !TryParseComponent(parts[1], out parsedG)
                || !TryParseComponent(parts[2], out parsedB))
            {
                return false;
            }

            r = Clamp01(parsedR);
            g = Clamp01(parsedG);
            b = Clamp01(parsedB);
            return true;
        }

        private static bool TryParseComponent(string text, out float value)
        {
            // 配置文件可能被不同区域设置编辑，固定用不变文化解析小数。
            if (!float.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }

            return !float.IsNaN(value) && !float.IsInfinity(value);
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
    }
}
