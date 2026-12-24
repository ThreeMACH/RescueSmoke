// Rescue Smoke V5.2 — Half-Resolution Continuous Plume 3D-Noise Raymarch + Bilateral Upsample
// True volumetric rendering from 0.1m up to 3.6km (no flat LineRenderer ribbon replacement!).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    public class V5ImageEffect : MonoBehaviour
    {
        public V5Display display;

        private void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (display != null && display.HandleOnRender(src, dst))
                return;
            Graphics.Blit(src, dst);
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class V5Display : MonoBehaviour
    {
        private const int MaxNodes = 40;
        private const int Noise3DSize = 64;

        private Camera _cam;
        private V5ImageEffect _fx;
        private DepthTextureMode _origDepthMode;
        private bool _depthChanged;

        private AssetBundle _bundle;
        private Material _raymarchMat;
        private Material _upsampleMat;
        private Material _depthCopyMat;
        private Texture3D _noise3D;
        private Texture2D _blueNoise;

        private RenderTexture _halfSmokeRT;
        private RenderTexture _halfDepthRT;
        private int _rtW, _rtH;

        private bool _ready;
        private bool _failed;
        private int _frameCounter;
        private float _animTime;
        private float _nextParamRefresh;
        private int _lastNodeCount;
        private float _lastCpuMs;
        private float _smoothFps = 60f;
        private float _lastWindSpeed;
        private string _lastWindSrc = "none";
        private string _lastEnvLabel = "1.00 atm | 1.00 g";

        // Zero-GC preallocated upload buffers
        private readonly List<V5SpineNode> _nodes = new List<V5SpineNode>(64);
        private readonly Vector4[] _nodePosR = new Vector4[MaxNodes];
        private readonly Vector4[] _nodeMeta = new Vector4[MaxNodes];
        private readonly Vector3[] _frustumCorners = new Vector3[4];
        private readonly Stopwatch _sw = new Stopwatch();

        private void Awake()
        {
            V5Cfg.Load();
        }

        private void Start()
        {
            StartCoroutine(BootRoutine());
        }

        private void Update()
        {
            if (Time.unscaledDeltaTime > 0.0001f)
            {
                float instFps = 1f / Time.unscaledDeltaTime;
                _smoothFps = Mathf.Lerp(_smoothFps, instFps, 0.08f);
            }

            if (Time.unscaledTime >= _nextParamRefresh)
            {
                _nextParamRefresh = Time.unscaledTime + 0.5f;
                V5Cfg.ApplyUserParams();
            }

            if (!FlightDriver.Pause && Time.deltaTime > 0f)
            {
                _animTime += Time.deltaTime;
                _frameCounter = (_frameCounter + 1) & 1023;
            }
        }

        private IEnumerator BootRoutine()
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 25f &&
                   (HighLogic.LoadedScene != GameScenes.FLIGHT ||
                    FlightCamera.fetch == null ||
                    FlightCamera.fetch.mainCamera == null))
            {
                yield return null;
            }

            if (HighLogic.LoadedScene != GameScenes.FLIGHT ||
                FlightCamera.fetch == null ||
                FlightCamera.fetch.mainCamera == null)
            {
                _failed = true;
                yield break;
            }

            yield return null;

            if (!InitResources())
            {
                _failed = true;
                yield break;
            }

            _cam = FlightCamera.fetch.mainCamera;
            _origDepthMode = _cam.depthTextureMode;
            if ((_cam.depthTextureMode & DepthTextureMode.Depth) == 0)
            {
                _cam.depthTextureMode = _origDepthMode | DepthTextureMode.Depth;
                _depthChanged = true;
            }

            _fx = _cam.gameObject.GetComponent<V5ImageEffect>();
            if (_fx == null) _fx = _cam.gameObject.AddComponent<V5ImageEffect>();
            _fx.display = this;

            _ready = true;
            UnityEngine.Debug.Log("[RescueSmoke][V5.2] Display initialized OK (renderScale=" +
                V5Cfg.Current.renderScale.ToString("F2") + ", maxSteps=" + V5Cfg.Current.maxSteps + ")");
        }

        private bool InitResources()
        {
            try
            {
                string dir = V5Cfg.PluginDataDir;

                string rawPath = dir + "smoke_noise_3d.raw";
                if (!File.Exists(rawPath))
                {
                    UnityEngine.Debug.LogError("[RescueSmoke][V5] Missing 3D noise texture: " + rawPath);
                    return false;
                }

                byte[] rawBytes = File.ReadAllBytes(rawPath);
                int expected = Noise3DSize * Noise3DSize * Noise3DSize * 4;
                if (rawBytes.Length != expected)
                {
                    UnityEngine.Debug.LogError("[RescueSmoke][V5] Invalid smoke_noise_3d.raw size: " + rawBytes.Length);
                    return false;
                }

                _noise3D = new Texture3D(Noise3DSize, Noise3DSize, Noise3DSize, TextureFormat.RGBA32, false);
                _noise3D.wrapMode = TextureWrapMode.Repeat;
                _noise3D.filterMode = FilterMode.Trilinear;
                Color32[] cols = new Color32[Noise3DSize * Noise3DSize * Noise3DSize];
                for (int i = 0, b = 0; i < cols.Length; i++, b += 4)
                {
                    cols[i] = new Color32(rawBytes[b], rawBytes[b + 1], rawBytes[b + 2], rawBytes[b + 3]);
                }
                _noise3D.SetPixels32(cols);
                _noise3D.Apply(false, true);

                string bnPath = dir + "blue_noise_64.png";
                _blueNoise = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (File.Exists(bnPath))
                {
                    _blueNoise.LoadImage(File.ReadAllBytes(bnPath), false);
                }
                _blueNoise.wrapMode = TextureWrapMode.Repeat;
                _blueNoise.filterMode = FilterMode.Point;
                _blueNoise.Apply(false, true);

                bool isOpenGL = SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLCore ||
                                SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES3;
                string primaryBundle = dir + (isOpenGL ? "rescue-smoke-v5-opengl.bundle" : "rescue-smoke-v5-d3d11.bundle");
                string fallbackBundle = dir + (isOpenGL ? "rescue-smoke-v5-d3d11.bundle" : "rescue-smoke-v5-opengl.bundle");
                string bundlePath = File.Exists(primaryBundle) ? primaryBundle : fallbackBundle;

                if (!File.Exists(bundlePath))
                {
                    UnityEngine.Debug.LogError("[RescueSmoke][V5] Missing shader bundle: " + bundlePath);
                    return false;
                }

                _bundle = AssetBundle.LoadFromFile(bundlePath);
                if (_bundle == null)
                {
                    UnityEngine.Debug.LogError("[RescueSmoke][V5] Failed to load bundle: " + bundlePath);
                    return false;
                }

                Shader rayShader = FindBundleShader(_bundle, "Hidden/RescueSmoke/V5VolumetricRaymarch", "V5VolumetricRaymarch");
                Shader upShader = FindBundleShader(_bundle, "Hidden/RescueSmoke/V5BilateralUpsample", "V5BilateralUpsample");
                Shader depShader = FindBundleShader(_bundle, "Hidden/RescueSmoke/V5DepthCopy", "V5DepthCopy");

                if (rayShader == null || upShader == null || depShader == null)
                {
                    UnityEngine.Debug.LogError("[RescueSmoke][V5] Missing required shaders in bundle.");
                    return false;
                }

                _raymarchMat = new Material(rayShader);
                _upsampleMat = new Material(upShader);
                _depthCopyMat = new Material(depShader);

                _raymarchMat.SetTexture("_V5NoiseTex", _noise3D);
                _raymarchMat.SetTexture("_V5BlueNoiseTex", _blueNoise);

                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[RescueSmoke][V5] InitResources exception: " + e);
                return false;
            }
        }

        private static Shader FindBundleShader(AssetBundle b, string fullName, string shortName)
        {
            Shader s = b.LoadAsset<Shader>(fullName);
            if (s != null) return s;
            s = b.LoadAsset<Shader>(shortName);
            if (s != null) return s;
            foreach (Shader cand in b.LoadAllAssets<Shader>())
            {
                if (cand != null && (cand.name == fullName || cand.name.EndsWith("/" + shortName)))
                    return cand;
            }
            return null;
        }

        private void EnsureRenderTargets(int srcW, int srcH)
        {
            float scale = V5Cfg.Current.renderScale;
            int w = Mathf.Max(64, Mathf.RoundToInt(srcW * scale));
            int h = Mathf.Max(64, Mathf.RoundToInt(srcH * scale));
            if (_halfSmokeRT != null && _rtW == w && _rtH == h) return;

            ReleaseRenderTargets();
            _rtW = w;
            _rtH = h;

            _halfSmokeRT = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf);
            _halfSmokeRT.filterMode = FilterMode.Bilinear;
            _halfSmokeRT.wrapMode = TextureWrapMode.Clamp;
            _halfSmokeRT.Create();

            _halfDepthRT = new RenderTexture(w, h, 0, RenderTextureFormat.RFloat);
            _halfDepthRT.filterMode = FilterMode.Point;
            _halfDepthRT.wrapMode = TextureWrapMode.Clamp;
            _halfDepthRT.Create();
        }

        private void ReleaseRenderTargets()
        {
            if (_halfSmokeRT != null) { _halfSmokeRT.Release(); Destroy(_halfSmokeRT); _halfSmokeRT = null; }
            if (_halfDepthRT != null) { _halfDepthRT.Release(); Destroy(_halfDepthRT); _halfDepthRT = null; }
            _rtW = 0;
            _rtH = 0;
        }

        public bool HandleOnRender(RenderTexture src, RenderTexture dst)
        {
            if (!_ready || _failed || _cam == null || !V5Cfg.Current.enabled || MapView.MapIsEnabled || SmokeRenderer.Active.Count == 0)
            {
                _lastNodeCount = 0;
                _lastCpuMs = 0f;
                return false;
            }

            _sw.Reset();
            _sw.Start();

            V5Config vc = V5Cfg.Current;
            _nodes.Clear();

            int activeCols = 0;
            for (int i = 0; i < SmokeRenderer.Active.Count; i++)
            {
                SmokeRenderer sr = SmokeRenderer.Active[i];
                if (sr != null && sr.Initialized && (sr.IsEmitting || sr.PuffCount > 0))
                    activeCols++;
            }

            if (activeCols == 0)
            {
                _lastNodeCount = 0;
                _lastCpuMs = 0f;
                return false;
            }

            int budgetPerCol = Mathf.Max(6, MaxNodes / activeCols);
            Vector3 avgWind = Vector3.zero;
            Vector3 flowOffset = Vector3.zero;
            Vector3 jetVec = Vector3.zero;
            Vector4 helmetCutout = Vector4.zero;
            Vector4 beaconLight = Vector4.zero;
            Vector3 groundSamplePos = Vector3.zero;
            bool hasGroundSample = false;
            float fallbackWaterAlt = 0f;
            bool hasWaterAlt = false;
            int windFields = 0;

            for (int i = 0; i < SmokeRenderer.Active.Count; i++)
            {
                SmokeRenderer sr = SmokeRenderer.Active[i];
                if (sr == null || !sr.Initialized) continue;
                int remain = MaxNodes - _nodes.Count;
                if (remain < 4) break;
                sr.AppendSpineNodes(_nodes, Mathf.Min(budgetPerCol, remain), vc);
                if (!hasGroundSample)
                {
                    groundSamplePos = sr.SourcePoint;
                    hasGroundSample = true;
                    if (sr.IsUnderwater || (FlightGlobals.currentMainBody != null && FlightGlobals.currentMainBody.ocean))
                    {
                        fallbackWaterAlt = sr.WaterSurfaceAltM;
                        hasWaterAlt = true;
                    }
                }
                if (helmetCutout.w <= 0f)
                {
                    Vector3 hc;
                    float hr;
                    if (sr.TryGetHelmetCutoutWorld(out hc, out hr))
                    {
                        helmetCutout = new Vector4(hc.x, hc.y, hc.z, hr);
                    }
                }
                if (sr.Stick != null && sr.Stick.BeaconFlashLevel > beaconLight.w)
                {
                    Vector3 bp = sr.Stick.BeaconWorldPos;
                    beaconLight = new Vector4(bp.x, bp.y, bp.z, sr.Stick.BeaconFlashLevel);
                }
                if (windFields == 0)
                {
                    flowOffset = sr.WorldFlowOffset;
                    jetVec = sr.WorldJetOffset;
                    if (sr.IsUnderwater)
                    {
                        _lastEnvLabel = "UNDERWATER (" + sr.SubmersionDepthM.ToString("F1") + "m, sea=" +
                            sr.WaterSurfaceAltM.ToString("+0.0;-0.0;0.0") + "m " + OceanSurfaceSampler.LastSource + ")";
                    }
                    else if (sr.IsVacuum)
                    {
                        _lastEnvLabel = "VACUUM (Beacon Only, " + sr.LocalGravityG.ToString("F2") + " g)";
                    }
                    else
                    {
                        _lastEnvLabel = sr.LocalPressureAtm.ToString("F2") + " atm | " + sr.LocalGravityG.ToString("F2") + " g";
                    }
                }
                avgWind += sr.SmoothedWind;
                windFields++;
            }

            int uploadCount = Mathf.Min(_nodes.Count, MaxNodes);
            if (uploadCount < 2)
            {
                _lastNodeCount = 0;
                _lastCpuMs = 0f;
                return false;
            }

            _lastNodeCount = uploadCount;
            if (windFields > 0) avgWind /= windFields;
            _lastWindSpeed = avgWind.magnitude;
            _lastWindSrc = WindSampler.LastSource ?? "unknown";

            Vector3 minB = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxB = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int i = 0; i < uploadCount; i++)
            {
                V5SpineNode n = _nodes[i];
                _nodePosR[i] = new Vector4(n.worldPos.x, n.worldPos.y, n.worldPos.z, n.radius);
                _nodeMeta[i] = new Vector4(n.ageFrac, n.densityWeight, n.arcDist, n.columnId);

                float pad = n.radius * 1.95f;
                minB.x = Mathf.Min(minB.x, n.worldPos.x - pad);
                minB.y = Mathf.Min(minB.y, n.worldPos.y - pad);
                minB.z = Mathf.Min(minB.z, n.worldPos.z - pad);
                maxB.x = Mathf.Max(maxB.x, n.worldPos.x + pad);
                maxB.y = Mathf.Max(maxB.y, n.worldPos.y + pad);
                maxB.z = Mathf.Max(maxB.z, n.worldPos.z + pad);
            }

            Vector3 boundsCenter = (minB + maxB) * 0.5f;
            float boundsRadius = ((maxB - minB) * 0.5f).magnitude + 0.5f;

            Transform camT = _cam.transform;
            float aspect = (float)src.width / Mathf.Max(src.height, 1);
            float tanHalf = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 fwd = camT.forward;
            Vector3 rVec = camT.right * (tanHalf * aspect);
            Vector3 uVec = camT.up * tanHalf;
            Vector3 bl = fwd - rVec - uVec;
            Vector3 tl = fwd - rVec + uVec;
            Vector3 tr = fwd + rVec + uVec;
            Vector3 br = fwd + rVec - uVec;

            Vector3 sunDir = Vector3.up;
            if (Sun.Instance != null && Sun.Instance.sunLight != null)
            {
                // 与 KSP 跑道/地形上小绿人原版影子使用同一盏平行光，保证投影方向 100% 精确一致
                Vector3 fwdLight = Sun.Instance.sunLight.transform.forward;
                if (fwdLight.sqrMagnitude > 1e-4f) sunDir = (-fwdLight).normalized;
            }
            else if (Sun.Instance != null && Sun.Instance.sunDirection.sqrMagnitude > 1e-4)
            {
                sunDir = (-(Vector3)Sun.Instance.sunDirection).normalized;
            }
            else if (Planetarium.fetch != null && Planetarium.fetch.Sun != null)
            {
                Vector3 toSun = Planetarium.fetch.Sun.transform.position - boundsCenter;
                if (toSun.sqrMagnitude > 1e-4f) sunDir = toSun.normalized;
            }
            Vector3 upLocal = Vector3.up;
            if (FlightGlobals.currentMainBody != null)
            {
                upLocal = ((Vector3)FlightGlobals.getUpAxis(FlightGlobals.currentMainBody, (Vector3d)boundsCenter)).normalized;
            }
            float sunElev = Vector3.Dot(sunDir, upLocal);
            float dayT = Mathf.InverseLerp(-0.08f, 0.22f, sunElev);
            float dayFactor = dayT * dayT * (3f - 2f * dayT);
            float elevT = Mathf.InverseLerp(-0.02f, 0.35f, sunElev);
            float elevSmooth = elevT * elevT * (3f - 2f * elevT);
            // 夜间/黄昏太阳落山后平滑切到天顶偏斜月光/暮光方向，保留 3D 菜花凹凸立体层次
            Vector3 nightDir = (upLocal * 0.78f + camT.right * 0.35f - camT.forward * 0.52f).normalized;
            Vector3 lightDir = Vector3.Slerp(nightDir, sunDir, dayFactor).normalized;
            Color sunColor = Color.Lerp(new Color(0.68f, 0.74f, 0.88f, 1f),
                Color.Lerp(new Color(1.0f, 0.62f, 0.34f, 1f), new Color(1.0f, 0.97f, 0.90f, 1f), elevSmooth),
                dayFactor);
            float sunIntensity = Mathf.Lerp(0.32f, 1.08f, dayFactor);
            Color ambColor = Color.Lerp(new Color(0.18f, 0.21f, 0.29f, 1f), new Color(0.72f, 0.80f, 0.92f, 1f), dayFactor);

            EnsureRenderTargets(src.width, src.height);

            _raymarchMat.SetVector("_CamWorldPos", camT.position);
            _raymarchMat.SetVector("_CamForward", camT.forward);
            _raymarchMat.SetVector("_FrustumBL", bl);
            _raymarchMat.SetVector("_FrustumTL", tl);
            _raymarchMat.SetVector("_FrustumTR", tr);
            _raymarchMat.SetVector("_FrustumBR", br);

            _raymarchMat.SetVector("_V5BoundsSphere", new Vector4(boundsCenter.x, boundsCenter.y, boundsCenter.z, boundsRadius));
            _raymarchMat.SetInt("_V5NodeCount", uploadCount);
            _raymarchMat.SetVectorArray("_V5NodePosR", _nodePosR);
            _raymarchMat.SetVectorArray("_V5NodeMeta", _nodeMeta);

            _raymarchMat.SetVector("_SunDir", lightDir);
            _raymarchMat.SetVector("_SunColor", new Vector4(sunColor.r, sunColor.g, sunColor.b, sunIntensity));
            _raymarchMat.SetVector("_AmbientColor", ambColor);
            _raymarchMat.SetVector("_V5FlowOffset", new Vector4(flowOffset.x, flowOffset.y, flowOffset.z, vc.detailScale));
            _raymarchMat.SetVector("_V5NozzleJetVec", new Vector4(jetVec.x, jetVec.y, jetVec.z, vc.groundShadowEnabled ? 1f : 0f));

            _raymarchMat.SetColor("_SmokeColorLit", vc.smokeColorLit);
            _raymarchMat.SetColor("_SmokeColorCore", vc.smokeColorCore);
            _raymarchMat.SetColor("_SmokeColorShadow", vc.smokeColorShadow);
            _raymarchMat.SetVector("_V5Params0", new Vector4(vc.maxSteps, vc.densityMultiplier, vc.billowStrength, vc.noiseScale));
            _raymarchMat.SetVector("_V5Params1", new Vector4(vc.shadowStrength, vc.powderStrength, vc.forwardScatter, vc.ambientFloor));
            _raymarchMat.SetVector("_V5Params2", new Vector4(_animTime, _frameCounter, vc.volumeFadeStartM, vc.volumeFadeEndM));
            // 计算精确地面/海面参考平面（兼容 KSP 跑道/地形未写入 Camera00 _CameraDepthTexture 的情况）
            Vector4 groundPlane = Vector4.zero;
            if (hasGroundSample && vc.groundShadowEnabled)
            {
                Vector3 gPt = groundSamplePos - upLocal * 1.0f;
                bool hitG = false;
                const int groundMask = (1 << 15) | (1 << 0) | (1 << 28);
                RaycastHit gHit;
                if (Physics.Raycast(groundSamplePos + upLocal * 2.0f, -upLocal, out gHit, 160f, groundMask, QueryTriggerInteraction.Ignore))
                {
                    gPt = gHit.point;
                    hitG = true;
                }
                else if (FlightGlobals.currentMainBody != null)
                {
                    CelestialBody body = FlightGlobals.currentMainBody;
                    double lat, lon, alt;
                    body.GetLatLonAlt((Vector3d)groundSamplePos, out lat, out lon, out alt);
                    double surfAlt = body.TerrainAltitude(lat, lon, true);
                    if (body.ocean && hasWaterAlt && fallbackWaterAlt > surfAlt) surfAlt = fallbackWaterAlt;
                    else if (body.ocean && surfAlt < 0.0) surfAlt = 0.0;
                    gPt = (Vector3)body.GetWorldSurfacePosition(lat, lon, surfAlt);
                    hitG = true;
                }
                if (hitG)
                {
                    groundPlane = new Vector4(upLocal.x, upLocal.y, upLocal.z, Vector3.Dot(gPt, upLocal));
                }
            }

            _raymarchMat.SetVector("_V5HelmetCutout", helmetCutout);
            _raymarchMat.SetVector("_V5GroundPlane", groundPlane);
            // 压低频闪灯对体积烟雾的内部散射增益（白天几乎不照、夜晚柔和脉冲映亮），避免近源烟柱过曝成荧光橙
            float smokeBeaconScale = Mathf.Lerp(0.24f, 0.08f, dayFactor);
            beaconLight.w *= smokeBeaconScale;
            _raymarchMat.SetVector("_V5BeaconLight", beaconLight);

            // CRITICAL FOR D3D11 MSAA: Blit from Texture2D.whiteTexture (never flipped!) instead of 'src'
            // so _halfDepthRT and _halfSmokeRT ALWAYS render in standard bottom-left (0,0) orientation!
            Graphics.Blit(Texture2D.whiteTexture, _halfDepthRT, _depthCopyMat);
            Graphics.Blit(Texture2D.whiteTexture, _halfSmokeRT, _raymarchMat);

            _upsampleMat.SetTexture("_V5SmokeTex", _halfSmokeRT);
            _upsampleMat.SetTexture("_V5HalfDepthTex", _halfDepthRT);
            Graphics.Blit(src, dst, _upsampleMat);

            _sw.Stop();
            _lastCpuMs = (float)_sw.Elapsed.TotalMilliseconds;
            return true;
        }

        private void OnGUI()
        {
            if (!_ready || !V5Cfg.Current.showHud || MapView.MapIsEnabled) return;

            GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.alignment = TextAnchor.UpperLeft;
            boxStyle.fontSize = 12;
            boxStyle.normal.textColor = Color.white;

            string text =
                "RescueSmoke V5 (Volumetric Distress Plume)\n" +
                "FPS: " + _smoothFps.ToString("F1") +
                " | CPU: " + _lastCpuMs.ToString("F2") + " ms\n" +
                "Nodes: " + _lastNodeCount + " | Scale: " + (V5Cfg.Current.renderScale * 100f).ToString("F0") + "% (" + _rtW + "x" + _rtH + ")\n" +
                "Wind: " + _lastWindSrc + " (" + _lastWindSpeed.ToString("F1") + " m/s, x" + V5Cfg.Current.windScale.ToString("F2") + ")\n" +
                "Env: " + _lastEnvLabel;

            GUI.Box(new Rect(14, 72, 345, 96), text, boxStyle);
        }

        private void OnDestroy()
        {
            if (_fx != null) { _fx.display = null; Destroy(_fx); _fx = null; }
            if (_depthChanged && _cam != null) { _cam.depthTextureMode = _origDepthMode; }
            ReleaseRenderTargets();
            if (_raymarchMat != null) Destroy(_raymarchMat);
            if (_upsampleMat != null) Destroy(_upsampleMat);
            if (_depthCopyMat != null) Destroy(_depthCopyMat);
            if (_noise3D != null) Destroy(_noise3D);
            if (_blueNoise != null) Destroy(_blueNoise);
            if (_bundle != null) { _bundle.Unload(true); _bundle = null; }
        }
    }
}
