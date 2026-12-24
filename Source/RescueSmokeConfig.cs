namespace RescueSmoke
{
    /// <summary>
    /// 轻量运行时烟场配置（V5 精简版，主要视觉与风力参数已统一至 <see cref="V5Config"/>）。
    /// </summary>
    public class RescueSmokeConfig
    {
        public float r = 1f;
        public float g = 0.45f;
        public float b = 0.12f;

        public float evictFadeSeconds = 1.5f;
        public float stickFadeSeconds = 0.3f;
        public float stateLogIntervalSec = 0f;
        public float windChainHysteresis = WindMath.DefaultHoldMultiplier;
        public float windNfScale = 0f;
    }
}
