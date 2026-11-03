using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 单个烟源（世界轴对齐的立方体占位盒）。
    /// Task 4 起优先使用 bundle 里的 <c>RescueSmoke/Volume</c> raymarch 材质；
    /// 加载不到时回退到 Unity 内置半透明 shader（占位路径保持不变）。
    /// 由 <see cref="RescueSmokeAddon.Spawn"/> 创建 GameObject 并调用 <see cref="Init"/>。
    /// </summary>
    public class SmokeVolume : MonoBehaviour
    {
        /// <summary>点火后的淡入时长（秒）。</summary>
        private const float FadeInSeconds = 1.5f;

        /// <summary>生命周期末尾的淡出时长（秒，设计 §5.3）。</summary>
        private const float FadeOutSeconds = 20f;

        private const string TintColorProperty = "_TintColor";
        private const string ColorProperty = "_Color";
        private const string BaseColorProperty = "_BaseColor";
        private const string BoxSizeProperty = "_BoxSize";
        private const string CenterProperty = "_Center";
        private const string DensityProperty = "_Density";
        private const string StepsProperty = "_Steps";
        private const string SoftProperty = "_Soft";
        private const string AgeProperty = "_Age";

        /// <summary>体积 shader 的固定密度（Task 4 先不加噪声，Task 5 再扩展）。</summary>
        private const float DefaultDensity = 0.9f;

        /// <summary>软深度距离（米）：避免烟贴地/贴船时被硬切。</summary>
        private const float SoftDistance = 1.5f;

        private static Shader _shader;

        private MeshRenderer _renderer;
        private Material _material;
        private Color _baseColor = Color.white;
        private float _duration = 240f;
        private float _age;
        private bool _initialized;
        private bool _isVolumeMaterial;
        private Vector3 _center;
        private Vector3 _boxSize;
        private int _steps = 48;
        private float _density = DefaultDensity;

        /// <summary>生命周期进度 0..1（未初始化时为 0）。</summary>
        public float Age01
        {
            get { return _initialized && _duration > 0f ? Mathf.Clamp01(_age / _duration) : 0f; }
        }

        /// <summary>
        /// 初始化烟源：设置位置/盒尺寸、取得共享 mesh、创建独立材质并应用初始 alpha。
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
                SanitizeColor(effective.g, 0.42f),
                SanitizeColor(effective.b, 0.05f),
                1f);
            _age = Mathf.Clamp(float.IsNaN(startAge) ? 0f : startAge, 0f, _duration);
            _initialized = true;

            _center = worldPos;
            _boxSize = new Vector3(width, height, width);
            _steps = Mathf.Max(1, effective.steps);
            _density = DefaultDensity;

            transform.position = worldPos;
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
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }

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
                    Shader shader = ResolveShader();
                    if (shader == null)
                    {
                        // ResolveShader 已 LogError；保留对象走完生命周期，避免残留。
                        return;
                    }

                    _material = new Material(shader);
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

            ApplyMaterialState(AlphaForAge());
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
        /// 把世界轴对齐体积盒参数写给 raymarch 材质：颜色、尺寸、中心、密度、步进数、
        /// 软深度与生命周期进度。<paramref name="alpha"/> 用于保持原有的淡入/淡出：
        /// 该 shader 的透明度由密度累积得到、没有独立 alpha 输入，因此按密度缩放实现。
        /// </summary>
        private void ApplyVolumeProperties(float alpha)
        {
            if (_material == null)
            {
                return;
            }

            _material.SetColor(BaseColorProperty, _baseColor);
            _material.SetVector(BoxSizeProperty, new Vector4(_boxSize.x, _boxSize.y, _boxSize.z, 0f));
            _material.SetVector(CenterProperty, new Vector4(_center.x, _center.y, _center.z, 0f));
            _material.SetFloat(DensityProperty, _density * Mathf.Clamp01(alpha));
            _material.SetFloat(StepsProperty, _steps);
            _material.SetFloat(SoftProperty, SoftDistance);
            _material.SetFloat(AgeProperty, Age01);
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

        /// <summary>
        /// 内置半透明 shader：优先 Legacy Particles/Alpha Blended，回退 Sprites/Default；
        /// 都拿不到时 LogError 并返回 null。结果静态缓存（shader 由引擎持有）。
        /// </summary>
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

        private static float Sanitize(float value, float fallback)
        {
            return value > 0f && !float.IsInfinity(value) ? value : fallback;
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
