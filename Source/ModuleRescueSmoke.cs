using System.Collections;
using UnityEngine;
using KSP.Localization;

namespace RescueSmoke
{
    /// <summary>
    /// EVA 小绿人的右键 PAW 开关（M1b 契约 §五，2026-12-02：从现版收窄复用，不发明新生命周期）。
    /// 由 MM patch（Patches\RescueSmoke_EVA.cfg）加到 kerbalEVA* 上：
    /// 点「开启求救烟雾」后按 T2 世界锚定 puff 场持续冒烟——puff 出生即锚定世界、
    /// 之后只被输运（上浮/风移/老化）；再点「关闭求救烟雾」停止发射，
    /// 存量 puff 在衰亡窗（默认 40 s）内自然散尽。
    /// <para>
    /// 血统保留：PAW 单按钮开关 / smokeActive 持久化（KSPField isPersistant 按 MODULE 索引回填，
    /// keeper 必须 index 0）/ keeper 去重（KSP 1.12 双 kerbalEVA 定义）/ MarkEvicted 复位 /
    /// 0.5 s 巡检补恢复 / 大气失效自动关。v2.4 留痕冻结节律已作废（用户裁决）。
    /// </para>
    /// </summary>
    public class ModuleRescueSmoke : PartModule
    {
        /// <summary>颜色字符串 "r,g,b"（0..1）；cfg smokeColor 同源（契约 §四默认 1,0.45,0.12）。</summary>
        [KSPField]
        public string smokeColor = "1,0.45,0.12";

        /// <summary>同时存在的烟场上限（1..16；M1b 起为 patch 字段，不再走全局 cfg 键）。</summary>
        [KSPField]
        public int maxSmokes = 8;

        /// <summary>开关状态；存盘后读档会尝试恢复冒烟。</summary>
        [KSPField(isPersistant = true)]
        public bool smokeActive;

        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;
        private const float CheckIntervalSeconds = 0.5f;

        private SmokeRenderer _field;
        private bool _fading;   // 血统 B4：正在散尽但引用仍保留，可被复燃
        private float _nextCheckTime;
        private bool _isDuplicate;
        private bool _boarded;
        private bool _partDied;
        private bool _waterStateInit;
        private bool _wasInWater;

        /// <summary>模块加载：去重、按持久化状态尝试恢复、刷新按钮文字。</summary>
        public override void OnStart(StartState state)
        {
            base.OnStart(state);

            // KSP 1.12 里 Squad 与 SquadExpansion/Serenity 各有一份同名 kerbalEVA 定义，
            // MM patch 会对两份都应用，EVA part 上可能出现多个本模块 → PAW 里出现多个同名按钮。
            // 索引最小者为 keeper；其余先标为 inert，等 Part.ModulesOnStart 遍历结束后再移除
            // （遍历期间 RemoveModule 会 DestroyImmediate，导致后续模块的 OnStart 被跳过或越界）。
            ModuleRescueSmoke keeper = FindKeeper();
            if (keeper != null && keeper != this)
            {
                keeper.smokeActive |= smokeActive;
                MakeInert();
            }

            if (_isDuplicate)
            {
                return;
            }

            if (keeper == this && part != null && part.Modules != null)
            {
                bool hasDuplicate = false;
                for (int i = 0; i < part.Modules.Count; i++)
                {
                    ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                    if (module == null || module == this)
                    {
                        continue;
                    }

                    // 存档 MODULE 节点顺序与 part.Modules 一致，持久化的 smokeActive
                    // 可能挂在任意一份副本上，这里统一 OR 合并给索引最小的 keeper。
                    smokeActive |= module.smokeActive;
                    hasDuplicate = true;
                }

                if (hasDuplicate)
                {
                    StartCoroutine(RemoveDuplicatesNextFrame());
                }
            }

            if (smokeActive)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null)
                {
                    // addon 可能还没 Awake（加载顺序）：保留状态，交给 Update 的 0.5 s 巡检补恢复。
                    Debug.Log("[RescueSmoke] addon not ready; smoke restore deferred to Update");
                    _nextCheckTime = 0f;
                }
                else
                {
                    _field = addon.StartSmoke(part, BuildConfig(), Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes));
                    if (_field != null)
                    {
                        _field.Owner = this;
                    }
                    else
                    {
                        smokeActive = false;
                    }
                }
            }

            RefreshEventName();
            RefreshPaw();

            if (GameEvents.onPartDie != null) GameEvents.onPartDie.Add(OnPartDie);
            if (GameEvents.onCrewBoardVessel != null) GameEvents.onCrewBoardVessel.Add(OnCrewBoardVessel);

            if (part != null && part.partInfo != null)
            {
                Debug.Log("[RescueSmoke] module loaded on " + part.partInfo.name +
                          " (smokeActive=" + smokeActive + ")");
            }
        }

        /// <summary>找 part 上索引最小的 <see cref="ModuleRescueSmoke"/>；它就是唯一保留的 keeper。</summary>
        private ModuleRescueSmoke FindKeeper()
        {
            if (part == null || part.Modules == null)
            {
                return null;
            }

            ModuleRescueSmoke keeper = null;
            int keeperIndex = int.MaxValue;
            for (int i = 0; i < part.Modules.Count; i++)
            {
                ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                if (module != null && i < keeperIndex)
                {
                    keeper = module;
                    keeperIndex = i;
                }
            }

            return keeper;
        }

        /// <summary>把重复模块标为 inert 并隐藏 PAW 开关，避免出现第二个同名按钮。</summary>
        private void MakeInert()
        {
            _isDuplicate = true;

            if (Events != null && Events.Contains("ToggleRescueSmoke"))
            {
                BaseEvent toggle = Events["ToggleRescueSmoke"];
                if (toggle != null)
                {
                    toggle.guiActive = false;
                    toggle.guiActiveUnfocused = false;
                }
            }
        }

        /// <summary>
        /// 等一帧再移除重复模块：KSP 1.12 的 <c>Part.ModulesOnStart</c> 先缓存模块数再遍历，
        /// 在遍历期间 <c>RemoveModule</c>（内部 DestroyImmediate）会破坏遍历。
        /// </summary>
        private IEnumerator RemoveDuplicatesNextFrame()
        {
            yield return null;

            if (part == null || part.Modules == null)
            {
                yield break;
            }

            for (int i = part.Modules.Count - 1; i >= 0; i--)
            {
                ModuleRescueSmoke module = part.Modules[i] as ModuleRescueSmoke;
                if (module == null || !module._isDuplicate)
                {
                    continue;
                }

                Debug.Log("[RescueSmoke] removing duplicate module on " +
                          (part.partInfo != null ? part.partInfo.name : "?"));
                part.RemoveModule(module);
            }
        }

        private void OnPartDie(Part dyingPart)
        {
            if (dyingPart != null && dyingPart == part)
            {
                _partDied = true;
            }
        }

        private void OnCrewBoardVessel(GameEvents.FromToAction<Part, Part> action)
        {
            if (action.from != null && action.from == part)
            {
                _boarded = true;
            }
        }

        private void Update()
        {
            if (_isDuplicate)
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

            // 落水自动激活求救信标（仅在刚落水瞬间触发一次，手动关闭后不强行重开）
            CheckAutoActivateOnWater();

            if (!smokeActive)
            {
                return;
            }

            // addon 延迟就绪（加载顺序）时补恢复；被上限驱逐的情况由 OnSmokeEvicted 直接复位开关，
            // 不会走到这里，所以不会出现「驱逐→补建→再驱逐」的死循环。
            if (_field == null)
            {
                RescueSmokeAddon addon = RescueSmokeAddon.Instance;
                if (addon == null)
                {
                    return; // 下个巡检周期再试
                }

                _field = addon.StartSmoke(part, BuildConfig(), Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes));
                if (_field != null)
                {
                    _field.Owner = this;
                    return;
                }

                smokeActive = false;
                RefreshEventName();
                RefreshPaw();
                ScreenMessages.PostScreenMessage(
                    Loc("#autoLOC_RS_CannotCreate", "无法生成求救烟雾（烟源数量可能已达上限）"), 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        /// <summary>
        /// 烟源被 maxSmokes 上限驱逐时的回调（由 <see cref="SmokeRenderer.OnDestroy"/> 调用）：
        /// 复位开关并刷新 PAW，避免 0.5 s 巡检发现 _field==null 后再次补建形成死循环。
        /// </summary>
        internal void OnSmokeEvicted(SmokeRenderer field)
        {
            if (!ReferenceEquals(_field, field))
            {
                return;
            }

            _field = null;
            _fading = false;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();
            ScreenMessages.PostScreenMessage(Loc("#autoLOC_RS_LimitReached", "烟源数量已达上限，求救烟雾已关闭"), 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>PAW 开关事件。</summary>
        [KSPEvent(guiActive = true, guiActiveUnfocused = true, guiName = "#autoLOC_RS_Enable")]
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

            bool inVacuum = !HasAtmosphere();

            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon == null)
            {
                Debug.LogWarning("[RescueSmoke] Toggle ignored: RescueSmokeAddon.Instance is not ready");
                return;
            }

            // 血统 B4：散尽途中再次开启 → 复燃同一根，不新建（避免短暂双场）。
            if (_field != null && _fading)
            {
                _field.Revive();
                _fading = false;
                smokeActive = true;
                RefreshEventName();
                RefreshPaw();
                if (inVacuum)
                {
                    ScreenMessages.PostScreenMessage(
                        Loc("#autoLOC_RS_VacuumBeacon", "真空环境：烟雾无法形成，已开启求救闪光灯"), 3f, ScreenMessageStyle.UPPER_CENTER);
                }
                return;
            }

            _field = addon.StartSmoke(part, BuildConfig(), Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes));
            if (_field == null)
            {
                return;
            }

            _field.Owner = this;
            smokeActive = true;
            RefreshEventName();
            RefreshPaw();

            if (inVacuum)
            {
                ScreenMessages.PostScreenMessage(
                    Loc("#autoLOC_RS_VacuumBeacon", "真空环境：烟雾无法形成，已开启求救闪光灯"), 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private void ShutdownSmoke()
        {
            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon != null && _field != null)
            {
                addon.StopSmoke(_field);
            }

            // 血统 B4：保留引用，散尽途中再次开启可复燃同一根；场自毁后由 Prune 清空。
            _fading = _field != null;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();
        }

        /// <summary>大气失效时自动关闭（有存量则自然散尽）并提示。</summary>
        private void AutoShutdown(string message)
        {
            RescueSmokeAddon addon = RescueSmokeAddon.Instance;
            if (addon != null && _field != null)
            {
                addon.StopSmoke(_field);
            }

            _field = null;
            _fading = false;
            smokeActive = false;
            RefreshEventName();
            RefreshPaw();

            if (!string.IsNullOrEmpty(message))
            {
                ScreenMessages.PostScreenMessage(message, 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private void CheckAutoActivateOnWater()
        {
            Vessel v = part != null ? part.vessel : null;
            if (v == null || v.mainBody == null) return;

            bool inWater = v.mainBody.ocean && (v.Splashed || part.submergedPortion > 0.15);
            if (!_waterStateInit)
            {
                _wasInWater = inWater;
                _waterStateInit = true;
                return;
            }

            bool justSplashed = !_wasInWater && inWater;
            _wasInWater = inWater;

            if (justSplashed && !smokeActive && V5Cfg.Current != null && V5Cfg.Current.autoActivateOnWater)
            {
                StartSmoke();
                if (smokeActive)
                {
                    ScreenMessages.PostScreenMessage(
                        Loc("#autoLOC_RS_WaterAutoOn", "落水感应：已自动开启求救烟雾"), 3f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
        }

        private void OnDestroy()
        {
            if (GameEvents.onPartDie != null) GameEvents.onPartDie.Remove(OnPartDie);
            if (GameEvents.onCrewBoardVessel != null) GameEvents.onCrewBoardVessel.Remove(OnCrewBoardVessel);

            if (_field != null)
            {
                bool isCasualty = smokeActive && !_boarded && HighLogic.LoadedScene == GameScenes.FLIGHT &&
                                  (_partDied || (part != null && part.State == PartStates.DEAD));
                if (isCasualty)
                {
                    Vector3 vel = part != null && part.vessel != null ? (Vector3)part.vessel.srf_velocity : Vector3.zero;
                    _field.DetachAsMemorialBeacon(120f, vel);
                }
                else
                {
                    _field.BeginShutdown();
                }
            }
        }

        /// <summary>刷新 PAW 按钮文字（开启/关闭）。</summary>
        private void RefreshEventName()
        {
            if (Events == null || !Events.Contains("ToggleRescueSmoke"))
            {
                return;
            }

            BaseEvent toggle = Events["ToggleRescueSmoke"];
            if (toggle != null)
            {
                toggle.guiName = Loc(smokeActive ? "#autoLOC_RS_Disable" : "#autoLOC_RS_Enable",
                    smokeActive ? "关闭求救烟雾" : "开启求救烟雾");
            }
        }

        /// <summary>
        /// 本地化：优先取 KSP 的 #autoLOC（由 GameData\RescueSmoke\Localization\*.cfg 提供），
        /// 键缺失/本地化未加载时回退到内置中文，保证任何环境都有可读文字。
        /// </summary>
        private static string Loc(string key, string fallback)
        {
            string text = Localizer.Format(key);
            return string.IsNullOrEmpty(text) || text == key || text == "?" ? fallback : text;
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
            if (body == null || !body.atmosphere || vessel.altitude >= body.atmosphereDepth)
            {
                return false;
            }

            double pressureAtm = FlightGlobals.getStaticPressure(vessel.altitude, body) * PhysicsGlobals.KpaToAtmospheres;
            return pressureAtm >= 0.002;
        }

        /// <summary>
        /// 从 [KSPField] 构造配置对象（M1b 契约 §四口径）：patch 只带 smokeColor / maxSmokes，
        /// 其余参数走全局 cfg → 难度选项（难度 &gt; 全局 cfg &gt; patch 字段，血统优先级链）。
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
