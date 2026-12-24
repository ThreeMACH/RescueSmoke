using System.Reflection;
using KSP.Localization;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 求救烟雾 V5 难度选项面板（KSP 设置 → 难度选项 → Rescue Smoke）。
    /// 顶部提供 4 级性能/画质一键预设（1 极速 / 2 均衡 / 3 高画质 / 4 极致），0.5 s 内实时同步至 <see cref="V5Cfg.Current"/>。
    /// </summary>
    public class RescueSmokeParams : GameParameters.CustomParameterNode
    {
        [GameParameters.CustomIntParameterUI(
            "#autoLOC_RS_QualityPreset",
            minValue = 1,
            maxValue = 4,
            stepSize = 1,
            displayFormat = "F0",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_QualityPresetTip")]
        public int qualityPreset = 2;

        private int _lastAppliedPreset = 0;

        [GameParameters.CustomParameterUI(
            "#autoLOC_RS_GroundShadow",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_GroundShadowTip")]
        public bool groundShadowEnabled = true;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_Density",
            minValue = 0.5f,
            maxValue = 5.0f,
            stepCount = 45,
            displayFormat = "F2",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_DensityTip")]
        public float densityMultiplier = 2.85f;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_Radius",
            minValue = 0.5f,
            maxValue = 2.0f,
            stepCount = 30,
            displayFormat = "F2",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_RadiusTip")]
        public float radiusScale = 1.0f;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_Life",
            minValue = 6.0f,
            maxValue = 25.0f,
            stepCount = 38,
            displayFormat = "F1",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_LifeTip")]
        public float plumeLifeSeconds = 13.5f;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_Wind",
            minValue = 0.0f,
            maxValue = 2.0f,
            stepCount = 40,
            displayFormat = "F2",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_WindTip")]
        public float windScale = 0.65f;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_Shadow",
            minValue = 0.0f,
            maxValue = 3.0f,
            stepCount = 30,
            displayFormat = "F2",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_ShadowTip")]
        public float shadowStrength = 1.65f;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_RenderScale",
            minValue = 0.25f,
            maxValue = 1.0f,
            stepCount = 15,
            displayFormat = "F2",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_RenderScaleTip")]
        public float renderScale = 0.5f;

        [GameParameters.CustomIntParameterUI(
            "#autoLOC_RS_MaxSteps",
            minValue = 16,
            maxValue = 56,
            stepSize = 2,
            displayFormat = "F0",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_MaxStepsTip")]
        public int maxSteps = 42;

        [GameParameters.CustomFloatParameterUI(
            "#autoLOC_RS_MaxDist",
            minValue = 600f,
            maxValue = 5000f,
            stepCount = 44,
            displayFormat = "F0",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_MaxDistTip")]
        public float volumeFadeEndM = 3600f;

        [GameParameters.CustomParameterUI(
            "#autoLOC_RS_ShowHud",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_ShowHudTip")]
        public bool showHud = false;

        [GameParameters.CustomParameterUI(
            "#autoLOC_RS_AutoWater",
            gameMode = GameParameters.GameMode.ANY,
            autoPersistance = true,
            unlockedDuringMission = true,
            toolTip = "#autoLOC_RS_AutoWaterTip")]
        public bool autoActivateOnWater = true;

        public override string Title
        {
            get
            {
                string t = Localizer.Format("#autoLOC_RS_SettingsTitle");
                return string.IsNullOrEmpty(t) || t == "#autoLOC_RS_SettingsTitle" ? "Rescue Smoke" : t;
            }
        }

        public override string DisplaySection { get { return "Rescue Smoke"; } }
        public override string Section { get { return "Rescue Smoke"; } }
        public override int SectionOrder { get { return 9; } }
        public override GameParameters.GameMode GameMode { get { return GameParameters.GameMode.ANY; } }
        public override bool HasPresets { get { return false; } }

        public override void SetDifficultyPreset(GameParameters.Preset preset)
        {
        }

        public override bool Interactible(MemberInfo member, GameParameters parameters)
        {
            SyncPresetIfChanged();
            return true;
        }

        private void SyncPresetIfChanged()
        {
            int clamped = Mathf.Clamp(qualityPreset, 1, 4);
            if (_lastAppliedPreset == 0)
            {
                _lastAppliedPreset = clamped;
                return;
            }
            if (clamped == _lastAppliedPreset) return;

            _lastAppliedPreset = clamped;
            switch (clamped)
            {
                case 1: // 极速（低开销 / 集显推荐）
                    renderScale = 0.35f;
                    maxSteps = 22;
                    volumeFadeEndM = 1800f;
                    groundShadowEnabled = false;
                    break;
                case 2: // 均衡（推荐默认）
                    renderScale = 0.50f;
                    maxSteps = 36;
                    volumeFadeEndM = 3000f;
                    groundShadowEnabled = true;
                    break;
                case 3: // 高画质
                    renderScale = 0.65f;
                    maxSteps = 46;
                    volumeFadeEndM = 4000f;
                    groundShadowEnabled = true;
                    break;
                case 4: // 极致（独显拉满）
                    renderScale = 0.85f;
                    maxSteps = 56;
                    volumeFadeEndM = 5000f;
                    groundShadowEnabled = true;
                    break;
            }
        }

        public static RescueSmokeParams Current
        {
            get
            {
                try
                {
                    if (HighLogic.CurrentGame == null) return null;
                    return HighLogic.CurrentGame.Parameters.CustomParams<RescueSmokeParams>();
                }
                catch
                {
                    return null;
                }
            }
        }

        public static void ApplyToV5(V5Config vc)
        {
            if (vc == null) return;
            RescueSmokeParams p = Current;
            if (p == null) return;
            p.SyncPresetIfChanged();

            if (IsFinite(p.densityMultiplier))
                vc.densityMultiplier = Mathf.Clamp(p.densityMultiplier, 0.5f, 5.0f);
            if (IsFinite(p.radiusScale))
                vc.radiusScale = Mathf.Clamp(p.radiusScale, 0.5f, 2.0f);
            if (IsFinite(p.plumeLifeSeconds))
                vc.plumeLifeSeconds = Mathf.Clamp(p.plumeLifeSeconds, 6.0f, 25.0f);
            if (IsFinite(p.windScale))
                vc.windScale = Mathf.Clamp(p.windScale, 0.0f, 2.0f);
            if (IsFinite(p.shadowStrength))
                vc.shadowStrength = Mathf.Clamp(p.shadowStrength, 0.0f, 3.0f);
            if (IsFinite(p.renderScale))
                vc.renderScale = Mathf.Clamp(p.renderScale, 0.25f, 1.0f);

            vc.maxSteps = Mathf.Clamp(p.maxSteps, 16, 56);

            if (IsFinite(p.volumeFadeEndM))
            {
                vc.volumeFadeEndM = Mathf.Clamp(p.volumeFadeEndM, 600f, 5000f);
                vc.volumeFadeStartM = vc.volumeFadeEndM * 0.67f;
            }

            vc.groundShadowEnabled = p.groundShadowEnabled;
            vc.showHud = p.showHud;
            vc.autoActivateOnWater = p.autoActivateOnWater;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
