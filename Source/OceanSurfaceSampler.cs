using System;
using System.Reflection;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 通用动态海面高度采样器（零硬依赖，纯反射自适应 + 物理兜底）：
    /// 1) 优先适配 OceanWaves（Nature's Fury 动态海浪：WaveField.HeightAt）；
    /// 2) 次优先适配 Scatterer 动态海面（若存在 CPU 波高查询接口）；
    /// 3) 通用兜底：当小绿人/载具处于落水状态（vessel.Splashed &amp;&amp; submergedPortion &gt; 0.05）且
    ///    未知海水 Mod 改变了海平面高度时，自动按浸水线推算当地海面高度；
    /// 4) 默认回落原版海平面 0.0 m。
    /// </summary>
    public static class OceanSurfaceSampler
    {
        private const float CacheSeconds = 0.08f;
        private const float RescanSeconds = 4.0f;

        private static bool _owScanned;
        private static Type _owRendererType;
        private static FieldInfo _owUploadedField;
        private static FieldInfo _owRbField;
        private static MethodInfo _owHeightAt3;
        private static UnityEngine.Object _owRendererInst;
        private static float _owNextFindTime;
        private static bool _owWarned;

        private static bool _scScanned;
        private static Type _scCoreType;
        private static PropertyInfo _scInstanceProp;
        private static FieldInfo _scInstanceField;
        private static MethodInfo _scGetWaveHeight;
        private static bool _scWarned;

        private static float _cacheTime = -999f;
        private static double _cacheSurfaceAlt;
        private static string _lastSource = "stock";

        public static string LastSource
        {
            get { return _lastSource ?? "stock"; }
        }

        /// <summary>
        /// 采样当前位置相对原版海平面（0.0 m）的实时动态水面海拔（单位：米）。
        /// 任何异常或无海洋星球时安全返回 0.0。
        /// </summary>
        public static double SampleSurfaceAltitude(CelestialBody body, Vector3 worldPos, double ut, Part ownerPart)
        {
            if (body == null || !body.ocean)
            {
                _lastSource = "none";
                return 0.0;
            }

            float now = Time.realtimeSinceStartup;
            if (now - _cacheTime < CacheSeconds)
            {
                return _cacheSurfaceAlt;
            }

            double surfaceAlt = 0.0;
            string source = "stock";

            if (TrySampleOceanWaves(worldPos, ut, out surfaceAlt))
            {
                source = "oceanwaves";
            }
            else if (TrySampleScatterer(worldPos, ut, out surfaceAlt))
            {
                source = "scatterer";
            }
            else if (TrySampleFromBuoyancyFallback(body, ownerPart, out surfaceAlt))
            {
                source = "buoyancy";
            }

            if (double.IsNaN(surfaceAlt) || double.IsInfinity(surfaceAlt))
            {
                surfaceAlt = 0.0;
                source = "stock";
            }
            else
            {
                surfaceAlt = Math.Max(-30.0, Math.Min(30.0, surfaceAlt));
            }

            _cacheTime = now;
            _cacheSurfaceAlt = surfaceAlt;
            _lastSource = source;
            return surfaceAlt;
        }

        private static bool TrySampleOceanWaves(Vector3 worldPos, double ut, out double surfaceAlt)
        {
            surfaceAlt = 0.0;

            if (!_owScanned)
            {
                _owScanned = true;
                _owRendererType = FindType("OceanWaves.OceanRenderer");
                if (_owRendererType != null)
                {
                    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    _owUploadedField = _owRendererType.GetField("uploadedField", flags);
                    _owRbField = _owRendererType.GetField("rbField", flags);

                    Type wfType = FindType("OceanWaves.WaveField");
                    if (wfType != null)
                    {
                        MethodInfo[] methods = wfType.GetMethods(BindingFlags.Public | BindingFlags.Instance);
                        for (int i = 0; i < methods.Length; i++)
                        {
                            if (methods[i].Name != "HeightAt") continue;
                            ParameterInfo[] ps = methods[i].GetParameters();
                            if (ps.Length == 3 &&
                                ps[0].ParameterType == typeof(Vector3d) &&
                                ps[1].ParameterType == typeof(double))
                            {
                                _owHeightAt3 = methods[i];
                                break;
                            }
                        }
                    }
                }
            }

            if (_owRendererType == null || _owHeightAt3 == null)
            {
                return false;
            }

            try
            {
                if (_owRendererInst == null && Time.realtimeSinceStartup >= _owNextFindTime)
                {
                    _owNextFindTime = Time.realtimeSinceStartup + RescanSeconds;
                    _owRendererInst = UnityEngine.Object.FindObjectOfType(_owRendererType);
                }

                if (_owRendererInst == null)
                {
                    return false;
                }

                object field = _owUploadedField != null ? _owUploadedField.GetValue(_owRendererInst) : null;
                if (field == null && _owRbField != null)
                {
                    field = _owRbField.GetValue(_owRendererInst);
                }
                if (field == null)
                {
                    return false;
                }

                object[] args = new object[] { (Vector3d)worldPos, ut, Vector3d.zero };
                object res = _owHeightAt3.Invoke(field, args);
                if (res is double h && !double.IsNaN(h) && !double.IsInfinity(h))
                {
                    surfaceAlt = h;
                    return true;
                }
            }
            catch (Exception e)
            {
                if (!_owWarned)
                {
                    _owWarned = true;
                    Debug.LogWarning("[RescueSmoke] OceanWaves height sample failed: " + e.Message);
                }
                _owRendererInst = null;
            }

            return false;
        }

        private static bool TrySampleScatterer(Vector3 worldPos, double ut, out double surfaceAlt)
        {
            surfaceAlt = 0.0;
            if (!_scScanned)
            {
                _scScanned = true;
                _scCoreType = FindType("Scatterer.Scatterer") ?? FindType("Scatterer.Core");
                if (_scCoreType != null)
                {
                    const BindingFlags sFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    _scInstanceProp = _scCoreType.GetProperty("Instance", sFlags);
                    _scInstanceField = _scCoreType.GetField("Instance", sFlags) ?? _scCoreType.GetField("instance", sFlags);
                    _scGetWaveHeight = _scCoreType.GetMethod("GetWaveHeight", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
                }
            }

            if (_scCoreType == null || _scGetWaveHeight == null)
            {
                return false;
            }

            try
            {
                object inst = null;
                if (!_scGetWaveHeight.IsStatic)
                {
                    if (_scInstanceProp != null) inst = _scInstanceProp.GetValue(null, null);
                    else if (_scInstanceField != null) inst = _scInstanceField.GetValue(null);
                    if (inst == null) return false;
                }

                ParameterInfo[] ps = _scGetWaveHeight.GetParameters();
                object res = null;
                if (ps.Length == 1 && ps[0].ParameterType == typeof(Vector3))
                {
                    res = _scGetWaveHeight.Invoke(inst, new object[] { worldPos });
                }
                else if (ps.Length == 1 && ps[0].ParameterType == typeof(Vector3d))
                {
                    res = _scGetWaveHeight.Invoke(inst, new object[] { (Vector3d)worldPos });
                }

                if (res is float hf && !float.IsNaN(hf) && !float.IsInfinity(hf))
                {
                    surfaceAlt = hf;
                    return true;
                }
                if (res is double hd && !double.IsNaN(hd) && !double.IsInfinity(hd))
                {
                    surfaceAlt = hd;
                    return true;
                }
            }
            catch (Exception e)
            {
                if (!_scWarned)
                {
                    _scWarned = true;
                    Debug.LogWarning("[RescueSmoke] Scatterer height sample failed: " + e.Message);
                }
            }

            return false;
        }

        /// <summary>
        /// 通用物理兜底：当未知动态海水 Mod 修改了水面高度且载具/小绿人正漂浮在水面时，
        /// 利用 KSP 浮力浸水比例（submergedPortion）反推当前局部水面高度。
        /// </summary>
        private static bool TrySampleFromBuoyancyFallback(CelestialBody body, Part part, out double surfaceAlt)
        {
            surfaceAlt = 0.0;
            if (part == null || part.vessel == null) return false;
            if (!part.vessel.Splashed) return false;

            double sub = part.submergedPortion;
            if (sub <= 0.05 || sub >= 0.995) return false;

            double partAlt = FlightGlobals.getAltitudeAtPos((Vector3d)part.transform.position, body);
            if (Math.Abs(partAlt) > 15.0) return false;

            // 仅当浸水线明显偏离原版 0.0 m（说明第三方海水 Mod 抬高或压低了海面）时才启用估算值
            double estSurface = partAlt + (sub - 0.5) * 0.85;
            if (Math.Abs(estSurface) > 0.25)
            {
                surfaceAlt = estSurface;
                return true;
            }
            return false;
        }

        private static Type FindType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Type t = assemblies[i].GetType(fullName, false);
                    if (t != null) return t;
                }
                catch
                {
                }
            }
            return null;
        }
    }
}
