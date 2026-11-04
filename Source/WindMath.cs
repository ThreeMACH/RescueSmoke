using System;

namespace RescueSmoke
{
    /// <summary>
    /// 风场相关的纯 C# 数学：不引用 UnityEngine / KSP，net8 测试工程可直接链接。
    /// ENU（东/北/上）到世界坐标的合成、顶部倾斜向量限幅、零风判定与默认轻风常量。
    /// </summary>
    public static class WindMath
    {
        /// <summary>默认轻风 X（东向，m/s）：KWP 与 VEFX 都不可用时的退化值。</summary>
        public const float DefaultWindX = 0.4f;

        /// <summary>默认轻风 Y（世界坐标，m/s）。</summary>
        public const float DefaultWindY = 0f;

        /// <summary>默认轻风 Z（m/s）。</summary>
        public const float DefaultWindZ = 0.25f;

        /// <summary>KWP 返回的三个分量都小于该值（m/s）时视为“数据未加载/未启用”。</summary>
        public const double ZeroWindEpsilon = 1e-4;

        /// <summary>二维倾斜向量（局部 right/fwd 分量，单位米）。</summary>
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
    }
}
