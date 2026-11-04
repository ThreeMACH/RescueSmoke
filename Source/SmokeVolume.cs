using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 单个烟源（世界轴对齐体积盒 + raymarch 材质）。
    /// 观感设计见 <c>.sdd\smoke-look-design.md</c>：
    /// 盒底锚定在地面/水面、随年龄长高长宽、顶部随风倾；
    /// shader 内用 fBm + 域扭曲生成菜花状密度场，着色用三段颜色 ramp。
    /// 加载不到自定义 shader 时回退到内置半透明 shader（占位路径保持不变）。
    /// </summary>
    public class SmokeVolume : MonoBehaviour
    {
        /// <summary>点火后的淡入时长（秒）。</summary>
        private const float FadeInSeconds = 1.5f;

        /// <summary>生命周期末尾的淡出时长（秒）。</summary>
        private const float FadeOutSeconds = 20f;

        /// <summary>烟柱长到成熟尺寸所需时间（秒）。</summary>
        private const float MatureSeconds = 20f;

        /// <summary>成熟时盒宽 / 源宽。</summary>
        private const float MaxWidthScale = 3.0f;

        /// <summary>成熟时盒高 / 源高。</summary>
        private const float MaxHeightScale = 1.75f;

        /// <summary>风倾速度（米/秒风速）与上限（米）。</summary>
        private const float LeanPerSecond = 0.20f;
        private const float LeanCap = 4.0f;

        /// <summary>消光系数（1/m），设计 §8.1。</summary>
        private const float DefaultDensity = 0.45f;

        /// <summary>软深度距离（米）。</summary>
        private const float SoftDistance = 3.0f;

        /// <summary>近相机淡出距离（米）。</summary>
        private const float NearFadeMeters = 1.5f;

        /// <summary>fBm 基准频率（1/m）。</summary>
        private const float NoiseScale = 0.22f;

        /// <summary>域扭曲最大位移（米）。</summary>
        private const float WarpMeters = 1.5f;

        /// <summary>噪声上浮速度（米/秒）。</summary>
        private const float FlowSpeed = 0.6f;

        /// <summary>自阴影强度。</summary>
        private const float SelfShadow = 0.70f;

        private const string TintColorProperty = "_TintColor";
        private const string ColorProperty = "_Color";
        private const string BaseColorProperty = "_BaseColor";
        private const string DeepColorProperty = "_DeepColor";
        private const string RimColorProperty = "_RimColor";
        private const string AmbientColorProperty = "_AmbientColor";
        private const string DensityProperty = "_Density";
        private const string BasePosProperty = "_BasePos";
        private const string BoxSizeProperty = "_BoxSize";
        private const string CenterProperty = "_Center";
        private const string StepsProperty = "_Steps";
        private const string OctavesProperty = "_Octaves";
        private const string NoiseScaleProperty = "_NoiseScale";
        private const string WarpMetersProperty = "_WarpMeters";
        private const string FlowSpeedProperty = "_FlowSpeed";
        private const string SoftProperty = "_Soft";
        private const string NearFadeProperty = "_NearFade";
        private const string InsideFadeProperty = "_InsideFade";
        private const string AgeProperty = "_Age";
        private const string AgeSecProperty = "_AgeSec";
        private const string SeedProperty = "_Seed";
        private const string LeanProperty = "_Lean";
        private const string WindOffsetProperty = "_WindOffset";
        private const string SunDirProperty = "_SunDir";
        private const string SunColorProperty = "_SunColor";
        private const string SunIntensityProperty = "_SunIntensity";
        private const string AmbientProperty = "_Ambient";
        private const string DaylightProperty = "_Daylight";
        private const string SelfShadowProperty = "_SelfShadow";
        private const string DepthAvailableProperty = "_DepthAvailable";
        private const string JitterProperty = "_Jitter";

        private static Shader _shader;

        private MeshRenderer _renderer;
        private Material _material;
        private Color _baseColor = Color.white;
        private float _duration = 240f;
        private float _age;
        private bool _initialized;
        private bool _isVolumeMaterial;
        private Vector3 _basePos;
        private Vector3 _center;
        private Vector3 _boxSize;
        private Vector3 _lean;
        private Vector3 _windOffset = Vector3.zero;
        private float _initialWidth = 8f;
        private float _initialHeight = 16f;
        private int _steps = 48;
        private int _octaves = 5;
        private float _density = DefaultDensity;
        private float _soft = SoftDistance;
        private float _nearFade = NearFadeMeters;
        private float _insideBlend;
        private float _seed;
        private float _windScale = 1f;
        private bool _depthAvailable = true;

        /// <summary>生命周期进度 0..1（未初始化时为 0）。</summary>
        public float Age01
        {
            get { return _initialized && _duration > 0f ? Mathf.Clamp01(_age / _duration) : 0f; }
        }

        /// <summary>当前盒尺寸（供调试/外部读取）。</summary>
        public Vector3 BoxSize
        {
            get { return _boxSize; }
        }

        /// <summary>
        /// 初始化烟源：记录源点、盒初始尺寸、材质与生命周期参数。
        /// <paramref name="startAge"/> 用于「已经燃了一段时间」的烟源（本任务恒为 0）。
        /// </summary>
        public void Init(Vector3 worldPos, RescueSmokeConfig cfg, float startAge = 0f)
        {
            RescueSmokeConfig effective = cfg ?? new RescueSmokeConfig();

            float width = Sanitize(effective.width, 8f);
            float height = Sanitize(effective.height, 16f);
            _duration = Sanitize(effective.duration, 240f);
            _baseColor = new Color(
                SanitizeColor(effective.r, 1f),
                SanitizeColor(effective.g, 0.416f),
                SanitizeColor(effective.b, 0f),
                1f);
            _age = Mathf.Clamp(float.IsNaN(startAge) ? 0f : startAge, 0f, _duration);
            _initialized = true;

            _basePos = new Vector3(worldPos.x, worldPos.y, worldPos.z);
            _initialWidth = width;
            _initialHeight = height;
            _boxSize = new Vector3(width, height, width);
            _center = _basePos + Vector3.up * (height * 0.5f);
            _lean = Vector3.zero;
            _windOffset = Vector3.zero;
            _insideBlend = 0f;
            _seed = Random.Range(0f, 1000f);
            ResolveQuality(effective.steps, out _steps, out _octaves);
            _density = DefaultDensity;
            _soft = SoftDistance;
            _nearFade = NearFadeMeters;
            _windScale = SanitizeScale(effective.windScale, 1f);

            transform.position = _basePos;
            transform.rotation = Quaternion.identity;
            transform.localScale = _boxSize;

            MeshFilter filter = GetComponent<MeshFilter>();
            if (filter == null)
            {
                filter = gameObject.AddComponent<MeshFilter>();
            }

            filter.sharedMesh = SmokeMesh.Get();

            _renderer = GetComponent<MeshRenderer>();
            if (_renderer == null)
            {
                _renderer = gameObject.AddComponent<MeshRenderer>();
            }

            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            if (_material == null)
            {
                Shader volumeShader = SmokeShaderLoader.Load();
                if (volumeShader != null)
                {
                    _material = new Material(volumeShader);
                    _material.name = "RescueSmokeVolume";
                    _isVolumeMaterial = true;
                }
                else
                {
                    Shader fallback = ResolveShader();
                    if (fallback == null)
                    {
                        // ResolveShader 已 LogError；保留对象走完生命周期，避免残留。
                        return;
                    }

                    _material = new Material(fallback);
                    _material.name = "RescueSmokeVolume";
                    _isVolumeMaterial = false;
                }

                _renderer.sharedMaterial = _material;
            }

            ApplyMaterialState(AlphaForAge());
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            _age += Time.deltaTime;
            if (_age >= _duration)
            {
                Destroy(gameObject);
                return;
            }

            UpdateBox();
            ApplyMaterialState(AlphaForAge());
        }

        /// <summary>盒体随年龄长高长宽、顶部随风倾；盒底始终锚定在源点。</summary>
        private void UpdateBox()
        {
            float mature = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_age / MatureSeconds));
            float heightNow = Mathf.Lerp(_initialHeight, _initialHeight * MaxHeightScale, mature);
            float widthNow = Mathf.Lerp(_initialWidth, _initialWidth * MaxWidthScale, mature);

            double universalTime = Planetarium.GetUniversalTime();
            Vector3 wind = WindSampler.Sample(_basePos, universalTime);
            Vector3 windXZ = new Vector3(wind.x, 0f, wind.z);
            float leanMeters = Mathf.Min(LeanPerSecond * _age * Mathf.Clamp01(windXZ.magnitude), LeanCap);
            Vector3 targetLean = windXZ.sqrMagnitude > 1e-6f
                ? windXZ.normalized * leanMeters
                : Vector3.zero;
            _lean = Vector3.Lerp(_lean, targetLean, 1f - Mathf.Exp(-Time.deltaTime * 2f));

            if (_windScale > 0f)
            {
                _windOffset += windXZ * (_windScale * Time.deltaTime);
            }

            _boxSize = new Vector3(widthNow, heightNow, widthNow);
            _center = _basePos + _lean * 0.5f + Vector3.up * (heightNow * 0.5f);

            transform.position = _center - Vector3.up * (heightNow * 0.5f);
            transform.localScale = _boxSize;

            Camera cam = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                bool inside =
                    Mathf.Abs(camPos.x - _center.x) <= _boxSize.x * 0.5f + 0.25f &&
                    Mathf.Abs(camPos.y - _center.y) <= _boxSize.y * 0.5f + 0.25f &&
                    Mathf.Abs(camPos.z - _center.z) <= _boxSize.z * 0.5f + 0.25f;
                _insideBlend = Mathf.MoveTowards(_insideBlend, inside ? 1f : 0f, Time.deltaTime * 2f);

                _depthAvailable = (cam.depthTextureMode & DepthTextureMode.Depth) != 0;
            }
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }

        private void ApplyMaterialState(float alpha)
        {
            if (_isVolumeMaterial)
            {
                ApplyVolumeProperties(alpha);
            }
            else
            {
                ApplyAlpha(alpha);
            }
        }

        /// <summary>
        /// 把盒参数、年龄、风、光照与颜色 ramp 写给 raymarch 材质。
        /// <paramref name="alpha"/> 用于生命周期淡入/淡出（乘进消光系数）。
        /// </summary>
        private void ApplyVolumeProperties(float alpha)
        {
            if (_material == null)
            {
                return;
            }

            Vector3 sunDir;
            Color sunColor;
            float sunIntensity;
            float ambient;
            Color ambientColor;
            float daylight;
            ResolveSun(out sunDir, out sunColor, out sunIntensity, out ambient, out ambientColor, out daylight);

            _material.SetColor(BaseColorProperty, _baseColor);
            _material.SetColor(DeepColorProperty, _baseColor * 0.72f);
            _material.SetColor(RimColorProperty, Color.Lerp(_baseColor, Color.white, 0.25f));
            _material.SetColor(AmbientColorProperty, ambientColor);
            _material.SetFloat(DensityProperty, _density * Mathf.Clamp01(alpha));
            _material.SetVector(BasePosProperty, new Vector4(_basePos.x, _basePos.y, _basePos.z, 0f));
            _material.SetVector(BoxSizeProperty, new Vector4(_boxSize.x, _boxSize.y, _boxSize.z, 0f));
            _material.SetVector(CenterProperty, new Vector4(_center.x, _center.y, _center.z, 0f));
            _material.SetFloat(StepsProperty, _steps);
            _material.SetFloat(OctavesProperty, _octaves);
            _material.SetFloat(NoiseScaleProperty, NoiseScale);
            _material.SetFloat(WarpMetersProperty, WarpMeters);
            _material.SetFloat(FlowSpeedProperty, FlowSpeed);
            _material.SetFloat(SoftProperty, _soft);
            _material.SetFloat(NearFadeProperty, _insideBlend > 0.5f ? 2.2f : _nearFade);
            _material.SetFloat(InsideFadeProperty, _insideBlend);
            _material.SetFloat(AgeProperty, Age01);
            _material.SetFloat(AgeSecProperty, _age);
            _material.SetFloat(SeedProperty, _seed);
            _material.SetVector(LeanProperty, new Vector4(_lean.x, _lean.y, _lean.z, 0f));
            _material.SetVector(WindOffsetProperty, new Vector4(_windOffset.x, _windOffset.y, _windOffset.z, 0f));
            _material.SetVector(SunDirProperty, new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
            _material.SetColor(SunColorProperty, sunColor);
            _material.SetFloat(SunIntensityProperty, sunIntensity);
            _material.SetFloat(AmbientProperty, ambient);
            _material.SetFloat(DaylightProperty, daylight);
            _material.SetFloat(SelfShadowProperty, SelfShadow);
            _material.SetFloat(DepthAvailableProperty, _depthAvailable ? 1f : 0f);
            _material.SetFloat(JitterProperty, 0.5f);
        }

        /// <summary>
        /// 求太阳方向、颜色、强度与环境光：
        /// 方向 = 太阳世界位置 - 烟柱中心；夜间把太阳强度/环境光压暗、环境光偏冷。
        /// </summary>
        private void ResolveSun(out Vector3 sunDir, out Color sunColor, out float sunIntensity,
                                out float ambient, out Color ambientColor, out float daylight)
        {
            sunDir = Vector3.up;
            sunColor = Color.white;
            sunIntensity = 0.70f;
            ambient = 0.35f;
            ambientColor = new Color(0.55f, 0.65f, 0.82f);
            daylight = 1f;

            Planetarium planetarium = Planetarium.fetch;
            if (planetarium == null || planetarium.Sun == null)
            {
                return;
            }

            Vector3 toSun = planetarium.Sun.transform.position - _center;
            if (toSun.sqrMagnitude > 1e-4f)
            {
                sunDir = toSun.normalized;
            }

            CelestialBody body = FlightGlobals.currentMainBody;
            Vector3 up = body != null
                ? (_center - body.transform.position).normalized
                : Vector3.up;

            float sunHeight = Vector3.Dot(sunDir, up);
            daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.08f, 0.12f, sunHeight));

            sunColor = Color.Lerp(new Color(0.05f, 0.05f, 0.08f), Color.white, daylight);
            sunIntensity = Mathf.Lerp(0.05f, 0.70f, daylight);
            ambient = Mathf.Lerp(0.12f, 0.35f, daylight);
            ambientColor = Color.Lerp(new Color(0.20f, 0.24f, 0.32f), new Color(0.55f, 0.65f, 0.82f), daylight);
        }

        /// <summary>当前时刻的 alpha：前 1.5 s 淡入，最后 20 s 淡出（短生命周期按比例缩短）。</summary>
        private float AlphaForAge()
        {
            float fadeIn = Mathf.Min(FadeInSeconds, _duration * 0.25f);
            float fadeOut = Mathf.Min(FadeOutSeconds, _duration * 0.5f);
            float alphaIn = fadeIn > 0f ? Mathf.Clamp01(_age / fadeIn) : 1f;
            float alphaOut = fadeOut > 0f ? Mathf.Clamp01((_duration - _age) / fadeOut) : 1f;

            return Mathf.SmoothStep(0f, 1f, Mathf.Min(alphaIn, alphaOut));
        }

        private void ApplyAlpha(float alpha)
        {
            if (_material == null)
            {
                return;
            }

            Color tint = new Color(_baseColor.r, _baseColor.g, _baseColor.b, alpha);

            // Sprites/Default 等 shader 用 _Color 着色（兼作回退路径）。
            if (_material.HasProperty(ColorProperty))
            {
                _material.SetColor(ColorProperty, tint);
            }

            // Legacy Shaders/Particles/Alpha Blended 的片元是 2 * 顶点色 * _TintColor，
            // 顶点色缺省为白；这里把颜色/alpha 折半，让最终输出等于目标色与目标 alpha。
            if (_material.HasProperty(TintColorProperty))
            {
                _material.SetColor(TintColorProperty, new Color(
                    _baseColor.r * 0.5f,
                    _baseColor.g * 0.5f,
                    _baseColor.b * 0.5f,
                    alpha * 0.5f));
            }
        }

        /// <summary>内置半透明 shader：优先 Legacy Particles/Alpha Blended，回退 Sprites/Default。</summary>
        private static Shader ResolveShader()
        {
            if (_shader != null)
            {
                return _shader;
            }

            _shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (_shader != null)
            {
                return _shader;
            }

            _shader = Shader.Find("Sprites/Default");
            if (_shader != null)
            {
                Debug.LogWarning("[RescueSmoke] fallback shader in use: Sprites/Default");
                return _shader;
            }

            Debug.LogError("[RescueSmoke] no usable built-in transparent shader " +
                           "(tried Legacy Shaders/Particles/Alpha Blended, Sprites/Default)");
            return null;
        }

        /// <summary>
        /// 质量档（设计 §8.3）：同屏烟源越多，步进/octave 越低。
        /// 1 团：配置值；2–3 团：40/4；4–6 团：32/4；7+ 团：24/3。
        /// </summary>
        private static void ResolveQuality(int configuredSteps, out int steps, out int octaves)
        {
            int count = RescueSmokeAddon.Instance != null ? RescueSmokeAddon.Instance.Count : 0;
            steps = Mathf.Max(1, configuredSteps);
            octaves = OctavesForSteps(steps);

            if (count >= 7)
            {
                steps = 24;
                octaves = 3;
            }
            else if (count >= 4)
            {
                steps = Mathf.Min(steps, 32);
                octaves = 4;
            }
            else if (count >= 2)
            {
                steps = Mathf.Min(steps, 40);
                octaves = 4;
            }
        }

        private static int OctavesForSteps(int steps)
        {
            if (steps >= 56)
            {
                return 6;
            }

            if (steps >= 40)
            {
                return 5;
            }

            return 4;
        }

        private static float Sanitize(float value, float fallback)
        {
            return value > 0f && !float.IsInfinity(value) ? value : fallback;
        }

        /// <summary>0 是合法值（= 不受风影响），只拒绝负数/NaN/Infinity。</summary>
        private static float SanitizeScale(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                return fallback;
            }

            return value;
        }

        private static float SanitizeColor(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return Mathf.Clamp01(value);
        }
    }
}
