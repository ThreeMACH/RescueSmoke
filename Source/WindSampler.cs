using System;
using System.Reflection;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 风场采样：KWP（KerbalWeatherProject）气候学风优先，其次软反射 VEFX
    /// （<c>VolumetricExplosions.Sources.Wind</c>），都不可用时返回 <see cref="DefaultWind"/>。
    /// 采样结果静态缓存 0.5 s / 50 m，8 团烟柱共用，避免每帧反射。
    /// 不编译期依赖 KWP / VEFX 程序集，未安装时照常工作。
    /// </summary>
    public static class WindSampler
    {
        /// <summary>默认轻风 (m/s)：KWP 与 VEFX 都不可用时的退化值。</summary>
        public static readonly Vector3 DefaultWind = new Vector3(
            WindMath.DefaultWindX,
            WindMath.DefaultWindY,
            WindMath.DefaultWindZ);

        /// <summary>风速上限（m/s）：外部风场给出荒谬值时截断，避免烟被吹飞。</summary>
        private const float MaxWindSpeed = 15f;

        /// <summary>缓存有效期（秒）。</summary>
        private const float CacheSeconds = 0.5f;

        /// <summary>位置移动超过该距离（米）时强制重采样。</summary>
        private const float CachePositionMeters = 50f;

        private const string KwpTypeName = "KerbalWeatherProject.weather_api";
        private const string KwpUName = "uwind";
        private const string KwpVName = "vwind";
        private const string KwpWName = "zwind";

        private const string SourcesTypeName = "VolumetricExplosions.Sources";
        private const string WindFieldName = "Wind";
        private const string BreezeWindFieldName = "wind";

        /// <summary>KWP 类型/方法是否已扫描；失败结果也缓存。</summary>
        private static bool _kwpScanned;

        /// <summary>KWP 的 u/v/w 方法；4 参数重载优先，否则使用 2 参数（altitude, ut）。</summary>
        private static MethodInfo _kwpU;
        private static MethodInfo _kwpV;
        private static MethodInfo _kwpW;

        /// <summary>true = 方法接收 (lat, lon, alt, ut)；false = 接收 (alt, ut)。</summary>
        private static bool _kwpFourArgs;

        /// <summary>KWP 调用异常只警告一次，避免每帧刷日志。</summary>
        private static bool _kwpWarned;

        /// <summary>是否已经扫过一遍 VEFX 程序集。</summary>
        private static bool _vefxScanned;

        /// <summary>解析成功后的 VEFX 风场委托（缓存）；未接线时为 null。</summary>
        private static Delegate _windDelegate;

        /// <summary>VEFX 的 <c>Sources.Wind</c> 静态字段；不可用时为 null。</summary>
        private static FieldInfo _windField;

        /// <summary><c>Breeze.wind</c> 实例字段；不可用时为 null。</summary>
        private static FieldInfo _breezeWindField;

        /// <summary>VEFX 调用异常只警告一次。</summary>
        private static bool _vefxWarned;

        private static bool _hasCache;
        private static Vector3 _cachePosition;
        private static float _cacheRealtime;
        private static Vector3 _cacheWind;

        /// <summary>
        /// 采样 <paramref name="worldPos"/> 处、<paramref name="universalTime"/> 时刻的风速（米/秒）。
        /// 优先级 KWP → VEFX → <see cref="DefaultWind"/>；任何异常都退化，不向调用方抛。
        /// </summary>
        public static Vector3 Sample(Vector3 worldPos, double universalTime)
        {
            if (_hasCache &&
                Time.realtimeSinceStartup - _cacheRealtime < CacheSeconds &&
                (worldPos - _cachePosition).sqrMagnitude <= CachePositionMeters * CachePositionMeters)
            {
                return _cacheWind;
            }

            Vector3 wind;
            try
            {
                if (TrySampleKwp(worldPos, universalTime, out wind) ||
                    TrySampleVefx(worldPos, universalTime, out wind))
                {
                    wind = Sanitize(wind);
                }
                else
                {
                    wind = DefaultWind;
                }
            }
            catch (Exception)
            {
                // 反射/坐标转换的任何失败都不能影响烟柱渲染。
                wind = DefaultWind;
            }

            _hasCache = true;
            _cachePosition = worldPos;
            _cacheRealtime = Time.realtimeSinceStartup;
            _cacheWind = wind;
            return wind;
        }

        /// <summary>
        /// KWP 路径。实际安装的 KWP 0.7.x 公开的是 <c>uwind(altitude, ut)</c>（按气候站点加载的数据），
        /// 因此同时兼容任务说明中的 <c>uwind(lat, lon, alt, ut)</c> 四参数版本：
        /// 四参数存在时传真实经纬度；否则退回两参数。
        /// 三分量都接近 0（数据未加载/未启用）时返回 false，交给 VEFX。
        /// </summary>
        private static bool TrySampleKwp(Vector3 worldPos, double universalTime, out Vector3 wind)
        {
            wind = Vector3.zero;

            try
            {
                if (!ResolveKwp())
                {
                    return false;
                }

                CelestialBody body = FlightGlobals.currentMainBody;
                if (body == null)
                {
                    return false;
                }

                double lat;
                double lon;
                double alt;
                body.GetLatLonAlt(new Vector3d(worldPos.x, worldPos.y, worldPos.z), out lat, out lon, out alt);
                if (!IsFinite(lat) || !IsFinite(lon) || !IsFinite(alt))
                {
                    return false;
                }

                object[] args = _kwpFourArgs
                    ? new object[] { lat, lon, alt, universalTime }
                    : new object[] { alt, universalTime };
                double u = (double)_kwpU.Invoke(null, args);
                double v = (double)_kwpV.Invoke(null, args);
                double w = (double)_kwpW.Invoke(null, args);

                if (!IsFinite(u) || !IsFinite(v) || !IsFinite(w) ||
                    WindMath.IsZeroWind(u, v, w, WindMath.ZeroWindEpsilon))
                {
                    return false;
                }

                Vector3d up = body.GetSurfaceNVector(lat, lon).normalized;
                Vector3d basePos = body.GetWorldSurfacePosition(lat, lon, 0.0);
                Vector3d east = (body.GetWorldSurfacePosition(lat, lon + 1e-4, 0.0) - basePos).normalized;
                Vector3d north = (body.GetWorldSurfacePosition(lat + 1e-4, lon, 0.0) - basePos).normalized;

                if (!IsUsableBasis(up) || !IsUsableBasis(east) || !IsUsableBasis(north))
                {
                    return false;
                }

                WindMath.Vec3 world = WindMath.EnuToWorld(
                    u, v, w,
                    new WindMath.Vec3(east.x, east.y, east.z),
                    new WindMath.Vec3(north.x, north.y, north.z),
                    new WindMath.Vec3(up.x, up.y, up.z));

                wind = new Vector3((float)world.x, (float)world.y, (float)world.z);
                return true;
            }
            catch (Exception exception)
            {
                // 坐标转换/反射任何一步失败都交给 VEFX，而不是直接吞成默认风。
                WarnKwpOnce(exception);
                return false;
            }
        }

        /// <summary>
        /// VEFX 路径：反射读取 <c>VolumetricExplosions.Sources.Wind</c>
        /// （<c>Func&lt;Vector3d, double, Breeze&gt;</c>）并取 <c>Breeze.wind</c>。
        /// </summary>
        private static bool TrySampleVefx(Vector3 worldPos, double universalTime, out Vector3 wind)
        {
            wind = Vector3.zero;

            if (!ResolveVefx())
            {
                return false;
            }

            try
            {
                // 委托只在首次非空时缓存；VEFX 可能晚于本 mod 接线，所以缓存为空时仍读字段。
                Delegate breeze = _windDelegate;
                if (breeze == null)
                {
                    breeze = _windField.GetValue(null) as Delegate;
                    if (breeze == null)
                    {
                        return false;
                    }

                    _windDelegate = breeze;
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
                wind = new Vector3((float)vector.x, (float)vector.y, (float)vector.z);
                return true;
            }
            catch (Exception exception)
            {
                WarnVefxOnce(exception);
                return false;
            }
        }

        /// <summary>
        /// 解析并缓存 KWP 的 u/v/w 方法。只扫描一次；4 参数重载优先，其次 2 参数。
        /// </summary>
        private static bool ResolveKwp()
        {
            if (_kwpScanned)
            {
                return _kwpU != null && _kwpV != null && _kwpW != null;
            }

            _kwpScanned = true;

            try
            {
                Type type = FindType(KwpTypeName);
                if (type == null)
                {
                    return false;
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                Type[] four = { typeof(double), typeof(double), typeof(double), typeof(double) };
                MethodInfo u = type.GetMethod(KwpUName, flags, null, four, null);
                MethodInfo v = type.GetMethod(KwpVName, flags, null, four, null);
                MethodInfo w = type.GetMethod(KwpWName, flags, null, four, null);

                if (u != null && v != null && w != null)
                {
                    _kwpFourArgs = true;
                    _kwpU = u;
                    _kwpV = v;
                    _kwpW = w;
                    return true;
                }

                Type[] two = { typeof(double), typeof(double) };
                u = type.GetMethod(KwpUName, flags, null, two, null);
                v = type.GetMethod(KwpVName, flags, null, two, null);
                w = type.GetMethod(KwpWName, flags, null, two, null);

                if (u != null && v != null && w != null)
                {
                    _kwpFourArgs = false;
                    _kwpU = u;
                    _kwpV = v;
                    _kwpW = w;
                    return true;
                }

                return false;
            }
            catch (Exception exception)
            {
                WarnKwpOnce(exception);
                return false;
            }
        }

        /// <summary>
        /// 解析并缓存 VEFX 的 <c>Sources.Wind</c> 字段与 <c>Breeze.wind</c> 字段。
        /// 只扫一次程序集；失败结果同样缓存。
        /// </summary>
        private static bool ResolveVefx()
        {
            if (_vefxScanned)
            {
                return _windField != null && _breezeWindField != null;
            }

            _vefxScanned = true;

            try
            {
                Type sources = FindType(SourcesTypeName);
                if (sources == null)
                {
                    return false;
                }

                FieldInfo windField = sources.GetField(WindFieldName, BindingFlags.Public | BindingFlags.Static);
                if (windField == null)
                {
                    return false;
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
                    return false;
                }

                FieldInfo breezeWindField = breezeType.GetField(
                    BreezeWindFieldName,
                    BindingFlags.Public | BindingFlags.Instance);

                if (breezeWindField == null)
                {
                    return false;
                }

                _windField = windField;
                _breezeWindField = breezeWindField;
                return true;
            }
            catch (Exception exception)
            {
                WarnVefxOnce(exception);
                return false;
            }
        }

        private static Type FindType(string fullName)
        {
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

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsUsableBasis(Vector3d vector)
        {
            return IsFinite(vector.x) && IsFinite(vector.y) && IsFinite(vector.z) &&
                   vector.sqrMagnitude > 1e-12;
        }

        private static void WarnKwpOnce(Exception exception)
        {
            if (_kwpWarned)
            {
                return;
            }

            _kwpWarned = true;
            Debug.LogWarning("[RescueSmoke] KWP wind unavailable, falling back to VEFX/default: " +
                             exception.GetType().Name + ": " + exception.Message);
        }

        private static void WarnVefxOnce(Exception exception)
        {
            if (_vefxWarned)
            {
                return;
            }

            _vefxWarned = true;
            Debug.LogWarning("[RescueSmoke] VEFX wind unavailable, falling back to default: " +
                             exception.GetType().Name + ": " + exception.Message);
        }

        /// <summary>过滤 NaN/Infinity，并把风速截断到 <see cref="MaxWindSpeed"/>。</summary>
        private static Vector3 Sanitize(Vector3 wind)
        {
            if (float.IsNaN(wind.x) || float.IsNaN(wind.y) || float.IsNaN(wind.z) ||
                float.IsInfinity(wind.x) || float.IsInfinity(wind.y) || float.IsInfinity(wind.z))
            {
                return DefaultWind;
            }

            float magnitude = wind.magnitude;
            if (magnitude > MaxWindSpeed)
            {
                return wind * (MaxWindSpeed / magnitude);
            }

            return wind;
        }
    }
}
