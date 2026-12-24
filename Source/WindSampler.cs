using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 风场采样。按优先级取**第一个非零**风源，绝不叠加（M1 起层间切换带 1.5× 幅值滞回，
    /// 见 <see cref="WindMath.SelectSource"/>；低优先级源永不接管）：
    /// <list type="number">
    /// <item>Keystone（<c>Keystone.Weather.Wind</c>，世界点、含阵风；须主线程）；</item>
    /// <item>FAR 风槽（<c>FARAtmosphere.GetWind</c>，可能是 WindUnifier / KWP / NW）；</item>
    /// <item>KWP 气候（<c>climate_api</c> 四参数，仅 Kerbin；两参数仅作再降级）；</item>
    /// <item>NaturalWeather（<c>Bridge.Wind(Vessel)</c>，飞行器处）；</item>
    /// <item>Nature's Fury（<c>TornadoBridge.Active</c> + <c>WindNow/DirWorld</c>，飞行器处）；</item>
    /// <item>VEFX（<c>VolumetricExplosions.Sources.Wind</c>）；</item>
    /// <item>默认轻风 <see cref="DefaultWind"/>。</item>
    /// </list>
    /// 结果静态缓存 0.5 s / 50 m，8 团烟柱共用，避免每帧反射。
    /// 反射失败、类型缺失、异常都只降级并只告警一次，不向调用方抛出。
    /// <para>
    /// **线程约束**：本类必须在游戏主线程调用（当前唯一调用点是
    /// <see cref="SmokeVolume.Update"/> → <see cref="SmokeVolume.UpdateWindLean"/>）。
    /// Keystone / FAR 槽 / NaturalWeather 内部都要求主线程，离线程会静默返回零风；
    /// KWP 的 <c>get_dim_idx</c> 还会写静态数组，同样不适合并发。
    /// </para>
    /// </summary>
    public static class WindSampler
    {
        /// <summary>默认轻风 (m/s)：所有风源都不可用时的退化值。</summary>
        public static readonly Vector3 DefaultWind = new Vector3(
            WindMath.DefaultWindX,
            WindMath.DefaultWindY,
            WindMath.DefaultWindZ);

        /// <summary>缓存有效期（秒）。</summary>
        private const float CacheSeconds = 0.5f;

        /// <summary>位置移动超过该距离（米）时强制重采样。</summary>
        private const float CachePositionMeters = 50f;

        // ================== winddbg（风尺度对账诊断，2026-12-05）==================
        // 触发：实机日志显示我方读到 60.1 m/s，而 WindUnifier 自己的 HUD 同一时刻报 4.2 m/s（~14×），
        // 降落伞下 kerbal 地速仅 19.9 m/s。本轮只做**仪表化**：每 10 s（墙钟，至多一次）打一行
        // 各源原始读数，定位尺度差来自哪一层。**不改变任何风值/行为。**
        private const float WindDbgSeconds = 10f;

        /// <summary>下一次允许打诊断行的 realtime（0 = 首拍即可打）。</summary>
        private static float _windDbgNext;

        /// <summary>WindUnifier 的 Active 字段（本拍采样值；诊断用）。</summary>
        private static bool _dbgWuActive;

        /// <summary>本拍实际调用的 WindUnifier 方法："unified" / "visual"（诊断用；winddbg 的 src 后缀）。</summary>
        private static string _dbgWuMethod = "unified";

        /// <summary>NaturalWeather Bridge.Wind 的模长（&lt;0 = 本拍未取到 → n/a）。</summary>
        private static float _dbgNwMag = -1f;

        /// <summary>Nature's Fury 的 WindNow 原始标量（&lt;0 = 未取到 → n/a）。</summary>
        private static float _dbgNfNow = -1f;

        /// <summary>Nature's Fury 合成风（方向/涡旋后）的模长（&lt;0 = 未取到 → n/a）。</summary>
        private static float _dbgNfMag = -1f;

        /// <summary>KWP 气候风（ENU 转到世界后）的模长（&lt;0 = 未取到 → n/a）。</summary>
        private static float _dbgKwpMag = -1f;

        private const string KeystoneTypeName = "Keystone.Weather";
        private const string FarTypeName = "FerramAerospaceResearch.FARAtmosphere";
        private const string KwpClimateTypeName = "KerbalWeatherProject.climate_api";
        private const string KwpWeatherTypeName = "KerbalWeatherProject.weather_api";
        private const string NwBridgeTypeName = "NaturalWeather.Bridge";
        private const string NfBridgeTypeName = "OceanWaves.TornadoBridge";
        private const string NfBridgeLegacyTypeName = "TornadoBridge";
        private const string NfWeatherTypeName = "KSPTornadoWeather";

        /// <summary>NF 龙卷风系统的根对象名（世界位置 ≈ 主涡中心）。</summary>
        private const string NfVortexRootName = "Nature's Fury - storm";
        private const string VefxSourcesTypeName = "VolumetricExplosions.Sources";
        private const string VefxWindFieldName = "Wind";
        private const string BreezeWindFieldName = "wind";

        /// <summary>所有反射成员只解析一次；缺失结果同样缓存。</summary>
        private static bool _resolved;

        // P0 Keystone
        private static MethodInfo _keystoneWind;
        private static PropertyInfo _keystoneThere;

        // P1 FAR
        private static MethodInfo _farGetWind;

        // P2 KWP：四参数在 climate_api，两参数在 weather_api
        private static MethodInfo _kwpU4;
        private static MethodInfo _kwpV4;
        private static MethodInfo _kwpW4;
        private static MethodInfo _kwpU2;
        private static MethodInfo _kwpV2;
        private static MethodInfo _kwpW2;

        // P3 NaturalWeather
        private static MethodInfo _nwBridgeWind;

        // P4 Nature's Fury
        private static PropertyInfo _nfFresh;
        private static MethodInfo _nfActive;
        private static FieldInfo _nfWindNow;
        private static PropertyInfo _nfDirWorld;
        private static FieldInfo _nfVortexProx;
        private static GameObject _nfVortexRoot;
        private static float _nfVortexRootAt;

        // P5 VEFX
        private static FieldInfo _vefxWindField;
        private static FieldInfo _breezeWindField;
        private static Delegate _vefxDelegate;

        // 每层异常只告警一次
        private static bool _keystoneWarned;
        private static bool _farWarned;
        private static bool _kwpWarned;
        private static bool _nwWarned;
        private static bool _nfWarned;
        private static bool _vefxWarned;
        private static bool _chainWarned;

        // 缓存（0.5 s / 50 m）
        private static bool _hasCache;
        private static Vector3 _cachePosition;
        private static float _cacheRealtime;
        private static Vector3 _cacheWind;

        // 命中来源日志：首次 + 变化时各一次
        private static bool _hasLoggedSource;
        private static string _lastSource;

        // v2.11S：NF 局部风接管滞回状态（见 Sample 内注释）。
        private static bool _nfHeld;

        // v3.x M1（设计 §5.2）：基础风源层间滞回——六个基础层各采样一次后按优先级滞回选择。
        // 候选数组预分配：选择/清尾路径零分配；但六个 Try* 反射调用本身仍有分配，靠 0.5 s
        // 采样节拍（非每帧）与既有缓存摊薄，属可接受成本。
        private static readonly string[] _chainNames = new string[6];
        private static readonly Vector3[] _chainWinds = new Vector3[6];
        private static readonly float[] _chainMagSq = new float[6];
        private static string _heldSource;
        private static bool _chainHeld;

        /// <summary>
        /// v2.12（P0-c 取证）：最近一次采样的风源名（windunifier/keystone/…/nf/default）。
        /// 供 SmokeVolume 的 0.5 s 状态行打印，下一轮实机复测据此确认风源是否仍在打架。
        /// </summary>
        public static string LastSource
        {
            get { return _lastSource ?? "unknown"; }
        }

        /// <summary>
        /// 采样 <paramref name="worldPos"/> 处、<paramref name="universalTime"/> 时刻的风速（世界空间，m/s）。
        /// <paramref name="chainHysteresis"/> = 层间滞回幅值倍数（cfg windChainHysteresis；0=关）。
        /// 只在主线程调用；任何异常都退化为下一层/默认风，不向调用方抛。
        /// </summary>
        /// <param name="nfScale">Nature's Fury 风源倍率（cfg windNfScale，0=忽略 NF）。
        /// 在 NF 候选**加入/比较之前**乘上（含涡旋合成风），因此 0 会把 NF 从链里彻底移除，
        /// 让 KWP 气候风（本机实测 4.2 m/s）成为实际风源；默认 1 = 旧行为。</param>
        public static Vector3 Sample(Vector3 worldPos, double universalTime,
                                     float chainHysteresis = WindMath.DefaultHoldMultiplier,
                                     float nfScale = 1f)
        {
            if (_hasCache &&
                Time.realtimeSinceStartup - _cacheRealtime < CacheSeconds &&
                (worldPos - _cachePosition).sqrMagnitude <= CachePositionMeters * CachePositionMeters)
            {
                return _cacheWind;
            }

            Resolve();

            Vector3 wind;
            string source;
            try
            {
                // v3.x M1（设计 §5.2）：基础风源层间滞回——六个基础层各采样一次（不再短路），
                // 非零者按优先级写入预分配数组，由 WindMath.SelectSource 做 1.5× 幅值滞回选择：
                // 持有源只有被更高优先级源以 ≥1.5× 幅值优势超过时才切换；低优先级永不接管。
                // winddbg：每拍先复位诊断槽（未取到的层保持 n/a）。
                _dbgWuActive = false;
                _dbgNwMag = -1f;
                _dbgNfNow = -1f;
                _dbgNfMag = -1f;
                _dbgKwpMag = -1f;

                int candidates = 0;
                Vector3 candidate;
                bool wuOff = false;
                bool wuAuthoritative = false;
                if (TrySampleWindUnifier(worldPos, out candidate, out wuOff, out wuAuthoritative))
                {
                    candidates = AddChainCandidate(candidates, "windunifier", candidate);
                }

                if (wuOff || wuAuthoritative)
                {
                    wind = Vector3.zero;
                    source = wuOff ? "windunifier(off)" : "windunifier(calm)";
                    _heldSource = null;
                    _chainHeld = false;
                    _nfHeld = false;
                    _lastSource = source;
                    _hasCache = true;
                    _cachePosition = worldPos;
                    _cacheRealtime = Time.realtimeSinceStartup;
                    _cacheWind = wind;
                    return wind;
                }

                {
                    if (TrySampleKeystone(worldPos, universalTime, out candidate))
                    {
                        candidates = AddChainCandidate(candidates, "keystone", candidate);
                    }

                    if (TrySampleFar(worldPos, out candidate))
                    {
                        candidates = AddChainCandidate(candidates, "far-slot", candidate);
                    }

                    if (TrySampleKwp(worldPos, universalTime, out candidate))
                    {
                        candidates = AddChainCandidate(candidates, "kwp", candidate);
                    }

                    if (TrySampleNwBridge(out candidate))
                    {
                        candidates = AddChainCandidate(candidates, "nw-bridge", candidate);
                    }

                    if (TrySampleVefx(worldPos, universalTime, out candidate))
                    {
                        candidates = AddChainCandidate(candidates, "vefx", candidate);
                    }

                    ClearChainTail(candidates);
                    int idx = WindMath.SelectSource(_chainNames, _chainMagSq,
                        _chainHeld ? _heldSource : null, chainHysteresis);
                    if (idx >= 0)
                    {
                        wind = _chainWinds[idx];
                        source = _chainNames[idx];
                        _heldSource = _chainNames[idx];
                        _chainHeld = true;
                    }
                    else
                    {
                        wind = DefaultWind;
                        source = "default";
                        _heldSource = null;
                        _chainHeld = false;
                    }
                }
            }
            catch (Exception exception)
            {
                // 最后一层保险：任何未预料的异常都不能打断烟柱更新。
                WarnOnce(ref _chainWarned, "wind chain", exception);
                wind = DefaultWind;
                source = "default";
            }

            // Nature's Fury 的局部风（龙卷风/风暴，仅飞行器处）：比基础风**显著更强**时才接管，不叠加。
            // v2.11S（风源打架加固）：旧版只比幅值大小——实测 windunifier ~60 m/s 与 NF ~80 m/s 方向
            // 近乎相反、幅值相近，每 0.5 s 比大小来回翻转，整根烟柱被反向甩鞭（2026-12-02 KSP.log 实锤）。
            // 改滞回带：接管需 1.5× 幅值优势（平方 2.25），释放需跌破 0.8×（平方 0.64）；
            // 幅值相近的打架被滞回带吸收；真龙卷（≫1.5×）仍然即时接管。
            try
            {
                Vector3 nfWind;
                bool nfSampled = TrySampleNaturesFury(worldPos, out nfWind);
                // 2026-12-05 实机定因：NF 的 WindNow 恒在 14–41 m/s（关掉它的 UI 开关也不归零），
                // 而 KWP 气候风只有 4.18 —— NF 把整条烟柱当飓风在吹。乘 cfg windNfScale（0=忽略 NF）
                // 后再进 0.8×/1.5× 滞回比较：0 时候选为零 -> 永不接管 -> KWP/其它源成为风源。
                if (nfScale < 0f)
                {
                    nfScale = 0f;
                }

                nfWind *= nfScale;
                if (_nfHeld)
                {
                    if (nfSampled && nfWind.sqrMagnitude > wind.sqrMagnitude * 0.64f)
                    {
                        wind = nfWind;
                        source = "nf";
                    }
                    else
                    {
                        _nfHeld = false;
                    }
                }
                else if (nfSampled && nfWind.sqrMagnitude > wind.sqrMagnitude * 2.25f)
                {
                    wind = nfWind;
                    source = "nf";
                    _nfHeld = true;
                }
            }
            catch (Exception exception)
            {
                WarnOnce(ref _chainWarned, "naturesfury", exception);
            }

            wind = Sanitize(wind);
            LogSource(source, wind);
            LogWindDebug(source, wind);   // 诊断：10 s 节流，不影响风值

            _hasCache = true;
            _cachePosition = worldPos;
            _cacheRealtime = Time.realtimeSinceStartup;
            _cacheWind = wind;
            return wind;
        }

        /// <summary>基础风源滞回（M1）：把非零候选按优先级写入预分配数组（逐样本零分配）。</summary>
        private static int AddChainCandidate(int count, string name, Vector3 wind)
        {
            _chainNames[count] = name;
            _chainWinds[count] = wind;
            _chainMagSq[count] = wind.sqrMagnitude;
            return count + 1;
        }

        /// <summary>清掉候选表尾部（避免上一轮残留候选被 SelectSource 误读）。</summary>
        private static void ClearChainTail(int count)
        {
            for (int i = count; i < _chainNames.Length; i++)
            {
                _chainNames[i] = null;
                _chainWinds[i] = Vector3.zero;
                _chainMagSq[i] = 0f;
            }
        }

        // ================= P0 WindUnifier =================

        private const string WindUnifierTypeName = "WindUnifier.WindCore";
        private const string WindUnifierMethodName = "UnifiedWind";
        private const string WindUnifierVisualMethodName = "VisualWind";
        private static bool _wuScanned;
        private static MethodInfo _wuUnifiedWind;
        private static MethodInfo _wuVisualWind;
        private static FieldInfo _wuActive;
        private static bool _wuWarned;

        /// <summary>
        /// WindUnifier（本机统一风 mod）：优先 <c>WindCore.VisualWind(CelestialBody, Part, Vector3)</c>
        /// （气动统一风与 Nature's Fury 局地风取模长更大者，0.3.1+ 才有），
        /// 旧版没有 VisualWind 时退回 <c>UnifiedWind</c>。未安装/未激活时跳过。
        /// <c>WindCore</c> 是 internal class，但方法 public static，反射可调。
        /// </summary>
        private static bool TrySampleWindUnifier(Vector3 worldPos, out Vector3 wind, out bool isExplicitlyOff, out bool isAuthoritativeZero)
        {
            wind = Vector3.zero;
            isExplicitlyOff = false;
            isAuthoritativeZero = false;
            if (!_wuScanned)
            {
                _wuScanned = true;
                Type type = FindType(WindUnifierTypeName);
                if (type != null)
                {
                    _wuUnifiedWind = type.GetMethod(WindUnifierMethodName, BindingFlags.Public | BindingFlags.Static);
                    _wuVisualWind = type.GetMethod(WindUnifierVisualMethodName, BindingFlags.Public | BindingFlags.Static);
                    _wuActive = type.GetField("Active", BindingFlags.Public | BindingFlags.Static);
                }
            }

            // 2026-12-07 修正：VisualWind 内部是 max(UnifiedWind, Nature's Fury) —— 它会把 NF 的
            // 14–41 m/s 直接漏进我们的风源链，使 windNfScale=0 形同虚设（实机日志 30 m/s 即此因）。
            // 因此**优先 UnifiedWind**（WindUnifier 自己的纯统一风），只有它缺失时才回退 VisualWind；
            // 若 WindUnifier 已安装且 Active == false（用户关闭了风），直接返回 0 风，不再回退到 KWP/NW/NF/DefaultWind！
            MethodInfo unified = _wuUnifiedWind;
            MethodInfo visual = _wuVisualWind;
            if (unified == null && visual == null)
            {
                return false;
            }

            try
            {
                if (_wuActive != null)
                {
                    _dbgWuActive = (bool)_wuActive.GetValue(null);   // 诊断：HUD 用的同一个开关
                    if (!_dbgWuActive)
                    {
                        isExplicitlyOff = true;
                        return false;
                    }
                }

                CelestialBody body = FlightGlobals.currentMainBody;
                Part part = FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.rootPart : null;
                object result = null;
                _dbgWuMethod = "unified";
                if (unified != null)
                {
                    result = unified.Invoke(null, new object[] { body, part, worldPos });
                    if (result is Vector3 uVal)
                    {
                        wind = uVal;
                        if (uVal.sqrMagnitude <= 1e-6f)
                        {
                            isAuthoritativeZero = true;
                            return false;
                        }
                        return true;
                    }
                }

                // 仅当 UnifiedWind 方法缺失时才回退 VisualWind（保留旧版 mod 的可用性）
                if (visual != null)
                {
                    result = visual.Invoke(null, new object[] { body, part, worldPos });
                    _dbgWuMethod = "visual";
                    if (result is Vector3 vVal)
                    {
                        wind = vVal;
                        if (vVal.sqrMagnitude <= 1e-6f)
                        {
                            isAuthoritativeZero = true;
                            return false;
                        }
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                WarnOnce(ref _wuWarned, "windunifier", exception);
            }

            return false;
        }

        // ================= P0 Keystone =================

        /// <summary>
        /// Keystone（NaturalWeather 的公共底座）：<c>Weather.Wind(body, world, ut)</c>。
        /// 返回世界空间 m/s、含阵风；<c>There == false</c>（NW 未装/关闭）时跳过。
        /// 只在主线程调用——离线程时 Keystone 自己会返回零风。
        /// </summary>
        private static bool TrySampleKeystone(Vector3 worldPos, double universalTime, out Vector3 wind)
        {
            wind = Vector3.zero;
            if (_keystoneWind == null)
            {
                return false;
            }

            CelestialBody body = FlightGlobals.currentMainBody;
            if (body == null)
            {
                return false;
            }

            try
            {
                // There 为 false 时没有天气 Provider 在应答，直接降级。
                if (_keystoneThere != null && !(bool)_keystoneThere.GetValue(null, null))
                {
                    return false;
                }

                object result = _keystoneWind.Invoke(null, new object[]
                {
                    body,
                    new Vector3d(worldPos.x, worldPos.y, worldPos.z),
                    universalTime
                });

                if (!(result is Vector3d))
                {
                    return false;
                }

                Vector3d value = (Vector3d)result;
                if (!WindMath.IsFiniteWind(value.x, value.y, value.z) ||
                    WindMath.IsZeroWind(value.x, value.y, value.z, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                wind = new Vector3((float)value.x, (float)value.y, (float)value.z);
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _keystoneWarned, "Keystone", exception);
                return false;
            }
        }

        // ================= P1 FAR 风槽 =================

        /// <summary>
        /// FAR 风槽：<c>FARAtmosphere.GetWind(body, part, world)</c>，世界空间 m/s。
        /// part 必须是<b>飞行器的 part</b>（KWP 注册时 part 为 null 会直接返回零）；
        /// WindUnifier 装好后这里就是统一风。<c>GetWind</c> 自己会吞异常并返回零。
        /// </summary>
        private static bool TrySampleFar(Vector3 worldPos, out Vector3 wind)
        {
            wind = Vector3.zero;
            if (_farGetWind == null)
            {
                return false;
            }

            CelestialBody body = FlightGlobals.currentMainBody;
            if (body == null)
            {
                return false;
            }

            try
            {
                Vessel active = FlightGlobals.ActiveVessel;
                Part part = active != null ? active.rootPart : null;

                object result = _farGetWind.Invoke(null, new object[] { body, part, worldPos });
                if (!(result is Vector3))
                {
                    return false;
                }

                Vector3 value = (Vector3)result;
                if (!WindMath.IsFiniteWind(value.x, value.y, value.z) ||
                    WindMath.IsZeroWind(value.x, value.y, value.z, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                wind = value;
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _farWarned, "FAR", exception);
                return false;
            }
        }

        // ================= P2 KWP 气候 =================

        /// <summary>
        /// KWP 气候风：<c>KerbalWeatherProject.climate_api.uwind/vwind/zwind(lat, lon, alt, ut)</c>。
        /// 经纬度是**度**、海拔米；u 东 / v 北 / w 上 m/s，用 <see cref="WindMath.EnuToWorld"/>
        /// 合成世界向量。只有 Kerbin 有气候数据，其它天体硬门控。
        /// 若四参数方法不存在，再降级到 <c>weather_api</c> 的两参数（最后加载站点近似，仅兜底）。
        /// <para>
        /// 单位注意：KSP 1.12.5 的 <c>CelestialBody.GetLatLonAlt</c> 返回的就是**度**
        /// （反编译实现为 <c>Math.Asin(...) * (180.0 / Math.PI)</c>），
        /// <c>GetSurfaceNVector</c>/<c>GetWorldSurfacePosition</c> 也接收**度**。
        /// 因此这里不能再乘 180/π，否则会二次转换成 2000°+ 的错误经纬度。
        /// </para>
        /// </summary>
        private static bool TrySampleKwp(Vector3 worldPos, double universalTime, out Vector3 wind)
        {
            wind = Vector3.zero;

            bool four = _kwpU4 != null && _kwpV4 != null && _kwpW4 != null;
            bool two = _kwpU2 != null && _kwpV2 != null && _kwpW2 != null;
            if (!four && !two)
            {
                return false;
            }

            CelestialBody body = FlightGlobals.currentMainBody;
            if (body == null ||
                !string.Equals(body.bodyName, "Kerbin", StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                double latitude;
                double longitude;
                double altitude;
                body.GetLatLonAlt(
                    new Vector3d(worldPos.x, worldPos.y, worldPos.z),
                    out latitude,
                    out longitude,
                    out altitude);

                if (!WindMath.IsFiniteWind(latitude, longitude, altitude))
                {
                    return false;
                }

                MethodInfo uMethod;
                MethodInfo vMethod;
                MethodInfo wMethod;
                object[] args;
                if (four)
                {
                    // GetLatLonAlt 已经是度，直接交给 KWP（它要的就是度）。
                    uMethod = _kwpU4;
                    vMethod = _kwpV4;
                    wMethod = _kwpW4;
                    args = new object[] { latitude, longitude, altitude, universalTime };
                }
                else
                {
                    // 两参数 weather_api 只认“最后加载站点”的廓线，不能当任意坐标风。
                    uMethod = _kwpU2;
                    vMethod = _kwpV2;
                    wMethod = _kwpW2;
                    args = new object[] { altitude, universalTime };
                }

                double u = Convert.ToDouble(uMethod.Invoke(null, args), CultureInfo.InvariantCulture);
                double v = Convert.ToDouble(vMethod.Invoke(null, args), CultureInfo.InvariantCulture);
                double w = Convert.ToDouble(wMethod.Invoke(null, args), CultureInfo.InvariantCulture);

                if (!WindMath.IsFiniteWind(u, v, w) ||
                    WindMath.IsZeroWind(u, v, w, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                // 这些 API 与 GetLatLonAlt 一样吃“度”。
                Vector3d up = body.GetSurfaceNVector(latitude, longitude).normalized;
                Vector3d basePos = body.GetWorldSurfacePosition(latitude, longitude, altitude);
                Vector3d east = (body.GetWorldSurfacePosition(latitude, longitude + 1e-4, altitude) - basePos).normalized;
                Vector3d north = (body.GetWorldSurfacePosition(latitude + 1e-4, longitude, altitude) - basePos).normalized;

                if (!IsUsableBasis(up) || !IsUsableBasis(east) || !IsUsableBasis(north))
                {
                    return false;
                }

                WindMath.Vec3 world = WindMath.EnuToWorld(
                    u, v, w,
                    new WindMath.Vec3(east.x, east.y, east.z),
                    new WindMath.Vec3(north.x, north.y, north.z),
                    new WindMath.Vec3(up.x, up.y, up.z));

                if (!WindMath.IsFiniteWind(world.x, world.y, world.z) ||
                    Math.Abs(world.x) + Math.Abs(world.y) + Math.Abs(world.z) <= WindMath.ZeroWindEpsilon)
                {
                    return false;
                }

                wind = new Vector3((float)world.x, (float)world.y, (float)world.z);
                _dbgKwpMag = wind.magnitude;   // 诊断：KWP 气候风模长
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _kwpWarned, "KWP", exception);
                return false;
            }
        }

        // ================= P3 NaturalWeather =================

        /// <summary>
        /// NaturalWeather：<c>NaturalWeather.Bridge.Wind(Vessel)</c>，世界空间 m/s。
        /// 只在 NW 的 Weather.On / Push 打开时有非零值，且是**飞行器处**的风。
        /// 正常情况下 P0 Keystone 已覆盖这一层，这里只兜底老版本 Keystone。
        /// </summary>
        private static bool TrySampleNwBridge(out Vector3 wind)
        {
            wind = Vector3.zero;
            if (_nwBridgeWind == null)
            {
                return false;
            }

            Vessel vessel = FlightGlobals.ActiveVessel;
            if (vessel == null)
            {
                return false;
            }

            try
            {
                object result = _nwBridgeWind.Invoke(null, new object[] { vessel });
                if (!(result is Vector3d))
                {
                    return false;
                }

                Vector3d value = (Vector3d)result;
                if (!WindMath.IsFiniteWind(value.x, value.y, value.z) ||
                    WindMath.IsZeroWind(value.x, value.y, value.z, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                wind = new Vector3((float)value.x, (float)value.y, (float)value.z);
                _dbgNwMag = wind.magnitude;    // 诊断：NaturalWeather 原始模长
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _nwWarned, "NaturalWeather", exception);
                return false;
            }
        }

        // ================= P4 Nature's Fury =================

        /// <summary>
        /// Nature's Fury：<c>TornadoBridge.Active(body)</c> 为 true（含 <c>Fresh</c> 30 帧内、
        /// 天体匹配、<c>UseIt</c>）时，用 <c>KSPTornadoWeather.WindNow</c>（含湍流/涡旋的模长）
        /// × <c>TornadoBridge.DirWorld</c>（环境风水平方向）合成世界风。
        /// 注意这是**飞行器处**的风；且只作兜底，绝不与 Keystone/NW 叠加。
        /// </summary>
        private static bool TrySampleNaturesFury(Vector3 worldPos, out Vector3 wind)
        {
            wind = Vector3.zero;
            if (_nfActive == null || _nfWindNow == null || _nfDirWorld == null)
            {
                return false;
            }

            CelestialBody body = FlightGlobals.currentMainBody;
            if (body == null)
            {
                return false;
            }

            try
            {
                // Active 内部已含 Fresh；这里再显式检查一次，防止版本差异。
                if (_nfFresh != null && !(bool)_nfFresh.GetValue(null, null))
                {
                    return false;
                }

                object active = _nfActive.Invoke(null, new object[] { body });
                if (!(active is bool) || !(bool)active)
                {
                    return false;
                }

                object nowObject = _nfWindNow.GetValue(null);
                object dirObject = _nfDirWorld.GetValue(null, null);
                if (!(nowObject is float) || !(dirObject is Vector3))
                {
                    return false;
                }

                float now = (float)nowObject;
                Vector3 dir = (Vector3)dirObject;
                _dbgNfNow = now;               // 诊断：NF 的 WindNow 原始标量
                if (!WindMath.IsFiniteWind(now, 0.0, 0.0) || now <= 0.01f)
                {
                    return false;
                }

                // 有涡旋时（VortexProx > 0.05）改用「绕涡切向 + 朝涡心吸入」的合成方向；
                // NF 的 WindDirWorld 只是环境风方向（不含涡旋），直接用它会让烟朝错误方向飘。
                if (TryGetVortexWind(worldPos, body, now, out wind))
                {
                    bool vortexUsable = WindMath.IsFiniteWind(wind.x, wind.y, wind.z) &&
                                        !WindMath.IsZeroWind(wind.x, wind.y, wind.z, WindMath.ZeroWindEpsilon);
                    if (vortexUsable)
                    {
                        _dbgNfMag = wind.magnitude;   // 诊断：涡旋合成模长
                    }

                    return vortexUsable;
                }

                if (dir.sqrMagnitude < 0.1f)
                {
                    return false;
                }

                Vector3 combined = dir.normalized * now;
                if (!WindMath.IsFiniteWind(combined.x, combined.y, combined.z) ||
                    WindMath.IsZeroWind(combined.x, combined.y, combined.z, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                wind = combined;
                _dbgNfMag = wind.magnitude;    // 诊断：NF 合成（方向后）模长
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _nfWarned, "Nature's Fury", exception);
                return false;
            }
        }

        /// <summary>
        /// 龙卷风涡旋风：NF 的根对象名固定为 "Nature's Fury - storm"（世界位置 ≈ 主涡中心）。
        /// 方向 = 绕涡切向（0.75）+ 朝涡心径向吸入（0.55）；强度 = WindNow × clamp(VortexProx×1.5)。
        /// 拿不到根对象/距离太远时返回 false，退回环境风。
        /// </summary>
        private static bool TryGetVortexWind(Vector3 worldPos, CelestialBody body, float windNow, out Vector3 wind)
        {
            wind = Vector3.zero;
            if (_nfVortexProx == null)
            {
                return false;
            }

            float prox;
            try
            {
                prox = (float)_nfVortexProx.GetValue(null);
            }
            catch
            {
                return false;
            }

            if (prox < 0.05f)
            {
                return false;
            }

            if (_nfVortexRoot == null && Time.realtimeSinceStartup >= _nfVortexRootAt)
            {
                _nfVortexRootAt = Time.realtimeSinceStartup + 2f;
                _nfVortexRoot = GameObject.Find(NfVortexRootName);
            }

            if (_nfVortexRoot == null)
            {
                return false;
            }

            Vector3 bodyPos = (Vector3)body.position;
            Vector3 up = (worldPos - bodyPos).normalized;
            Vector3 center = _nfVortexRoot.transform.position;
            Vector3 toVortex = center - worldPos;
            toVortex -= up * Vector3.Dot(toVortex, up);
            float horizontal = toVortex.magnitude;
            if (horizontal < 1f || horizontal > 8000f)
            {
                return false;
            }

            Vector3 radialIn = -(toVortex / horizontal);
            Vector3 tangent = Vector3.Cross(up, radialIn);
            if (tangent.sqrMagnitude < 1e-4f)
            {
                return false;
            }

            tangent = tangent.normalized;
            Vector3 direction = (tangent * 0.75f + radialIn * 0.55f).normalized;
            float strength = Mathf.Clamp(windNow * Mathf.Clamp01(prox * 1.5f), 0f, 90f);
            if (strength < 0.5f)
            {
                return false;
            }

            wind = direction * strength;
            return true;
        }

        // ================= P5 VEFX =================

        /// <summary>
        /// VEFX 路径：反射读取 <c>VolumetricExplosions.Sources.Wind</c>
        /// （<c>Func&lt;Vector3d, double, Breeze&gt;</c>）并取 <c>Breeze.wind</c>。
        /// 保留原有实现。
        /// </summary>
        private static bool TrySampleVefx(Vector3 worldPos, double universalTime, out Vector3 wind)
        {
            wind = Vector3.zero;

            if (_vefxWindField == null || _breezeWindField == null)
            {
                return false;
            }

            try
            {
                // 委托只在首次非空时缓存；VEFX 可能晚于本 mod 接线，所以缓存为空时仍读字段。
                Delegate breeze = _vefxDelegate;
                if (breeze == null)
                {
                    breeze = _vefxWindField.GetValue(null) as Delegate;
                    if (breeze == null)
                    {
                        return false;
                    }

                    _vefxDelegate = breeze;
                }

                object result = breeze.DynamicInvoke(new object[]
                {
                    new Vector3d(worldPos.x, worldPos.y, worldPos.z),
                    universalTime
                });

                if (result == null)
                {
                    return false;
                }

                object value = _breezeWindField.GetValue(result);
                if (!(value is Vector3d))
                {
                    return false;
                }

                Vector3d vector = (Vector3d)value;
                if (!WindMath.IsFiniteWind(vector.x, vector.y, vector.z) ||
                    WindMath.IsZeroWind(vector.x, vector.y, vector.z, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                wind = new Vector3((float)vector.x, (float)vector.y, (float)vector.z);
                return true;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _vefxWarned, "VEFX", exception);
                return false;
            }
        }

        // ================= 解析（只做一次） =================

        private static void Resolve()
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;
            ResolveKeystone();
            ResolveFar();
            ResolveKwp();
            ResolveNwBridge();
            ResolveNaturesFury();
            ResolveVefx();
        }

        private static void ResolveKeystone()
        {
            try
            {
                Type type = FindType(KeystoneTypeName);
                if (type == null)
                {
                    return;
                }

                _keystoneWind = type.GetMethod(
                    "Wind",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(CelestialBody), typeof(Vector3d), typeof(double) },
                    null);
                _keystoneThere = type.GetProperty("There", BindingFlags.Public | BindingFlags.Static);
            }
            catch (Exception exception)
            {
                WarnOnce(ref _keystoneWarned, "Keystone", exception);
            }
        }

        private static void ResolveFar()
        {
            try
            {
                Type type = FindType(FarTypeName);
                if (type == null)
                {
                    return;
                }

                _farGetWind = type.GetMethod(
                    "GetWind",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(CelestialBody), typeof(Part), typeof(Vector3) },
                    null);
            }
            catch (Exception exception)
            {
                WarnOnce(ref _farWarned, "FAR", exception);
            }
        }

        private static void ResolveKwp()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

                // 四参数在 climate_api（KWP 真正的按经纬度风）；先找它。
                Type climate = FindType(KwpClimateTypeName);
                if (climate != null)
                {
                    Type[] four = { typeof(double), typeof(double), typeof(double), typeof(double) };
                    MethodInfo u = climate.GetMethod("uwind", flags, null, four, null);
                    MethodInfo v = climate.GetMethod("vwind", flags, null, four, null);
                    MethodInfo w = climate.GetMethod("zwind", flags, null, four, null);
                    if (u != null && v != null && w != null)
                    {
                        _kwpU4 = u;
                        _kwpV4 = v;
                        _kwpW4 = w;
                    }
                }

                // 四参数缺失时才退化到 weather_api 的两参数（站点廓线近似）。
                if (_kwpU4 == null)
                {
                    Type weather = FindType(KwpWeatherTypeName);
                    if (weather != null)
                    {
                        Type[] two = { typeof(double), typeof(double) };
                        MethodInfo u = weather.GetMethod("uwind", flags, null, two, null);
                        MethodInfo v = weather.GetMethod("vwind", flags, null, two, null);
                        MethodInfo w = weather.GetMethod("zwind", flags, null, two, null);
                        if (u != null && v != null && w != null)
                        {
                            _kwpU2 = u;
                            _kwpV2 = v;
                            _kwpW2 = w;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                WarnOnce(ref _kwpWarned, "KWP", exception);
            }
        }

        private static void ResolveNwBridge()
        {
            try
            {
                Type type = FindType(NwBridgeTypeName);
                if (type == null)
                {
                    return;
                }

                _nwBridgeWind = type.GetMethod(
                    "Wind",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(Vessel) },
                    null);
            }
            catch (Exception exception)
            {
                WarnOnce(ref _nwWarned, "NaturalWeather", exception);
            }
        }

        private static void ResolveNaturesFury()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;

                Type bridge = FindType(NfBridgeTypeName);
                if (bridge == null)
                {
                    // 旧版/其它分支可能放在全局命名空间。
                    bridge = FindType(NfBridgeLegacyTypeName);
                }

                if (bridge != null)
                {
                    _nfActive = bridge.GetMethod(
                        "Active",
                        flags,
                        null,
                        new[] { typeof(CelestialBody) },
                        null);
                    _nfDirWorld = bridge.GetProperty("DirWorld", flags);
                }

                Type weather = FindType(NfWeatherTypeName);
                if (weather != null)
                {
                    _nfWindNow = weather.GetField("WindNow", flags);
                    _nfFresh = weather.GetProperty("Fresh", flags);
                    _nfVortexProx = weather.GetField("VortexProx", flags);
                }
            }
            catch (Exception exception)
            {
                WarnOnce(ref _nfWarned, "Nature's Fury", exception);
            }
        }

        private static void ResolveVefx()
        {
            try
            {
                Type sources = FindType(VefxSourcesTypeName);
                if (sources == null)
                {
                    return;
                }

                FieldInfo windField = sources.GetField(VefxWindFieldName, BindingFlags.Public | BindingFlags.Static);
                if (windField == null)
                {
                    return;
                }

                // 委托类型是 Func<Vector3d, double, Breeze>，最后一个泛型参数就是 Breeze；
                // 万一 VEFX 换成了自定义委托，再从 Sources 的嵌套类型里找 Breeze。
                Type breezeType = null;
                Type[] arguments = windField.FieldType.GetGenericArguments();
                if (arguments.Length > 0)
                {
                    breezeType = arguments[arguments.Length - 1];
                }

                if (breezeType == null)
                {
                    breezeType = sources.GetNestedType("Breeze", BindingFlags.Public);
                }

                if (breezeType == null)
                {
                    return;
                }

                FieldInfo breezeWindField = breezeType.GetField(
                    BreezeWindFieldName,
                    BindingFlags.Public | BindingFlags.Instance);

                if (breezeWindField == null)
                {
                    return;
                }

                _vefxWindField = windField;
                _breezeWindField = breezeWindField;
            }
            catch (Exception exception)
            {
                WarnOnce(ref _vefxWarned, "VEFX", exception);
            }
        }

        private static Type FindType(string fullName)
        {
            try
            {
                // KSP 已加载程序集优先（mod 程序集都在这里注册）。
                foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
                {
                    if (loaded == null || loaded.assembly == null)
                    {
                        continue;
                    }

                    Type type = loaded.assembly.GetType(fullName, false);
                    if (type != null)
                    {
                        return type;
                    }
                }
            }
            catch (Exception)
            {
                // AssemblyLoader 尚未初始化时退回 AppDomain 扫描。
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        private static bool IsUsableBasis(Vector3d vector)
        {
            return WindMath.IsFiniteWind(vector.x, vector.y, vector.z) &&
                   vector.sqrMagnitude > 1e-12;
        }

        /// <summary>数值保护：NaN/Infinity 回落默认风；模长截到 <see cref="WindMath.MaxWindSpeed"/>。</summary>
        private static Vector3 Sanitize(Vector3 wind)
        {
            if (!WindMath.IsFiniteWind(wind.x, wind.y, wind.z))
            {
                return DefaultWind;
            }

            WindMath.Vec3 safe = WindMath.Sanitize(
                wind.x, wind.y, wind.z, WindMath.MaxWindSpeed);
            return new Vector3((float)safe.x, (float)safe.y, (float)safe.z);
        }

        /// <summary>首次命中与来源变化时各打印一次，便于游戏内确认走了哪一级。</summary>
        private static void LogSource(string source, Vector3 wind)
        {
            if (_hasLoggedSource && string.Equals(_lastSource, source, StringComparison.Ordinal))
            {
                return;
            }

            _hasLoggedSource = true;
            _lastSource = source;
            Debug.Log("[RescueSmoke] wind source: " + source + " wind=(" +
                      wind.x.ToString("F2", CultureInfo.InvariantCulture) + ", " +
                      wind.y.ToString("F2", CultureInfo.InvariantCulture) + ", " +
                      wind.z.ToString("F2", CultureInfo.InvariantCulture) + ")");
        }

        /// <summary>
        /// 风尺度对账诊断（2026-12-05）：每 <see cref="WindDbgSeconds"/> 秒至多一行，把「选中的源/幅值」
        /// 与各层原始读数并排打出来，用于定位「我方 60 m/s vs WindUnifier HUD 4.2 m/s」这类尺度差。
        /// 纯读取，不改变风值；只有这一行字符串在 10 s 节拍上分配。
        /// 行格式（`nf` 槽写成 `WindNow|合成模长`）：
        /// <c>[RescueSmoke][winddbg] src=&lt;name&gt; |v|=&lt;mag&gt; v=(x,y,z) nw=&lt;mag|n/a&gt;
        /// nf=&lt;WindNow|n/a&gt;|&lt;合成模长|n/a&gt; kwp=&lt;mag|n/a&gt; active=&lt;True|False&gt;</c>
        /// </summary>
        private static void LogWindDebug(string source, Vector3 wind)
        {
            float now = Time.realtimeSinceStartup;
            if (now < _windDbgNext)
            {
                return;
            }

            _windDbgNext = now + WindDbgSeconds;
            string src = source ?? "unknown";
            if (string.Equals(src, "windunifier", StringComparison.Ordinal))
            {
                src = "windunifier(" + _dbgWuMethod + ")";
            }

            Debug.Log("[RescueSmoke][winddbg] src=" + src +
                      " |v|=" + wind.magnitude.ToString("F2", CultureInfo.InvariantCulture) +
                      " v=(" + wind.x.ToString("F2", CultureInfo.InvariantCulture) + "," +
                      wind.y.ToString("F2", CultureInfo.InvariantCulture) + "," +
                      wind.z.ToString("F2", CultureInfo.InvariantCulture) + ")" +
                      " nw=" + DbgValue(_dbgNwMag) +
                      " nf=" + DbgValue(_dbgNfNow) + "|" + DbgValue(_dbgNfMag) +
                      " kwp=" + DbgValue(_dbgKwpMag) +
                      " active=" + (_dbgWuActive ? "True" : "False"));
        }

        /// <summary>诊断槽格式化：&lt;0 或非有限视作「本拍未取到」→ n/a。</summary>
        private static string DbgValue(float value)
        {
            if (value < 0f || float.IsNaN(value) || float.IsInfinity(value))
            {
                return "n/a";
            }

            return value.ToString("F2", CultureInfo.InvariantCulture);
        }

        private static void WarnOnce(ref bool warned, string source, Exception exception)
        {
            if (warned)
            {
                return;
            }

            warned = true;
            Debug.LogWarning("[RescueSmoke] " + source +
                             " wind unavailable, falling back: " +
                             exception.GetType().Name + ": " + exception.Message);
        }
    }
}
