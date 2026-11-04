using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 单个烟源（可绕底部锚点倾斜的体积盒 + raymarch 材质）。
    /// v8：烟柱锚定在小绿人脚底并跟随移动；风按「风速 × 1.5°（上限 0..90°）」决定倾角，
    /// 整根烟柱绕底部锚点朝下风方向倾斜/躺倒——_Up 传倾斜后的烟柱轴，盒体/中心/相机判定
    /// 都使用同一根轴，因此 90° 时顶部偏移 = 烟柱高度，不会发散，也不需要为倾斜加宽盒体。
    /// 密度不再受固定半径轮廓约束，而是「羽流包络 × 3D 噪声团块 × 涡旋位移」，
    /// 边缘自然破碎、越高越散、根部细而浓；暖橙 + 轻微自发光。
    /// 加载不到自定义 shader 时回退到内置半透明 shader（占位路径保持不变）。
    /// </summary>
    public class SmokeVolume : MonoBehaviour
    {
        /// <summary>点火后的淡入时长（秒）。</summary>
        private const float FadeInSeconds = 1.5f;

        /// <summary>启动时烟柱从 0 长到满尺寸所需时间（秒）。</summary>
        private const float GrowSeconds = 2.5f;

        /// <summary>跟随目标位置的一阶平滑时间常数（秒）。</summary>
        private const float FollowTimeConstant = 0.12f;

        /// <summary>锚点与背包距离超过该值（米）时直接对齐，避免高速下落时平滑滞后。</summary>
        private const float MaxFollowErrorMeters = 1.5f;

        /// <summary>风场采样间隔（秒）；采样结果由 WindSampler 静态缓存。</summary>
        private const float WindSampleSeconds = 0.5f;

        /// <summary>顶部倾斜对风变化的平滑时间常数（秒）。</summary>
        private const float WindSmoothSeconds = 1.5f;

        /// <summary>烟柱轴转向的一阶平滑速率（1/s）：0.8 → 时间常数约 1.25 s，避免风速突变时瞬移。</summary>
        private const float LeanSmoothRate = 0.8f;

        /// <summary>默认最大倾角（度）：无 cfg/难度选项时 45°。</summary>
        private const float DefaultWindLeanDegMax = 45f;

        /// <summary>倾角硬上界（度）：90° = 可被风吹到水平。</summary>
        private const float MaxWindLeanDeg = 90f;

        /// <summary>关闭淡出的默认时长（秒）；被 cfg.fadeOut 覆盖。</summary>
        private const float DefaultFadeOutSeconds = 15f;

        /// <summary>
        /// 消光系数（1/m）。v7 实测：0.30 时离线积分 OD p99 只有 v5 的 1/3，看起来像一层薄雾；
        /// 0.45 既比 v5 的 0.55 低 18%，又能让团块核心保持实体感。
        /// v12：形态层多了高频碎屑 + 边缘阈值侵蚀 + 顶部 0..55% 的距离衰减，整体 shape 比 v7
        /// 薄约 30%，因此把基准消光从 0.45 提到 0.65，让源点仍然最浓、中段保留实体感，
        /// 顶部依靠 shader 的 tailFade 自然变淡变透明（离线预览 OD p99 与 v7 基本持平）。
        /// </summary>
        private const float DefaultDensity = 0.65f;

        /// <summary>软深度距离（米）。</summary>
        private const float SoftDistance = 3.0f;

        /// <summary>近相机淡出距离（米）。</summary>
        private const float NearFadeMeters = 1.5f;

        /// <summary>fBm 基准频率（1/m）。</summary>
        private const float NoiseScale = 0.22f;

        /// <summary>域扭曲最大位移（米）。</summary>
        private const float WarpMeters = 1.5f;

        /// <summary>噪声上浮速度（米/秒）。</summary>
        private const float FlowSpeed = 0.75f;

        /// <summary>自阴影强度；v7 降到 0.30，密集区不再发黑。</summary>
        private const float SelfShadow = 0.30f;

        /// <summary>深核 = 主体色 × 0.82。</summary>
        private const float DeepColorScale = 0.82f;

        /// <summary>亮边 = 主体色向白色插值 35%。</summary>
        private const float RimColorWhiten = 0.35f;

        private const string TintColorProperty = "_TintColor";
        private const string ColorProperty = "_Color";
        private const string BaseColorProperty = "_BaseColor";
        private const string DeepColorProperty = "_DeepColor";
        private const string RimColorProperty = "_RimColor";
        private const string AmbientColorProperty = "_AmbientColor";
        private const string DensityProperty = "_Density";
        private const string BasePosProperty = "_BasePos";
        private const string UpProperty = "_Up";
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
        private const string BottomRadiusProperty = "_BottomRadius";
        private const string TopRadiusProperty = "_TopRadius";
        private const string GrowProperty = "_Grow";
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
        private float _age;
        private bool _initialized;
        private bool _isVolumeMaterial;
        private Vector3 _basePos;
        private Vector3 _up = Vector3.up;
        /// <summary>烟柱轴（世界坐标，单位向量）：整根烟柱绕底部锚点绕到这里；初值 = up。</summary>
        private Vector3 _leanAxis = Vector3.up;
        private Vector3 _center;
        private Vector3 _boxSize;
        private float _height = 30f;
        private float _bottomRadius = 0.175f;
        private float _topRadius = 4.5f;
        private float _windLeanDegMax = DefaultWindLeanDegMax;
        private float _topWidth = 9f;
        private float _paramRefreshAt;
        private float _grow;
        private Vector3 _leanTarget;
        private Vector3 _leanWorld;
        private float _windSpread;
        private bool _windInitialized;
        private bool _windLogged;
        private float _nextWindSampleTime;
        private float _shutdownElapsed;
        private float _shutdownDuration = DefaultFadeOutSeconds;
        private bool _shuttingDown;
        private Transform _follow;
        private float _footOffset;
        private bool _following;
        private int _steps = 48;
        private int _octaves = 5;
        private float _density = DefaultDensity;
        private float _soft = SoftDistance;
        private float _nearFade = NearFadeMeters;
        private float _insideBlend;
        private float _seed;
        private bool _depthAvailable = true;
        private bool _evicted;

        /// <summary>锚点与当前基准差小于该平方值（1 mm）时视为静止，跳过跟随计算。</summary>
        private const float AnchorEpsilonSqr = 1e-6f;

        /// <summary>屏幕覆盖盒相对烟柱/相机的余量（米）。</summary>
        private const float CoverMargin = 2f;

        /// <summary>盒体（Transform）是否需要重写；锚点/烟柱轴静止时跳过，节省每帧写入。</summary>
        private bool _boxDirty = true;

        /// <summary>当前屏幕覆盖盒的半径；-1 表示尚未计算。</summary>
        private float _coverRadius = -1f;

        /// <summary>生长/生命周期进度 0..1（未初始化时为 0）。</summary>
        public float Age01
        {
            get { return _initialized ? Mathf.Clamp01(_grow) : 0f; }
        }

        /// <summary>当前盒尺寸（供调试/外部读取）。</summary>
        public Vector3 BoxSize
        {
            get { return _boxSize; }
        }

        /// <summary>是否仍在跟随目标（关闭后冻结原地）。</summary>
        public bool IsFollowing
        {
            get { return _following; }
        }

        /// <summary>烟源所属的 EVA 模块；被 maxSmokes 上限驱逐时用它回调关闭开关。未挂 owner 时为 null。</summary>
        public ModuleRescueSmoke Owner { get; set; }

        /// <summary>
        /// 标记「因 maxSmokes 上限被驱逐」。Destroy 前由 <see cref="RescueSmokeAddon.EnforceLimit"/> 调用，
        /// <see cref="OnDestroy"/> 会回调 owner 把 smokeActive 复位，避免模块巡检时再补建形成创建/销毁死循环。
        /// </summary>
        public void MarkEvicted()
        {
            _evicted = true;
        }

        /// <summary>兼容旧调用的无跟随重载。</summary>
        public void Init(Vector3 worldPos, RescueSmokeConfig cfg)
        {
            Init(worldPos, cfg, null, 0f);
        }

        /// <summary>
        /// 初始化烟源：记录锚点、跟随目标、盒尺寸、材质与开关参数。
        /// <paramref name="follow"/> 非空时每帧把锚点平滑移到其脚底；
        /// <paramref name="footOffset"/> 是「目标位置 - up * footOffset」的脚底偏移（米）。
        /// </summary>
        public void Init(Vector3 worldPos, RescueSmokeConfig cfg, Transform follow, float footOffset)
        {
            RescueSmokeConfig effective = cfg ?? new RescueSmokeConfig();

            float topWidth = Mathf.Clamp(Sanitize(effective.topWidth, 9f), 0.5f, 40f);
            float bottomWidth = Mathf.Clamp(Sanitize(effective.bottomWidth, 0.35f), 0.2f, topWidth);
            float height = Mathf.Clamp(Sanitize(effective.height, 30f), 4f, 120f);
            float fadeOut = Mathf.Clamp(Sanitize(effective.fadeOut, DefaultFadeOutSeconds), 3f, 60f);
            // 0 是合法值（= 不倾斜），所以用 SanitizeScale 而不是 Sanitize。
            float windLeanDegMax = Mathf.Clamp(
                SanitizeScale(effective.windLeanDegMax, DefaultWindLeanDegMax),
                0f,
                MaxWindLeanDeg);

            _baseColor = new Color(
                SanitizeColor(effective.r, 1f),
                SanitizeColor(effective.g, 0.35f),
                SanitizeColor(effective.b, 0f),
                1f);
            _age = 0f;
            _grow = 0f;
            _shuttingDown = false;
            _shutdownElapsed = 0f;
            _shutdownDuration = fadeOut;
            _initialized = true;

            _basePos = new Vector3(worldPos.x, worldPos.y, worldPos.z);
            // KSP 飞行场景的世界 y 轴是行星极轴，不是当地「上」；烟柱必须沿当地地表法线。
            _up = ResolveUp(worldPos);
            // 初始烟柱轴 = 当地 up；UpdateWindLean 会绕底部锚点把它平滑转向风的下风方向。
            _leanAxis = _up;
            _height = height;
            _bottomRadius = bottomWidth * 0.5f;
            _topRadius = topWidth * 0.5f;
            _topWidth = topWidth;
            _windLeanDegMax = windLeanDegMax;

            // 盒宽只覆盖烟柱自身；倾斜由整根烟柱（OBB）绕底部旋转承担，不再按倾角预留宽度。
            float width = topWidth * 1.5f + 4f;
            _boxSize = new Vector3(width, height, width);
            _center = _basePos + _leanAxis * (height * 0.5f);

            _follow = follow;
            _footOffset = SanitizeScale(footOffset, 0.9f);
            _following = follow != null;

            _insideBlend = 0f;
            _boxDirty = true;
            _coverRadius = -1f;
            _seed = Random.Range(0f, 1000f);
            _leanTarget = Vector3.zero;
            _leanWorld = Vector3.zero;
            _windInitialized = false;
            _windLogged = false;
            _nextWindSampleTime = 0f;
            ResolveQuality(effective.steps, out _steps, out _octaves);
            _density = DefaultDensity;
            _soft = SoftDistance;
            _nearFade = NearFadeMeters;

            // 初始先用一个盖住烟柱的大盒；第一帧 UpdateBox 会按相机距离再放大。
            float initialCover = Mathf.Max(height * 0.5f, width * 0.5f) + CoverMargin;
            transform.position = _center;
            transform.rotation = Quaternion.FromToRotation(Vector3.up, _leanAxis);
            transform.localScale = new Vector3(initialCover * 2f, initialCover * 2f, initialCover * 2f);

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

            ApplyMaterialState(CurrentIntensity());
            Debug.Log("[RescueSmoke] anchor base=" + _basePos + " up=" + _up);
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            _age += Time.deltaTime;
            RefreshDifficultyParams();
            UpdateFollow();
            UpdateWindLean();
            _grow = Mathf.MoveTowards(_grow, 1f, Time.deltaTime / GrowSeconds);

            if (_shuttingDown)
            {
                _shutdownElapsed += Time.deltaTime;
                if (_shutdownElapsed >= _shutdownDuration)
                {
                    Destroy(gameObject);
                    return;
                }
            }

            UpdateBox();
            ApplyMaterialState(CurrentIntensity());
        }

        /// <summary>
        /// 飞行中修改 KSP 难度选项（ESC → 设置 → 难度选项 → 求救烟雾）后实时生效：
        /// 每 0.5 s 读一次 <see cref="RescueSmokeParams.Current"/>，更新烟柱高度与最大倾角。
        /// 难度选项优先于 cfg/patch；读不到时保持当前值。
        /// </summary>
        private void RefreshDifficultyParams()
        {
            if (Time.time < _paramRefreshAt)
            {
                return;
            }

            _paramRefreshAt = Time.time + 0.5f;

            RescueSmokeParams current = RescueSmokeParams.Current;
            if (current == null)
            {
                return;
            }

            float height = Mathf.Clamp(current.height, 10f, 60f);
            float leanDegMax = Mathf.Clamp(current.windLeanDeg, 0f, MaxWindLeanDeg);
            if (float.IsNaN(height) || float.IsInfinity(height) ||
                float.IsNaN(leanDegMax) || float.IsInfinity(leanDegMax))
            {
                return;
            }

            _windLeanDegMax = leanDegMax;
            if (Mathf.Abs(height - _height) > 0.01f)
            {
                _height = height;
                // 盒宽只由顶宽决定（倾斜由 OBB 旋转承担），高度变化只改 y。
                _boxSize = new Vector3(_boxSize.x, _height, _boxSize.z);
                _boxDirty = true;
            }
        }

        /// <summary>让锚点以 0.12 s 时间常数平滑追到目标脚底；目标丢失后冻结在原地。</summary>
        private void UpdateFollow()
        {
            if (!_following)
            {
                return;
            }

            if (_follow == null)
            {
                // 目标被销毁（EVA 回收/场景卸载）：冻结当前锚点，让烟自然淡出。
                _following = false;
                return;
            }

            Vector3 raw = _follow.position - _follow.up * _footOffset;
            float errorSqr = (raw - _basePos).sqrMagnitude;
            if (errorSqr > MaxFollowErrorMeters * MaxFollowErrorMeters)
            {
                // 高速移动（跳伞下落/被撞飞/快速载具）：0.12 s 平滑会滞后十几米，直接对齐。
                _basePos = raw;
                _up = ResolveUp(_basePos);
                _boxDirty = true;
                return;
            }

            if (errorSqr <= AnchorEpsilonSqr)
            {
                // 已贴合：小绿人静止时不重复 Lerp / 写 Transform（材质噪声动画仍每帧更新）。
                return;
            }

            _basePos = Vector3.Lerp(
                _basePos,
                raw,
                FollowSmoothing.BlendFactor(Time.deltaTime, FollowTimeConstant));
            // up 变化很慢，只在锚点实际移动时重算。
            _up = ResolveUp(_basePos);
            _boxDirty = true;
        }

        /// <summary>
        /// 每 0.5 s 采样一次风（KWP → VEFX → 默认轻风），平滑 1.5 s；
        /// 去掉 up 分量后得到水平风速，按 <c>clamp(speed × 1.5, 0, _windLeanDegMax)</c> 换算倾角，
        /// 再把整根烟柱轴从 up 平滑倾向风的下风方向（Slerp，时间常数约 1.25 s）。
        /// 不累积位移：90° 时烟柱水平躺倒，顶部偏移 = 烟柱高度，不会发散。
        /// </summary>
        private void UpdateWindLean()
        {
            if (Time.time >= _nextWindSampleTime)
            {
                _nextWindSampleTime = Time.time + WindSampleSeconds;
                _leanTarget = WindSampler.Sample(_basePos, Planetarium.GetUniversalTime());
                if (!_windInitialized)
                {
                    _leanWorld = _leanTarget;
                    _windInitialized = true;
                }
            }

            if (!_windInitialized)
            {
                return;
            }

            _leanWorld = Vector3.Lerp(
                _leanWorld,
                _leanTarget,
                FollowSmoothing.BlendFactor(Time.deltaTime, WindSmoothSeconds));

            // 只保留水平分量：垂直风不应把整根烟柱抬离地面。
            Vector3 windXZ = _leanWorld - _up * Vector3.Dot(_leanWorld, _up);
            float speed = windXZ.magnitude;

            // v11：风越大越散——6 m/s 起、60 m/s 满：密度最多 -60%，顶部扩散半径最多 +180%。
            // 同时把密度盒 x/z 加宽，避免扩散半径超出盒宽被裁出直边（“烟外面套了一层”）。
            float spread = Mathf.Clamp01((speed - 6f) / 54f);
            if (Mathf.Abs(spread - _windSpread) > 0.002f)
            {
                _windSpread = spread;
                UpdateDensityBoxWidth();
            }
            float targetDeg = Mathf.Clamp(
                speed * WindMath.DegreesPerMeterPerSecond, 0f, _windLeanDegMax);
            Vector3 horizDir = speed > 1e-3f ? windXZ / speed : Vector3.zero;
            float rad = targetDeg * Mathf.Deg2Rad;
            Vector3 targetAxis = horizDir.sqrMagnitude > 1e-6f
                ? (_up * Mathf.Cos(rad) + horizDir * Mathf.Sin(rad)).normalized
                : _up;

            Vector3 nextAxis = Vector3.Slerp(
                _leanAxis,
                targetAxis,
                1f - Mathf.Exp(-Time.deltaTime * LeanSmoothRate));

            // 足够接近时吸附到目标，避免 Slerp 渐近导致每帧重写 Transform。
            if ((nextAxis - targetAxis).sqrMagnitude <= 1e-10f)
            {
                nextAxis = targetAxis;
            }

            if ((nextAxis - _leanAxis).sqrMagnitude > 1e-12f)
            {
                _leanAxis = nextAxis;
                _boxDirty = true;
            }

            if (!_windLogged)
            {
                _windLogged = true;
                Debug.Log("[RescueSmoke] wind lean=" + targetDeg.ToString("F1") +
                          "° axis=" + _leanAxis + " speed=" + speed.ToString("F2") + " m/s");
            }
        }

        /// <summary>
        /// 按当前风速扩散量重算密度盒 x/z：加宽到能容纳放大后的顶部扩散半径，避免噪声被盒边裁出直边。
        /// </summary>
        private void UpdateDensityBoxWidth()
        {
            float effectiveTopRadius = _topRadius * (1f + 1.8f * _windSpread);
            float width = Mathf.Max(_topWidth * 1.5f + 4f, effectiveTopRadius * 2f + 6f);
            if (Mathf.Abs(width - _boxSize.x) > 0.05f)
            {
                _boxSize = new Vector3(width, _boxSize.y, width);
                _boxDirty = true;
            }
        }

        /// <summary>请求关闭：停止跟随，进入淡出计时，到点销毁。可重复调用。</summary>
        public void BeginShutdown()
        {
            if (_shuttingDown)
            {
                return;
            }

            _shuttingDown = true;
            _following = false;
            _shutdownElapsed = 0f;
            _shutdownDuration = Mathf.Clamp(
                _shutdownDuration > 0f ? _shutdownDuration : DefaultFadeOutSeconds,
                3f,
                60f);
        }

        /// <summary>
        /// 维护烟柱中心与屏幕覆盖盒。
        /// mesh 的 Transform 是「覆盖盒」：放大到包住烟柱和相机，让 Cull Front 的内表面
        /// 始终覆盖屏幕；shader 里的 <c>_BoxSize</c>/<c>_Center</c> 与 <c>_Up</c>（= 烟柱轴）
        /// 才是烟柱密度盒。覆盖盒若与烟柱同尺寸，相机进出盒体时可见背面范围突变，烟会被盒边切掉一块。
        /// </summary>
        private void UpdateBox()
        {
            bool moved = _boxDirty;
            if (moved)
            {
                // 整根烟柱绕底部锚点倾斜：中心 = base + leanAxis × H/2。
                _center = _basePos + _leanAxis * (_height * 0.5f);
                _boxDirty = false;
            }

            Camera cam = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            Vector3 camPos = cam != null ? cam.transform.position : _center;

            float radius = Mathf.Max(_height * 0.5f + CoverMargin, _boxSize.x * 0.5f + CoverMargin);
            radius = Mathf.Max(radius, Vector3.Distance(camPos, _center) + CoverMargin);

            if (moved || Mathf.Abs(radius - _coverRadius) > 0.05f)
            {
                _coverRadius = radius;
                transform.position = _center;
                transform.rotation = Quaternion.FromToRotation(Vector3.up, _leanAxis);
                transform.localScale = new Vector3(radius * 2f, radius * 2f, radius * 2f);
            }

            if (cam != null)
            {
                Vector3 rel = camPos - _basePos;
                float along = Vector3.Dot(rel, _leanAxis);
                Vector3 radial = rel - _leanAxis * along;
                float radialLimit = _boxSize.x * 0.5f + 0.25f;
                bool inside = along >= -0.25f && along <= _height + 0.25f &&
                              radial.sqrMagnitude <= radialLimit * radialLimit;
                _insideBlend = Mathf.MoveTowards(_insideBlend, inside ? 1f : 0f, Time.deltaTime * 2f);

                _depthAvailable = (cam.depthTextureMode & DepthTextureMode.Depth) != 0;
            }
        }

        /// <summary>
        /// 当地地表法线（世界坐标）。KSP 飞行场景的世界 y 轴是行星固定坐标极轴，
        /// 与当地 up 在赤道附近接近垂直，绝不能当烟柱高度轴用。
        /// </summary>
        private static Vector3 ResolveUp(Vector3 worldPos)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            if (body != null)
            {
                Vector3d up = FlightGlobals.getUpAxis(body, (Vector3d)worldPos);
                if (up.sqrMagnitude > 1e-8)
                {
                    Vector3 result = (Vector3)up;
                    return result.normalized;
                }
            }

            return Vector3.up;
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }

            if (_evicted && Owner != null)
            {
                Owner.OnSmokeEvicted(this);
            }
        }

        /// <summary>启动淡入 1.5 s × 关闭淡出（线性）。</summary>
        private float CurrentIntensity()
        {
            float fadeIn = FadeInSeconds > 0f
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_age / FadeInSeconds))
                : 1f;
            float fadeOut = 1f;
            if (_shuttingDown)
            {
                fadeOut = 1f - Mathf.Clamp01(_shutdownElapsed / Mathf.Max(_shutdownDuration, 0.001f));
            }

            return fadeIn * fadeOut;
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
        /// 把盒参数、半径、生长、年龄、光照与颜色 ramp 写给 raymarch 材质。
        /// <paramref name="alpha"/> 用于开关淡入/淡出（乘进消光系数）。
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

            // v7：深核/亮边直接从主体色推导，不再写死色板——主体更暖、深核不脏。
            Color deepColor = _baseColor * DeepColorScale;
            Color rimColor = Color.Lerp(_baseColor, Color.white, RimColorWhiten);

            _material.SetColor(BaseColorProperty, _baseColor);
            _material.SetColor(DeepColorProperty, deepColor);
            _material.SetColor(RimColorProperty, rimColor);
            _material.SetColor(AmbientColorProperty, ambientColor);
            // v11：风越大烟越散——6 m/s 起、60 m/s 满：密度最多 -60%，顶部扩散半径最多 +180%。
            _material.SetFloat(DensityProperty, _density * Mathf.Clamp01(alpha) * (1f - 0.60f * _windSpread));
            _material.SetVector(BasePosProperty, new Vector4(_basePos.x, _basePos.y, _basePos.z, 0f));
            // v8：_Up 传倾斜后的烟柱轴，整根烟柱绕底部锚点倾斜；shader 的局部基/高度轴随之旋转。
            _material.SetVector(UpProperty, new Vector4(_leanAxis.x, _leanAxis.y, _leanAxis.z, 0f));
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
            _material.SetFloat(BottomRadiusProperty, _bottomRadius);
            _material.SetFloat(TopRadiusProperty, _topRadius * (1f + 1.8f * _windSpread));
            _material.SetFloat(GrowProperty, Mathf.Clamp01(_grow));
            // v8：倾斜已由 _Up（烟柱轴）承担，_Lean 的弯曲偏移不再需要，固定传零。
            _material.SetVector(LeanProperty, Vector4.zero);
            _material.SetVector(WindOffsetProperty, Vector4.zero);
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
            sunIntensity = 0.85f;
            ambient = 0.50f;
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
            sunIntensity = Mathf.Lerp(0.05f, 0.85f, daylight);
            ambient = Mathf.Lerp(0.12f, 0.50f, daylight);
            ambientColor = Color.Lerp(new Color(0.20f, 0.24f, 0.32f), new Color(0.55f, 0.65f, 0.82f), daylight);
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

        /// <summary>0 是合法值（= 偏移 0），只拒绝负数/NaN/Infinity。</summary>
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
