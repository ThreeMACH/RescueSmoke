using System;
using System.Reflection;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 风场采样：软反射 VEFX（<c>VolumetricExplosions</c>）的
    /// <c>Sources.Wind</c> 委托（<c>Func&lt;Vector3d, double, Breeze&gt;</c>，
    /// <c>Breeze { Vector3d wind; float gusts; }</c>），与 VEFX / RocketSmoke 共用同一套风场。
    /// 反射结果静态缓存（找不到类型只扫一次程序集，不每帧重扫）；
    /// VEFX 不存在、委托未接线或调用抛异常时返回设计 §5.5 的默认风。
    /// 不编译期依赖 VEFX 程序集，未装 VEFX 时本类照常工作。
    /// </summary>
    public static class WindSampler
    {
        /// <summary>默认风 (m/s)：设计 §5.5 规定的退化值。</summary>
        public static readonly Vector3 DefaultWind = new Vector3(0.6f, 0f, 0.35f);

        /// <summary>风速上限（m/s）：外部风场给出荒谬值时截断，避免烟被吹飞。</summary>
        private const float MaxWindSpeed = 40f;

        private const string SourcesTypeName = "VolumetricExplosions.Sources";
        private const string WindFieldName = "Wind";
        private const string BreezeWindFieldName = "wind";

        /// <summary>是否已经扫过一遍程序集；扫描结果（含失败）会缓存。</summary>
        private static bool _scanned;

        /// <summary>解析成功后的 VEFX 风场委托（缓存，避免每帧从字段重读 + 减少反射）；未接线时为 null。</summary>
        private static Delegate _windDelegate;

        /// <summary>VEFX 的 <c>Sources.Wind</c> 静态字段；不可用时为 null。</summary>
        private static FieldInfo _windField;

        /// <summary><c>Breeze.wind</c> 实例字段；不可用时为 null。</summary>
        private static FieldInfo _breezeWindField;

        /// <summary>
        /// 采样 <paramref name="worldPos"/> 处、<paramref name="universalTime"/> 时刻的风速（米/秒）。
        /// 任何异常都退化为 <see cref="DefaultWind"/>，不向调用方抛。
        /// </summary>
        public static Vector3 Sample(Vector3 worldPos, double universalTime)
        {
            try
            {
                if (!Resolve())
                {
                    return DefaultWind;
                }

                // 委托只在首次非空时缓存；VEFX 可能晚于本 mod 接线，所以缓存为空时仍读字段。
                Delegate breeze = _windDelegate;
                if (breeze == null)
                {
                    breeze = _windField.GetValue(null) as Delegate;
                    if (breeze == null)
                    {
                        // VEFX 在场但尚未接线（Sources.Wind 还没赋值）：退化为默认风。
                        return DefaultWind;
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
                    return DefaultWind;
                }

                object wind = _breezeWindField.GetValue(result);
                if (!(wind is Vector3d))
                {
                    return DefaultWind;
                }

                Vector3d vector = (Vector3d)wind;
                return Sanitize(new Vector3((float)vector.x, (float)vector.y, (float)vector.z));
            }
            catch (Exception)
            {
                return DefaultWind;
            }
        }

        /// <summary>
        /// 解析并缓存 VEFX 的 <c>Sources.Wind</c> 字段与 <c>Breeze.wind</c> 字段。
        /// 只扫一次程序集；失败结果同样缓存（返回 false 且字段保持 null）。
        /// </summary>
        private static bool Resolve()
        {
            if (_scanned)
            {
                return _windField != null && _breezeWindField != null;
            }

            _scanned = true;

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
