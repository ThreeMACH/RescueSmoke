using System;

namespace RescueSmoke
{
    /// <summary>
    /// 风场相关的纯 C# 数学：不引用 UnityEngine / KSP，net8 测试工程可直接链接。
    /// ENU（东/北/上）到世界坐标的合成、风速→倾角换算、倾角→烟柱轴、零风判定与默认轻风常量。
    /// </summary>
    public static class WindMath
    {
        /// <summary>风速到倾角的换算系数：1 m/s 对应 1.5°。</summary>
        public const float DegreesPerMeterPerSecond = 1.5f;

        /// <summary>烟柱倾角硬上界（度）：90° = 烟柱可被风吹到完全水平。</summary>
        public const float MaxLeanDegrees = 90f;

        /// <summary>默认轻风 X（东向，m/s）：KWP 与 VEFX 都不可用时的退化值。</summary>
        public const float DefaultWindX = 0.4f;

        /// <summary>默认轻风 Y（世界坐标，m/s）。</summary>
        public const float DefaultWindY = 0f;

        /// <summary>默认轻风 Z（m/s）。</summary>
        public const float DefaultWindZ = 0.25f;

        /// <summary>KWP 返回的三个分量都小于该值（m/s）时视为“数据未加载/未启用”。</summary>
        public const double ZeroWindEpsilon = 1e-4;

        /// <summary>风源层间滞回的出厂幅值倍数（1.5× = magSq 阈值 ×2.25）；cfg windChainHysteresis 默认值。</summary>
        public const float DefaultHoldMultiplier = 1.5f;

        /// <summary>
        /// 风速数值保护上限（m/s）。只防外部风场给出荒谬值（NaN/Infinity/超大），
        /// **不用于限制烟柱倾角**：倾角由 <see cref="AngleFromWind"/> 换算、由难度选项/配置的
        /// 0..90° 上限单独限制。NF 龙卷风 80 m/s、NW 阵风 20–30 m/s 都要能完整通过。
        /// </summary>
        public const float MaxWindSpeed = 80f;

        /// <summary>二维倾斜向量（局部 right/fwd 分量，单位米）。仅保留给旧测试/兼容调用。</summary>
        public struct Lean2
        {
            public float x;
            public float y;

            public Lean2(float x, float y)
            {
                this.x = x;
                this.y = y;
            }
        }

        /// <summary>纯 float 的三维向量，避免测试工程依赖 UnityEngine.Vector3。</summary>
        public struct Vec3f
        {
            public float x;
            public float y;
            public float z;

            public Vec3f(float x, float y, float z)
            {
                this.x = x;
                this.y = y;
                this.z = z;
            }
        }

        /// <summary>纯 double 的三维向量，避免测试工程依赖 UnityEngine.Vector3d。</summary>
        public struct Vec3
        {
            public double x;
            public double y;
            public double z;

            public Vec3(double x, double y, double z)
            {
                this.x = x;
                this.y = y;
                this.z = z;
            }
        }

        /// <summary>
        /// 把顶部倾斜向量限制在 <paramref name="maxMeters"/> 米以内，方向不变。
        /// 任一分量为 NaN/Infinity、或上限非正时返回零向量。
        /// <para>v8 起 C# 不再用它计算倾角（改为角度→整柱轴旋转），保留给旧测试/兼容调用。</para>
        /// </summary>
        public static Lean2 ClampLean(float x, float y, float maxMeters)
        {
            if (float.IsNaN(x) || float.IsNaN(y) ||
                float.IsInfinity(x) || float.IsInfinity(y) ||
                float.IsNaN(maxMeters) || float.IsInfinity(maxMeters) || maxMeters <= 0f)
            {
                return new Lean2(0f, 0f);
            }

            double length = Math.Sqrt((double)x * x + (double)y * y);
            if (length <= maxMeters)
            {
                return new Lean2(x, y);
            }

            float scale = (float)(maxMeters / length);
            return new Lean2(x * scale, y * scale);
        }

        /// <summary>
        /// 风速 → 烟柱倾角（度）：<c>Clamp(windSpeed × 1.5, 0, maxDeg)</c>。
        /// <paramref name="maxDeg"/> 自身先钳到 0..90；非有限风速返回 0；非有限上限按 0 处理。
        /// </summary>
        public static float AngleFromWind(float windSpeed, float maxDeg)
        {
            if (float.IsNaN(windSpeed) || float.IsInfinity(windSpeed))
            {
                return 0f;
            }

            if (float.IsNaN(maxDeg) || float.IsInfinity(maxDeg))
            {
                maxDeg = 0f;
            }

            float cap = Clamp(maxDeg, 0f, MaxLeanDegrees);
            if (cap <= 0f || windSpeed <= 0f)
            {
                return 0f;
            }

            return Clamp(windSpeed * DegreesPerMeterPerSecond, 0f, cap);
        }

        /// <summary>倾角数值保护：非有限值归 0，其余钳到 0..90。</summary>
        public static float SanitizeAngle(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees))
            {
                return 0f;
            }

            return Clamp(degrees, 0f, MaxLeanDegrees);
        }

        /// <summary>
        /// 倾角 → 烟柱轴：<c>normalize(up × cos(deg) + dir × sin(deg))</c>。
        /// <paramref name="up"/> / <paramref name="dir"/> 无需预先归一化；<paramref name="dir"/> 为零时
        /// 返回 up（避免 90° 时得到零轴）。0° 返回 up，90° 返回 dir，中间为二者球面插值。
        /// </summary>
        public static Vec3f AxisFromAngle(
            float upX, float upY, float upZ,
            float dirX, float dirY, float dirZ,
            float degrees)
        {
            double ux = upX;
            double uy = upY;
            double uz = upZ;
            double upLength = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (double.IsNaN(upLength) || double.IsInfinity(upLength) || upLength <= 1e-8)
            {
                return new Vec3f(0f, 1f, 0f);
            }

            ux /= upLength;
            uy /= upLength;
            uz /= upLength;

            double dx = dirX;
            double dy = dirY;
            double dz = dirZ;
            double dirLength = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (double.IsNaN(dirLength) || double.IsInfinity(dirLength) || dirLength <= 1e-8)
            {
                return new Vec3f((float)ux, (float)uy, (float)uz);
            }

            dx /= dirLength;
            dy /= dirLength;
            dz /= dirLength;

            double radians = SanitizeAngle(degrees) * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);
            return new Vec3f(
                (float)(ux * cos + dx * sin),
                (float)(uy * cos + dy * sin),
                (float)(uz * cos + dz * sin));
        }

        /// <summary>
        /// ENU 分量合成为世界向量：<c>east*u + north*v + up*w</c>。
        /// 三个基向量由调用方保证是同一坐标系下的单位正交基。
        /// </summary>
        public static Vec3 EnuToWorld(double u, double v, double w, Vec3 east, Vec3 north, Vec3 up)
        {
            return new Vec3(
                east.x * u + north.x * v + up.x * w,
                east.y * u + north.y * v + up.y * w,
                east.z * u + north.z * v + up.z * w);
        }

        /// <summary>
        /// 三分量是否都是有限值（非 NaN / Infinity）。
        /// 外部 mod 的风场在数据未加载时可能返回 NaN，调用方应先判定再使用。
        /// </summary>
        public static bool IsFiniteWind(double x, double y, double z)
        {
            return !double.IsNaN(x) && !double.IsNaN(y) && !double.IsNaN(z) &&
                   !double.IsInfinity(x) && !double.IsInfinity(y) && !double.IsInfinity(z);
        }

        /// <summary>
        /// 风速数值保护：任一分量非有限时返回零向量；模长超过 <paramref name="maxSpeed"/>
        /// 时按方向等比截断。<paramref name="maxSpeed"/> 非法（NaN/Infinity/≤0）时回落到
        /// <see cref="MaxWindSpeed"/>。
        /// 只保证数值安全，不负责烟柱倾斜（由 <see cref="ClampLean"/> 另行限幅）。
        /// </summary>
        public static Vec3 Sanitize(double x, double y, double z, double maxSpeed)
        {
            if (!IsFiniteWind(x, y, z))
            {
                return new Vec3(0.0, 0.0, 0.0);
            }

            if (double.IsNaN(maxSpeed) || double.IsInfinity(maxSpeed) || maxSpeed <= 0.0)
            {
                maxSpeed = MaxWindSpeed;
            }

            double ax = Math.Abs(x);
            double ay = Math.Abs(y);
            double az = Math.Abs(z);
            double largest = Math.Max(ax, Math.Max(ay, az));
            if (largest <= 0.0)
            {
                return new Vec3(x, y, z);
            }

            // 先按最大分量归一，避免 x*x 在极端值下溢出成 Infinity。
            double nx = x / largest;
            double ny = y / largest;
            double nz = z / largest;
            double unitLength = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            double length = largest * unitLength;
            if (length <= maxSpeed)
            {
                return new Vec3(x, y, z);
            }

            double scale = (maxSpeed / largest) / unitLength;
            return new Vec3(x * scale, y * scale, z * scale);
        }

        /// <summary>
        /// 三分量是否都接近 0（KWP 数据未加载/未启用）。
        /// NaN/Infinity 也按“不可用”处理，交给下一层风源。
        /// </summary>
        public static bool IsZeroWind(double u, double v, double w, double epsilon)
        {
            if (double.IsNaN(u) || double.IsNaN(v) || double.IsNaN(w) ||
                double.IsInfinity(u) || double.IsInfinity(v) || double.IsInfinity(w))
            {
                return true;
            }

            if (double.IsNaN(epsilon) || double.IsInfinity(epsilon) || epsilon < 0.0)
            {
                epsilon = ZeroWindEpsilon;
            }

            return Math.Abs(u) <= epsilon && Math.Abs(v) <= epsilon && Math.Abs(w) <= epsilon;
        }

        /// <summary>
        /// 风源层间滞回（M1，设计 §5.2）：<paramref name="names"/> / <paramref name="magSq"/> 为
        /// <b>按优先级排列</b>的候选（<c>names[0]</c> 最高），<c>magSq[i] &gt; 0</c> 的项才算候选。
        /// <para>
        /// 未持有（<paramref name="heldName"/> 为空或不在候选里）→ 返回最优先候选；
        /// 持有下标 <c>h</c> → 只有更高优先级 <c>i &lt; h</c> 满足
        /// <c>magSq[i] &gt; magSq[h] × 2.25</c>（= 1.5× 幅值）才切换到其中最优先的一个，否则返回 <c>h</c>。
        /// <b>低优先级候选永不接管</b>（保留「优先级第一个非零」语义）。无任何候选返回 <c>-1</c>。
        /// </para>
        /// 3 参重载 = <c>holdMultiplier = 1.5</c>（历史口径）；<c>holdMultiplier ≤ 0</c> = 关滞回
        /// （总取最高优先级非零源）。
        /// 纯数组扫描，无分配。
        /// </summary>
        public static int SelectSource(string[] names, float[] magSq, string heldName)
        {
            return SelectSource(names, magSq, heldName, DefaultHoldMultiplier);
        }

        /// <summary>
        /// 风源层间滞回（可配倍数版，M1 cfg <c>windChainHysteresis</c>）：切换阈值为
        /// <c>magSq[i] &gt; magSq[h] × holdMultiplier²</c>；<c>holdMultiplier ≤ 0</c>（或非有限）=
        /// 关滞回（忽略 held，总取最高优先级非零源 = 旧「第一个非零」语义）。其余语义同 3 参重载。
        /// </summary>
        public static int SelectSource(string[] names, float[] magSq, string heldName, float holdMultiplier)
        {
            if (names == null || magSq == null)
            {
                return -1;
            }

            int count = Math.Min(names.Length, magSq.Length);
            int first = -1;
            for (int i = 0; i < count; i++)
            {
                if (IsCandidate(names[i], magSq[i]))
                {
                    first = i;
                    break;
                }
            }

            if (first < 0)
            {
                return -1;
            }

            // 关滞回（cfg 0）：不持有，永远取最高优先级非零源。
            if (holdMultiplier <= 0f || float.IsNaN(holdMultiplier) || float.IsInfinity(holdMultiplier))
            {
                return first;
            }

            int held = -1;
            if (!string.IsNullOrEmpty(heldName))
            {
                for (int i = 0; i < count; i++)
                {
                    if (string.Equals(names[i], heldName, StringComparison.Ordinal))
                    {
                        if (IsCandidate(names[i], magSq[i]))
                        {
                            held = i;
                        }

                        break;
                    }
                }
            }

            if (held < 0)
            {
                return first;
            }

            float heldSq = magSq[held];
            float threshold = holdMultiplier * holdMultiplier;
            for (int i = 0; i < held; i++)
            {
                if (IsCandidate(names[i], magSq[i]) && magSq[i] > heldSq * threshold)
                {
                    return i;
                }
            }

            return held;
        }

        private static bool IsCandidate(string name, float magSq)
        {
            return name != null && magSq > 0f && !float.IsNaN(magSq) && !float.IsInfinity(magSq);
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
