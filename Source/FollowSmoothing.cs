using System;

namespace RescueSmoke
{
    /// <summary>
    /// 跟随平滑工具（纯 C#，不依赖 UnityEngine，便于 net8 测试工程直接链接）。
    /// 一阶指数平滑：<c>value = Lerp(value, target, BlendFactor(dt, tau))</c>，
    /// 时间常数 <c>tau</c> 越小跟得越紧。
    /// </summary>
    public static class FollowSmoothing
    {
        /// <summary>
        /// 指数平滑系数 <c>1 - exp(-dt / tau)</c>。
        /// <paramref name="deltaTime"/> &lt;= 0 返回 0（不移动）；
        /// <paramref name="timeConstant"/> &lt;= 0 返回 1（立即到位）。
        /// </summary>
        public static float BlendFactor(float deltaTime, float timeConstant)
        {
            if (float.IsNaN(deltaTime) || deltaTime <= 0f)
            {
                return 0f;
            }

            if (float.IsNaN(timeConstant) || timeConstant <= 0f)
            {
                return 1f;
            }

            if (float.IsInfinity(deltaTime) || float.IsInfinity(timeConstant))
            {
                return 1f;
            }

            return 1f - (float)Math.Exp(-deltaTime / timeConstant);
        }
    }
}
