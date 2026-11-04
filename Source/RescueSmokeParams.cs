using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// KSP 难度选项里的求救烟雾参数（设置 → 难度选项 → 求救烟雾）。
    /// KSP 1.12.5 的 GameParameters 里没有 PanelType / 节点特性（反射确认），
    /// 只要继承 <see cref="GameParameters.CustomParameterNode"/>，启动时
    /// GameParameters.GenerateParameterTypes 会扫描已加载程序集里的子类并自动登记。
    /// </summary>
    public class RescueSmokeParams : GameParameters.CustomParameterNode
    {
        private const float MinHeight = 10f;
        private const float MaxHeight = 60f;
        private const float MinWindLeanDeg = 0f;
        private const float MaxWindLeanDeg = 90f;

        /// <summary>烟柱高度（米），默认 30，范围 10..60。</summary>
        [GameParameters.CustomFloatParameterUI(
            "烟柱高度 (m)",
            minValue = MinHeight,
            maxValue = MaxHeight,
            stepCount = 50,
            displayFormat = "F0",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "求救烟雾的烟柱高度（10–60 m，默认 30 m）。")]
        public float height = 30f;

        /// <summary>烟柱最大倾斜角（度），默认 45，范围 0..90；实际倾角由风速决定。</summary>
        [GameParameters.CustomFloatParameterUI(
            "最大倾斜角 (°)",
            minValue = MinWindLeanDeg,
            maxValue = MaxWindLeanDeg,
            stepCount = 90,
            displayFormat = "F0",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "实际倾角 = 风速 × 1.5°，上限为本值；0 = 不倾斜，90 = 可被风吹到水平。")]
        public float windLeanDeg = 45f;

        public override string Title
        {
            get { return "求救烟雾"; }
        }

        public override string DisplaySection
        {
            get { return "Rescue Smoke"; }
        }

        public override string Section
        {
            get { return "Rescue Smoke"; }
        }

        public override int SectionOrder
        {
            get { return 9; }
        }

        public override GameParameters.GameMode GameMode
        {
            get { return GameParameters.GameMode.ANY; }
        }

        public override bool HasPresets
        {
            get { return false; }
        }

        public override void SetDifficultyPreset(GameParameters.Preset preset)
        {
            // 没有预设：难度选项面板里保留玩家当前值。
        }

        /// <summary>当前存档的难度选项；无游戏/未登记/非飞行场景时为 null。</summary>
        public static RescueSmokeParams Current
        {
            get
            {
                try
                {
                    if (HighLogic.CurrentGame == null)
                    {
                        return null;
                    }

                    return HighLogic.CurrentGame.Parameters.CustomParams<RescueSmokeParams>();
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// 把难度选项覆盖到配置对象上（难度选项优先于全局 cfg 与 PartModule 字段）。
        /// 无游戏/无节点时保持原值。0 是合法的最大倾斜角（= 不倾斜）。
        /// </summary>
        public static void ApplyTo(RescueSmokeConfig config)
        {
            if (config == null)
            {
                return;
            }

            RescueSmokeParams current = Current;
            if (current == null)
            {
                return;
            }

            // 防止 UI/旧存档给出 NaN/Infinity 时把 NaN 写进配置。
            if (IsFinite(current.height))
            {
                config.height = Mathf.Clamp(current.height, MinHeight, MaxHeight);
            }

            if (IsFinite(current.windLeanDeg))
            {
                config.windLeanDegMax = Mathf.Clamp(
                    current.windLeanDeg, MinWindLeanDeg, MaxWindLeanDeg);
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
