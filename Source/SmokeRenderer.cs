// Rescue Smoke V5.5 — Planetary Surface-Locked & Frame-Rate-Independent Continuous Plume Simulation
// Root-cause fixes for camera-move flow anomalies & eruption rate steadiness:
//   1) Planetary surface-locked coordinate frame via CelestialBody.GetWorldSurfacePosition(lat0, lon0, alt0):
//      Every filament node and 3D noise phase is stored relative to a fixed pin on the planet's surface,
//      100% immune to KSP FloatingOrigin micro-shifts, Krakensbane, and camera-focus coordinate adjustments!
//   2) Monotonic incremental 3D texture advection (offset += vel * fixedDt, NEVER vel * totalTime!)
//      matched 1:1 to plume transport velocity so wind lulls NEVER cause backward suction/reversal!
//   3) 50 Hz fixed-timestep physics accumulator with sub-frame interpolation so eruption rate is
//      rock-steady regardless of FPS fluctuations during camera rotation!
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RescueSmoke
{
    public struct V5SpineNode
    {
        public Vector3 worldPos;
        public float radius;
        public float ageFrac;
        public float densityWeight;
        public float arcDist;
        public float columnId;
    }

    public class SmokeRenderer : MonoBehaviour
    {
        private const float WindSampleSeconds = 0.4f;
        private const float ParamRefreshSeconds = 0.5f;
        private const float EvictFadeSeconds = 1.5f;
        private const int MaxSimParticles = 180;
        private const float PlumeLifeSeconds = 13.5f;
        private const float FixedSimDt = 0.02f; // 50 Hz frame-rate-independent simulation step

        public static readonly List<SmokeRenderer> Active = new List<SmokeRenderer>();
        public ModuleRescueSmoke Owner { get; set; }

        private struct FilamentPt
        {
            public Vector3 relPos; // position relative to planetary surface anchor (immune to FloatingOrigin!)
            public Vector3 vel;    // last velocity for smooth sub-frame render interpolation
            public Vector3 jetVel;
            public float birthTime;
            public float maxLife;
        }

        private readonly FilamentPt[] _ring = new FilamentPt[MaxSimParticles];
        private int _head;
        private int _count;

        private RescueSmokeConfig _cfg;
        private Transform _anchor;
        private float _footOffset;
        private Vector3 _sourceWorld;
        private Vector3 _prevSourceRel;
        private SmokeStick _stick;
        private UnderwaterBubbles _waterBubbles;
        private NozzleSparks _nozzleSparks;
        private bool _initialized;
        private bool _emitting;
        private bool _evicted;
        private float _evictFade;
        private float _evictFadeDuration;
        private bool _isDetachedBeacon;
        private float _detachedBurnRemaining;

        // Planetary surface pin (lat/lon/alt locked to ground at birth)
        private CelestialBody _originBody;
        private double _originLat;
        private double _originLon;
        private double _originAlt;
        private Vector3 _groundAnchorWorld;
        private bool _hasSurfacePin;

        private float _simTime;
        private float _simAccum;
        private float _spawnTimer;
        private Vector3 _lastSpawnRel;
        private float _nextWindSample;
        private float _nextParamRefresh;
        private float _nextStateLog;
        private uint _columnSeed;
        private float _columnIdFloat;

        private Vector3 _rawWind;
        private Vector3 _targetWind;
        private Vector3 _smoothedWind;
        private Vector3 _upAxis = Vector3.up;
        private Vector3 _nozzleAxis = Vector3.up;

        // 通用物理环境状态（完全由实时大气密度与当地重力推导，不绑定任何星球名，兼容任意 Mod 星球）
        private const float KerbinSeaLevelDensity = 1.225f;
        private const float KerbinSeaLevelGravity = 9.81f;
        private const float VacuumAtmThreshold = 0.002f;

        private bool _envIsVacuum;
        private bool _envHasOcean;
        private bool _envNozzleUnderwater;
        private float _envSubmersionDepth;
        private float _envWaterSurfaceAlt;
        private float _envPressureAtm = 1f;
        private float _envRhoNorm = 1f;
        private float _envGravityG = 1f;
        private float _envJetTau = 0.24f;
        private float _envBuoyancyScale = 1f;
        private float _envWindCoupleSec = 0.50f;
        private float _envRadiusScale = 1f;
        private float _envDensityScale = 1f;

        // Relative monotonic 3D noise offsets (world upload = _groundAnchorWorld + _relFlowOffset)
        private Vector3 _relFlowOffset;
        private Vector3 _relJetOffset;

        private static int _nextColumnCounter = 1;

        public bool IsEmitting { get { return _emitting; } }
        public int PuffCount { get { return _count; } }
        public bool Initialized { get { return _initialized; } }
        public RescueSmokeConfig Config { get { return _cfg; } }
        public Vector3 SourcePoint { get { return _sourceWorld; } }
        public Vector3 NozzleAxis { get { return _nozzleAxis; } }
        public Vector3 UpAxis { get { return _upAxis; } }
        public SmokeStick Stick { get { return _stick; } }
        public Vector3 RawWind { get { return _rawWind; } }
        public Vector3 SmoothedWind { get { return _smoothedWind; } }
        public bool IsVacuum { get { return _envIsVacuum; } }
        public bool IsUnderwater { get { return _envNozzleUnderwater; } }
        public float SubmersionDepthM { get { return _envSubmersionDepth; } }
        public float WaterSurfaceAltM { get { return _envWaterSurfaceAlt; } }
        public float LocalPressureAtm { get { return _envPressureAtm; } }
        public float LocalRhoNorm { get { return _envRhoNorm; } }
        public float LocalGravityG { get { return _envGravityG; } }

        public Vector3 WorldFlowOffset
        {
            get
            {
                Vector3 flowVel = _upAxis * (1.15f * _envBuoyancyScale) + _smoothedWind * 0.96f;
                return _groundAnchorWorld + _relFlowOffset + flowVel * _simAccum;
            }
        }

        public Vector3 WorldJetOffset
        {
            get
            {
                Vector3 jetVel = _nozzleAxis * 4.45f + _upAxis * 0.70f;
                return _groundAnchorWorld + _relJetOffset + jetVel * _simAccum;
            }
        }

        public uint ColumnSeed { get { return _columnSeed; } }

        public float EvictFade01
        {
            get
            {
                return _evictFade > 0f
                    ? Mathf.Clamp01(_evictFade / Mathf.Max(_evictFadeDuration, 1e-3f))
                    : 1f;
            }
        }

        public void MarkEvicted()
        {
            _evicted = true;
        }

        public void Init(Vector3 worldPos, RescueSmokeConfig cfg, Transform anchor, float footOffset)
        {
            _cfg = cfg ?? new RescueSmokeConfig();
            _anchor = anchor;
            _footOffset = footOffset;
            _sourceWorld = worldPos;
            _emitting = true;
            _simTime = 0f;
            _simAccum = 0f;
            _spawnTimer = 999f;
            _head = 0;
            _count = 0;
            _relFlowOffset = Vector3.zero;
            _relJetOffset = Vector3.zero;

            _columnSeed = (uint)UnityEngine.Random.Range(1000, 9999999);
            _columnIdFloat = (_nextColumnCounter++ % 1024) + 1f;

            _stick = SmokeStick.Create(_anchor);
            if (_stick != null)
            {
                _stick.SetFadeSeconds(_cfg.stickFadeSeconds);
                _stick.Show();
                _sourceWorld = _stick.NozzlePosition;
                _nozzleAxis = _stick.NozzleAxis;
            }

            _waterBubbles = UnderwaterBubbles.Create(transform);
            _nozzleSparks = NozzleSparks.Create(transform);
            if (_nozzleSparks != null) _nozzleSparks.TriggerIgnitionBurst();

            InitSurfacePin(_sourceWorld);
            UpdateGroundAnchorWorld();
            SampleEnvironment(_sourceWorld);

            Vector3 initRel = _sourceWorld - _groundAnchorWorld;
            _prevSourceRel = initRel;
            _lastSpawnRel = initRel;
            _initialized = true;

            if (!Active.Contains(this)) Active.Add(this);
            Debug.Log("[RescueSmoke][V5.5] surface-locked plume started at " + _sourceWorld +
                      " (anchor=" + (anchor != null ? anchor.name : "static") + ")");
        }

        private void InitSurfacePin(Vector3 worldPos)
        {
            _originBody = FlightGlobals.currentMainBody;
            if (_originBody != null)
            {
                _originBody.GetLatLonAlt((Vector3d)worldPos, out _originLat, out _originLon, out _originAlt);
                _hasSurfacePin = true;
            }
            else
            {
                _groundAnchorWorld = worldPos;
                _hasSurfacePin = false;
            }
        }

        private void UpdateGroundAnchorWorld()
        {
            if (_hasSurfacePin && _originBody != null && _originBody == FlightGlobals.currentMainBody)
            {
                _groundAnchorWorld = (Vector3)_originBody.GetWorldSurfacePosition(_originLat, _originLon, _originAlt);
            }
            else if (_originBody != FlightGlobals.currentMainBody && FlightGlobals.currentMainBody != null)
            {
                InitSurfacePin(_sourceWorld);
                _groundAnchorWorld = (Vector3)_originBody.GetWorldSurfacePosition(_originLat, _originLon, _originAlt);
            }
        }

        public void BeginShutdown()
        {
            _emitting = false;
            if (_stick != null)
            {
                _stick.SetBeaconActive(false);
                _stick.Hide();
            }
        }

        /// <summary>
        /// 小绿人遇难时转为独立遗留信标：烟雾棒脱离小绿人自由落地/海面漂浮，持续冒烟并双闪求救灯，
        /// 燃料燃尽后自动熄灭并回收，杜绝永久滞留。
        /// </summary>
        public void DetachAsMemorialBeacon(float burnSeconds, Vector3 inheritedVelocity)
        {
            if (_isDetachedBeacon) return;
            _isDetachedBeacon = true;
            _detachedBurnRemaining = Mathf.Clamp(burnSeconds, 15f, 300f);
            _anchor = null;
            Owner = null;
            _emitting = true;

            if (_stick != null)
            {
                _stick.DetachAsDroppedBeacon(inheritedVelocity);
            }

            Debug.Log("[RescueSmoke] detached as memorial distress beacon (" + _detachedBurnRemaining.ToString("F0") + "s burn)");
        }

        public void BeginEvictFade()
        {
            float duration = _cfg != null ? _cfg.evictFadeSeconds : EvictFadeSeconds;
            if (duration <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            BeginShutdown();
            _evictFadeDuration = duration;
            _evictFade = duration;
        }

        public void Revive()
        {
            _evictFade = 0f;
            _evictFadeDuration = 0f;
            _evicted = false;
            _emitting = true;
            if (_stick != null)
            {
                _stick.Show();
                _stick.SetBeaconActive(true);
            }
            if (_nozzleSparks != null)
            {
                _nozzleSparks.TriggerIgnitionBurst();
            }
        }

        private void Update()
        {
            if (!_initialized) return;

            float realtime = Time.time;
            if (realtime >= _nextParamRefresh)
            {
                _nextParamRefresh = realtime + ParamRefreshSeconds;
                V5Cfg.ApplyUserParams();
            }

            // 1. Update planetary surface pin world position FIRST (absorbs ALL FloatingOrigin/Krakensbane/camera shifts!)
            UpdateGroundAnchorWorld();

            // 2. Read current nozzle world position & compute pure ground-relative nozzle offset
            if (_isDetachedBeacon)
            {
                if (_emitting && !FlightDriver.Pause)
                {
                    _detachedBurnRemaining -= Time.deltaTime;
                    if (_detachedBurnRemaining <= 0f)
                    {
                        BeginShutdown();
                    }
                }
            }
            else if (_anchor == null && _emitting)
            {
                // 小绿人已登舱或部件被销毁：立刻停止发射并平滑收回烟雾棒，绝不在舱门外悬空残留
                BeginShutdown();
            }

            if (_stick != null)
            {
                _sourceWorld = _stick.NozzlePosition;
                _nozzleAxis = _stick.NozzleAxis;
            }
            else if (_anchor != null)
            {
                _sourceWorld = _anchor.position - _anchor.up * _footOffset;
            }

            Vector3 currSourceRel = _sourceWorld - _groundAnchorWorld;

            // Re-center surface pin gently only if Kerbal walks/flies > 2 km away from initial pin (preserves float32 precision)
            if (currSourceRel.sqrMagnitude > 2000f * 2000f && _hasSurfacePin && _originBody != null)
            {
                Vector3 oldAnchor = _groundAnchorWorld;
                InitSurfacePin(_sourceWorld);
                UpdateGroundAnchorWorld();
                Vector3 anchorDelta = oldAnchor - _groundAnchorWorld;
                for (int i = 0; i < _count; i++)
                {
                    int idx = (_head + i) % MaxSimParticles;
                    _ring[idx].relPos += anchorDelta;
                }
                _prevSourceRel += anchorDelta;
                _lastSpawnRel += anchorDelta;
                _relFlowOffset += anchorDelta;
                _relJetOffset += anchorDelta;
                currSourceRel = _sourceWorld - _groundAnchorWorld;
            }

            _upAxis = ResolveUp(_sourceWorld);
            if (_nozzleAxis.sqrMagnitude < 1e-6f) _nozzleAxis = _upAxis;
            else _nozzleAxis.Normalize();

            double ut = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0.0;
            if (realtime >= _nextWindSample)
            {
                _nextWindSample = realtime + WindSampleSeconds;
                SampleEnvironment(_sourceWorld);

                if (_envIsVacuum)
                {
                    _rawWind = Vector3.zero;
                    _targetWind = Vector3.zero;
                }
                else
                {
                    Vector3 w = WindSampler.Sample(_sourceWorld, ut, _cfg.windChainHysteresis, _cfg.windNfScale);
                    _rawWind = w;

                    V5Config vc = V5Cfg.Current;
                    w *= vc.windScale;
                    float mag = w.magnitude;
                    if (vc.windMaxSpeed > 0.1f && mag > vc.windMaxSpeed)
                    {
                        w *= (vc.windMaxSpeed / mag);
                    }

                    if (_simTime < 0.05f && _smoothedWind.sqrMagnitude < 1e-4f)
                    {
                        _smoothedWind = w;
                    }
                    _targetWind = w;
                }
            }

            // 若用户在设置中把风力影响拉到 0，立刻把目标风归零，无需等待下一次采样节拍
            if (V5Cfg.Current != null && V5Cfg.Current.windScale <= 0.001f)
            {
                _targetWind = Vector3.zero;
            }

            // 每帧（内部 0.08 s 缓存）刷新动态海面高度，实时贴合 OceanWaves / Scatterer 等动态波浪
            if (_envHasOcean && FlightGlobals.currentMainBody != null)
            {
                double surfaceAlt = OceanSurfaceSampler.SampleSurfaceAltitude(
                    FlightGlobals.currentMainBody, _sourceWorld, ut, Owner != null ? Owner.part : null);
                _envWaterSurfaceAlt = (float)surfaceAlt;
                double nozzleAlt = FlightGlobals.getAltitudeAtPos((Vector3d)_sourceWorld, FlightGlobals.currentMainBody);
                _envNozzleUnderwater = nozzleAlt < surfaceAlt;
                _envSubmersionDepth = _envNozzleUnderwater ? Mathf.Max(0f, (float)(surfaceAlt - nozzleAlt)) : 0f;
            }

            // 同步水下气泡粒子流（仅喷口浸没水下时发射，气泡到达动态海平面立即破裂）
            if (_waterBubbles != null)
            {
                _waterBubbles.Sync(_sourceWorld, _upAxis, _nozzleAxis,
                    _emitting && _envNozzleUnderwater, _envGravityG,
                    _groundAnchorWorld, _originAlt, _envWaterSurfaceAlt, Time.deltaTime);
            }

            // 同步喷口火星粒子流（仅大气非水下发烟时喷出细微点火与持续火星）
            if (_nozzleSparks != null)
            {
                _nozzleSparks.Sync(_sourceWorld, _upAxis, _nozzleAxis, _smoothedWind,
                    _emitting && !_envIsVacuum && !_envNozzleUnderwater, _envGravityG, Time.deltaTime);
            }

            // 3. Frame-rate-independent 50 Hz fixed-timestep simulation loop
            if (!FlightDriver.Pause && Time.deltaTime > 0f)
            {
                float frameDt = Mathf.Min(Time.deltaTime, 0.12f);
                _simAccum += frameDt;
                int stepsToRun = Mathf.Min(Mathf.FloorToInt(_simAccum / FixedSimDt), 8);
                if (stepsToRun > 0)
                {
                    for (int s = 0; s < stepsToRun; s++)
                    {
                        float subFrac = (float)(s + 1) / stepsToRun;
                        Vector3 interpSourceRel = Vector3.Lerp(_prevSourceRel, currSourceRel, subFrac);
                        StepFixed(FixedSimDt, interpSourceRel);
                        _simAccum -= FixedSimDt;
                    }
                    if (_simAccum < 0f || _simAccum > FixedSimDt) _simAccum = 0f;
                    _prevSourceRel = currSourceRel;
                }
            }

            if (!_emitting && _count == 0)
            {
                Destroy(gameObject);
                return;
            }

            if (_cfg.stateLogIntervalSec > 0f && realtime >= _nextStateLog)
            {
                _nextStateLog = realtime + _cfg.stateLogIntervalSec;
                Debug.Log("[RescueSmoke][V5.5] state: pts=" + _count +
                          " windSrc=" + WindSampler.LastSource +
                          " windMag=" + _smoothedWind.magnitude.ToString("F2") + "m/s");
            }

            if (_evictFade > 0f)
            {
                _evictFade -= Time.deltaTime;
                if (_evictFade <= 0f)
                {
                    _evictFade = 0f;
                    Destroy(gameObject);
                }
            }
        }

        private void StepFixed(float dt, Vector3 sourceRel)
        {
            _simTime += dt;
            V5Config vc = V5Cfg.Current;

            // Smooth physical wind inertia: apply exponential smoothing FIRST, then clamp acceleration <= 12 m/s^2
            // (Previous bug clamped windDiff BEFORE multiplying by dt/tau, throttling wind response to 0.12 m/s per second!)
            float tau = Mathf.Max(vc.windSmoothTau, 0.25f);
            Vector3 windDiff = _targetWind - _smoothedWind;
            Vector3 windStep = windDiff * (1f - Mathf.Exp(-dt / tau));
            float maxDelta = 12.0f * dt;
            if (windStep.magnitude > maxDelta)
            {
                windStep = windStep.normalized * maxDelta;
            }
            _smoothedWind += windStep;
            if (_targetWind.sqrMagnitude < 1e-6f && _smoothedWind.sqrMagnitude < 0.0025f)
            {
                _smoothedWind = Vector3.zero;
            }
            float windMag = _smoothedWind.magnitude;

            // Monotonic forward 3D texture advection matched to actual smoke transport speed!
            if (_envNozzleUnderwater && _envSubmersionDepth > 0.8f)
            {
                float waterFlowUp = 2.45f * Mathf.Clamp(Mathf.Pow(_envGravityG, 0.45f), 0.35f, 1.8f);
                _relFlowOffset += (_upAxis * waterFlowUp + _smoothedWind * 0.15f) * dt;
            }
            else
            {
                _relFlowOffset += (_upAxis * (1.15f * _envBuoyancyScale) + _smoothedWind * 0.96f) * dt;
            }
            _relJetOffset += (_nozzleAxis * 4.45f + _upAxis * (0.70f * _envBuoyancyScale)) * dt;

            Vector3 sideA = Vector3.Cross(_upAxis, Vector3.forward);
            if (sideA.sqrMagnitude < 1e-4f) sideA = Vector3.Cross(_upAxis, Vector3.right);
            sideA.Normalize();
            Vector3 sideB = Vector3.Cross(_upAxis, sideA).normalized;

            Vector3 headCenterRel;
            float headRadius;
            bool hasHeadAvoid = ResolveHelmetSphereRel(out headCenterRel, out headRadius);
            float headOuterRadius = headRadius + 0.045f;

            Vector3 torsoCenterRel;
            float torsoRadius;
            bool hasTorsoAvoid = ResolveTorsoSphereRel(out torsoCenterRel, out torsoRadius);
            float torsoOuterRadius = torsoRadius + 0.055f;

            // 构造水平横向参考轴：有风时优先对齐“垂直于风向的水平横向轴”，使大尺度蛇行更贴合真实边界层风向摆动
            Vector3 windHoriz = Vector3.ProjectOnPlane(_smoothedWind, _upAxis);
            Vector3 windDirH = windHoriz.sqrMagnitude > 0.04f ? windHoriz.normalized : sideA;
            Vector3 crossWindH = Vector3.Cross(_upAxis, windDirH);
            if (crossWindH.sqrMagnitude < 1e-4f) crossWindH = sideB;
            else crossWindH.Normalize();

            int aliveStart = 0;
            for (int i = 0; i < _count; i++)
            {
                int idx = (_head + i) % MaxSimParticles;
                FilamentPt pt = _ring[idx];
                float age = _simTime - pt.birthTime;
                if (age >= pt.maxLife)
                {
                    aliveStart = i + 1;
                    continue;
                }

                float ageFrac = Mathf.Clamp01(age / pt.maxLife);
                float ptAlt = (float)_originAlt + Vector3.Dot(pt.relPos, _upAxis);
                bool ptUnderwater = _envHasOcean && ptAlt < _envWaterSurfaceAlt;

                float riseSpeed;
                float windCoupling;
                float wavePhase;
                float turbAmp;

                Vector3 meander;
                if (ptUnderwater)
                {
                    // 水下相：水体强阻力刹住喷口射流、不受空中风吹动、强浮力垂直上涌并伴随高频气泡翻腾
                    pt.jetVel *= Mathf.Exp(-dt / 0.065f);
                    riseSpeed = Mathf.Lerp(2.85f, 1.95f, ageFrac) * Mathf.Clamp(Mathf.Pow(_envGravityG, 0.45f), 0.35f, 1.8f);
                    windCoupling = 0f;
                    wavePhase = pt.birthTime * 2.40f + (_columnSeed & 1023) * 0.023f;
                    turbAmp = Mathf.Lerp(0.06f, 0.22f, ageFrac);
                    meander =
                        sideA * (Mathf.Sin(wavePhase) * turbAmp) +
                        _upAxis * (Mathf.Cos(wavePhase * 1.4f + 0.8f) * turbAmp * 0.50f) +
                        sideB * (Mathf.Cos(wavePhase * 1.1f) * turbAmp * 0.70f);
                }
                else
                {
                    pt.jetVel *= Mathf.Exp(-dt / _envJetTau);
                    riseSpeed = Mathf.Lerp(1.60f, 0.55f, Mathf.Sqrt(ageFrac)) * _envBuoyancyScale;

                    float wc = Mathf.Clamp01(age / _envWindCoupleSec);
                    windCoupling = wc * wc * (3f - 2f * wc);

                    float seedOff = (_columnSeed & 1023) * 0.037f;
                    float envFreq = Mathf.Lerp(0.65f, 1.15f, Mathf.Clamp01(_envBuoyancyScale));
                    float envAmp = Mathf.Clamp(_envBuoyancyScale, 0.35f, 1.35f);

                    // 1) 双频大尺度边界层涡旋蛇行（近源 0..1.2s 保持稳定，中下游随风速自然 S 形蜿蜒）
                    float meanderGrow = Mathf.SmoothStep(0.06f, 0.85f, ageFrac);
                    float pLow = pt.birthTime * (0.42f * envFreq) + age * 0.16f + seedOff;
                    float pMid = pt.birthTime * (0.93f * envFreq) + age * 0.34f + seedOff * 1.73f;
                    float crossWave = Mathf.Sin(pLow) * 0.68f + Mathf.Sin(pMid + 1.3f) * 0.32f;
                    float crossAmp = (0.28f * envAmp + 0.19f * windMag) * meanderGrow;

                    // 2) 中尺度垂直热对流/机械湍流起伏
                    float vertWave = Mathf.Cos(pLow * 1.27f + 0.7f) * 0.65f + Mathf.Sin(pMid * 1.15f) * 0.35f;
                    float vertAmp = (0.18f * envAmp + 0.075f * windMag) * meanderGrow;

                    // 3) 顺风向阵风速度脉动（形成自然的浓淡疏密团块感，打破死板均匀管状）
                    float gustWave = Mathf.Sin(pt.birthTime * 0.78f + seedOff * 2.1f);
                    float gustAmp = 0.11f * windMag * meanderGrow;

                    meander =
                        crossWindH * (crossWave * crossAmp) +
                        _upAxis * (vertWave * vertAmp) +
                        windDirH * (gustWave * gustAmp);
                }

                Vector3 vel = pt.jetVel + _upAxis * riseSpeed + _smoothedWind * windCoupling + meander;

                // 贴地边界层保护：防止大风下湍流起伏把非水下烟团压进地面切出死板直边
                if (!ptUnderwater && !_envNozzleUnderwater)
                {
                    float relH = Vector3.Dot(pt.relPos, _upAxis);
                    if (relH < 0.35f)
                    {
                        float vDown = Vector3.Dot(vel, _upAxis);
                        if (vDown < 0.15f)
                        {
                            vel += _upAxis * (0.15f - vDown) * Mathf.InverseLerp(0.35f, -0.10f, relH);
                        }
                    }
                }

                // 小绿人全身双球体绕流避让（头盔球 + 躯干背包球）：彻底防止烟雾穿模头盔或身体
                if (hasHeadAvoid)
                {
                    ApplySphereDeflection(ref pt.relPos, ref vel, headCenterRel, headRadius, headOuterRadius, _nozzleAxis, _upAxis);
                }
                if (hasTorsoAvoid)
                {
                    ApplySphereDeflection(ref pt.relPos, ref vel, torsoCenterRel, torsoRadius, torsoOuterRadius, _nozzleAxis, _upAxis);
                }

                pt.relPos += vel * dt;
                pt.vel = vel;
                _ring[idx] = pt;
            }

            if (aliveStart > 0)
            {
                _head = (_head + aliveStart) % MaxSimParticles;
                _count -= aliveStart;
            }

            bool switchingMount = _stick != null && _stick.IsSwitchingMount;
            if (_emitting && !switchingMount && (!_envIsVacuum || _envNozzleUnderwater))
            {
                float lifeSec = Mathf.Clamp(vc != null ? vc.plumeLifeSeconds : PlumeLifeSeconds, 6f, 25f);
                float spawnInterval = lifeSec / (MaxSimParticles - 8f); // exact accumulator, zero remainder loss!
                _spawnTimer += dt;
                float distMoved = (sourceRel - _lastSpawnRel).magnitude;

                if (_spawnTimer >= spawnInterval || distMoved >= 0.16f || _count == 0)
                {
                    if (_spawnTimer >= spawnInterval && _spawnTimer < spawnInterval * 3f)
                        _spawnTimer -= spawnInterval;
                    else
                        _spawnTimer = 0f;

                    if (_count >= MaxSimParticles)
                    {
                        _head = (_head + 1) % MaxSimParticles;
                        _count--;
                    }

                    float jetSpeed = (_stick != null && _stick.IsChuteDeployed) ? 5.4f : 4.45f;
                    int writeIdx = (_head + _count) % MaxSimParticles;
                    FilamentPt np;
                    np.relPos = sourceRel;
                    np.jetVel = _nozzleAxis * jetSpeed;
                    np.vel = np.jetVel + _upAxis * 1.60f;
                    np.birthTime = _simTime;
                    np.maxLife = lifeSec;
                    _ring[writeIdx] = np;
                    _count++;

                    _lastSpawnRel = sourceRel;
                }
            }
        }

        public void AppendSpineNodes(List<V5SpineNode> dst, int nodeBudget, V5Config vc)
        {
            if (dst == null || nodeBudget < 4) return;
            bool hasLiveSource = _emitting && (!_envIsVacuum || _envNozzleUnderwater);
            if (_count == 0 && !hasLiveSource) return;
            if (hasLiveSource && _count < 1) return;

            UpdateGroundAnchorWorld();

            float evict = EvictFade01;
            float radiusScale = (vc != null ? vc.radiusScale : 1f) * _envRadiusScale;

            int totalPts = _count + (hasLiveSource ? 1 : 0);
            if (totalPts < 2) return;

            int outN = Mathf.Min(nodeBudget, totalPts);
            Vector3 prevWorld = Vector3.zero;
            float cumArc = 0f;
            float ringFullGuard = Mathf.Clamp01((float)_count / (MaxSimParticles - 6f));

            for (int j = 0; j < outN; j++)
            {
                float lin = (float)j / (outN - 1);
                float u = Mathf.Pow(lin, 1.95f);
                float fIdx = u * (totalPts - 1);
                int i0 = Mathf.Clamp(Mathf.FloorToInt(fIdx), 0, totalPts - 1);
                int i1 = Mathf.Min(i0 + 1, totalPts - 1);
                float frac = fIdx - i0;

                Vector3 p0, p1;
                float a0, a1;
                SampleOrderedPointWorld(i0, out p0, out a0);
                SampleOrderedPointWorld(i1, out p1, out a1);

                Vector3 pos = Vector3.Lerp(p0, p1, frac);
                float ageFrac = Mathf.Lerp(a0, a1, frac);
                if (ringFullGuard > 0.92f && lin > 0.80f)
                {
                    float guardFade = Mathf.InverseLerp(0.80f, 1.0f, lin);
                    ageFrac = Mathf.Max(ageFrac, Mathf.Lerp(ageFrac, 1.0f, guardFade));
                }
                ageFrac = Mathf.Clamp01(ageFrac);

                if (j > 0)
                {
                    cumArc += (pos - prevWorld).magnitude;
                }
                prevWorld = pos;

                // 增强风致湍流扩散 + 沿弧长自然团块粗细起伏（打破死板均匀管状）
                float curWindMag = _smoothedWind.magnitude;
                float spreadGrow = (1.15f + 0.15f * curWindMag) * Mathf.Pow(ageFrac, 1.35f);
                float puffMod = 1f + 0.16f * Mathf.SmoothStep(0.08f, 0.55f, ageFrac) *
                                Mathf.Sin(cumArc * 0.42f + (_columnSeed & 1023) * 0.13f);
                float r = (0.026f + 0.185f * Mathf.Pow(cumArc, 0.74f) + spreadGrow) * puffMod;
                float tailFade = 1f - Mathf.SmoothStep(0.28f, 1.0f, ageFrac);
                float dWeight = Mathf.Pow(tailFade, 1.35f) * evict * _envDensityScale;

                if (_envHasOcean)
                {
                    float nodeAlt = (float)_originAlt + Vector3.Dot(pos - _groundAnchorWorld, _upAxis);
                    float aboveWater = nodeAlt - _envWaterSurfaceAlt;
                    if (aboveWater < 0f)
                    {
                        // 水下紧凑染色气泡烟柱
                        r *= 0.62f;
                        dWeight *= 1.15f;
                    }
                    else if (aboveWater < 1.2f)
                    {
                        // 破水瞬间沸腾膨胀过渡
                        float surfaceT = Mathf.SmoothStep(0f, 1.2f, aboveWater);
                        r *= Mathf.Lerp(0.66f, 1.0f, surfaceT);
                    }

                    if (_envIsVacuum && aboveWater >= 0f)
                    {
                        // 无大气海洋星球：冲出水面进入真空后迅速消散
                        dWeight *= (1f - Mathf.SmoothStep(0f, 0.6f, aboveWater));
                    }
                }

                r = Mathf.Clamp(r * radiusScale, 0.024f, 5.8f);

                V5SpineNode node;
                node.worldPos = pos;
                node.radius = r;
                node.ageFrac = ageFrac;
                node.densityWeight = dWeight;
                node.arcDist = cumArc;
                node.columnId = _columnIdFloat;
                dst.Add(node);
            }
        }

        private void SampleOrderedPointWorld(int newestIndex, out Vector3 worldPos, out float ageFrac)
        {
            if (_emitting && (!_envIsVacuum || _envNozzleUnderwater))
            {
                if (newestIndex == 0)
                {
                    worldPos = _sourceWorld;
                    ageFrac = 0f;
                    return;
                }
                newestIndex -= 1;
            }

            int ringOffset = Mathf.Clamp(_count - 1 - newestIndex, 0, _count - 1);
            int slot = (_head + ringOffset) % MaxSimParticles;
            FilamentPt pt = _ring[slot];
            // Sub-frame velocity extrapolation for 144Hz+ butter-smooth motion between 50Hz fixed steps
            worldPos = _groundAnchorWorld + pt.relPos + pt.vel * _simAccum;
            ageFrac = Mathf.Clamp01(((_simTime + _simAccum) - pt.birthTime) / Mathf.Max(pt.maxLife, 1f));
        }

        /// <summary>
        /// 采样当前位置实时物理环境（大气压、大气密度、重力加速度），不依赖星球名称，兼容任意 Mod 星球。
        /// Kerbin 海平面（rhoNorm = 1, gNorm = 1）时所有倍率精确回归 1.0。
        /// </summary>
        private void SampleEnvironment(Vector3 worldPos)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            if (body == null)
            {
                _envIsVacuum = false;
                _envHasOcean = false;
                _envNozzleUnderwater = false;
                _envSubmersionDepth = 0f;
                _envPressureAtm = 1f;
                _envRhoNorm = 1f;
                _envGravityG = 1f;
                _envJetTau = 0.24f;
                _envBuoyancyScale = 1f;
                _envWindCoupleSec = 0.50f;
                _envRadiusScale = 1f;
                _envDensityScale = 1f;
                return;
            }

            double alt = FlightGlobals.getAltitudeAtPos((Vector3d)worldPos, body);
            double gravAccel = FlightGlobals.getGeeForceAtPosition((Vector3d)worldPos, body).magnitude;
            _envGravityG = Mathf.Clamp((float)(gravAccel / KerbinSeaLevelGravity), 0.01f, 10f);

            _envHasOcean = body.ocean;
            if (_envHasOcean)
            {
                double utNow = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0.0;
                double surfaceAlt = OceanSurfaceSampler.SampleSurfaceAltitude(
                    body, worldPos, utNow, Owner != null ? Owner.part : null);
                _envWaterSurfaceAlt = (float)surfaceAlt;
                _envNozzleUnderwater = alt < surfaceAlt;
                _envSubmersionDepth = _envNozzleUnderwater ? Mathf.Max(0f, (float)(surfaceAlt - alt)) : 0f;
            }
            else
            {
                _envWaterSurfaceAlt = 0f;
                _envNozzleUnderwater = false;
                _envSubmersionDepth = 0f;
            }

            if (!body.atmosphere || alt >= body.atmosphereDepth)
            {
                _envIsVacuum = true;
                _envPressureAtm = 0f;
                _envRhoNorm = 0f;
                return;
            }

            double pressureKpa = FlightGlobals.getStaticPressure(alt, body);
            double pressureAtm = pressureKpa * PhysicsGlobals.KpaToAtmospheres;
            double tempK = FlightGlobals.getExternalTemperature(alt, body);
            if (tempK < 50.0 || double.IsNaN(tempK)) tempK = 288.0;
            double atmDensity = FlightGlobals.getAtmDensity(pressureKpa, tempK, body);

            _envPressureAtm = Mathf.Max(0f, (float)pressureAtm);
            _envRhoNorm = Mathf.Max(0f, (float)(atmDensity / KerbinSeaLevelDensity));

            if (_envPressureAtm < VacuumAtmThreshold || _envRhoNorm < VacuumAtmThreshold)
            {
                _envIsVacuum = true;
                return;
            }

            _envIsVacuum = false;
            float rho = Mathf.Clamp(_envRhoNorm, 0.01f, 8.0f);
            float g = Mathf.Clamp(_envGravityG, 0.05f, 4.0f);

            // 1) 喷口射流衰减时间：Kerbin 基准 0.24s，让烟柱顺着喷口有力冲出一截再自然转弯，避免急刹车死折角
            _envJetTau = Mathf.Clamp(0.24f / Mathf.Pow(rho, 0.42f), 0.10f, 0.70f);

            // 2) 热浮力上升倍率：低重力/稀薄大气浮力弱；高密度大气受黏滞阻力抑制、上升更缓慢厚重
            float buoyDrive = Mathf.Pow(g, 0.38f) * Mathf.Clamp01(Mathf.Pow(rho, 0.25f) * 1.15f);
            float denseDrag = 1f + 0.16f * Mathf.Max(rho - 1f, 0f);
            _envBuoyancyScale = Mathf.Clamp(buoyDrive / denseDrag, 0.25f, 1.45f);

            // 3) 风场耦合时间：Kerbin 基准 0.50s，平滑舒展过渡到风向，不再像被强行拽弯
            _envWindCoupleSec = Mathf.Clamp(0.50f / Mathf.Pow(rho, 0.35f), 0.20f, 1.15f);

            // 4) 扩散半径与光学浓度：稀薄大气更宽散稀薄；浓密大气更紧凑厚重
            _envRadiusScale = Mathf.Clamp(Mathf.Pow(rho, -0.14f), 0.78f, 1.42f);
            _envDensityScale = Mathf.Clamp(Mathf.Pow(rho, 0.18f), 0.52f, 1.38f);
        }

        private static void ApplySphereDeflection(ref Vector3 relPos, ref Vector3 vel,
            Vector3 centerRel, float innerR, float outerR, Vector3 fallbackDir, Vector3 upAxis)
        {
            Vector3 toPt = relPos - centerRel;
            float distSq = toPt.sqrMagnitude;
            if (distSq >= outerR * outerR) return;

            float dist = Mathf.Sqrt(Mathf.Max(distSq, 1e-8f));
            Vector3 n = dist > 1e-4f ? (toPt / dist) : (fallbackDir.sqrMagnitude > 1e-4f ? fallbackDir : upAxis);

            float vn = Vector3.Dot(vel, n);
            if (vn < 0f)
            {
                float blend = 1f - Mathf.SmoothStep(innerR, outerR, dist);
                vel -= n * (vn * blend);
            }

            if (dist < innerR)
            {
                relPos = centerRel + n * innerR;
                float outV = Vector3.Dot(vel, n);
                if (outV < 0.20f)
                {
                    vel += n * (0.20f - outV);
                }
            }
        }

        private bool ResolveTorsoSphereRel(out Vector3 centerRel, out float radius)
        {
            centerRel = Vector3.zero;
            radius = 0.24f;
            if (_stick == null || _stick.IsDetached) return false;

            Transform body = _stick.BodyTransform;
            if (body == null) return false;

            // 包裹小绿人躯干与背包的紧凑避让球，防止顺/逆风吹穿身体
            Vector3 worldCenter = body.position - body.forward * 0.03f - body.up * 0.08f;
            centerRel = worldCenter - _groundAnchorWorld;
            radius = 0.23f;
            return true;
        }

        /// <summary>
        /// 输出精确视觉头盔/光头世界球心与半径，供 V5VolumetricRaymarch.shader 做像素级 SDF 裁剪，
        /// 实现「既紧贴头盔表面流动、又绝不进入头盔内部」的零空气墙效果。
        /// </summary>
        public bool TryGetHelmetCutoutWorld(out Vector3 centerWorld, out float visualRadius)
        {
            centerWorld = Vector3.zero;
            visualRadius = 0f;
            if (_stick == null || _stick.IsDetached) return false;

            KerbalEVA eva = _stick.Eva;
            if (eva != null)
            {
                bool meshOn = eva.helmetMesh != null && eva.helmetMesh.enabled && eva.helmetMesh.gameObject.activeInHierarchy;
                bool colOn = eva.helmetCollider != null && eva.helmetCollider.enabled && eva.helmetCollider.gameObject.activeInHierarchy;
                if (meshOn || colOn)
                {
                    if (meshOn && eva.helmetMesh.bounds.extents.sqrMagnitude > 1e-5f)
                    {
                        Bounds mb = eva.helmetMesh.bounds;
                        centerWorld = mb.center;
                        float avgExt = (mb.extents.x + mb.extents.y + mb.extents.z) * (1f / 3f);
                        visualRadius = Mathf.Clamp(avgExt * 0.96f, 0.24f, 0.30f);
                        return true;
                    }
                    if (colOn && eva.helmetCollider.bounds.extents.sqrMagnitude > 1e-5f)
                    {
                        Bounds cb = eva.helmetCollider.bounds;
                        centerWorld = cb.center;
                        float avgExt = (cb.extents.x + cb.extents.y + cb.extents.z) * (1f / 3f);
                        visualRadius = Mathf.Clamp(avgExt + 0.02f, 0.24f, 0.30f);
                        return true;
                    }
                    if (eva.helmetTransform != null)
                    {
                        centerWorld = eva.helmetTransform.position;
                        visualRadius = 0.27f;
                        return true;
                    }
                }
                else
                {
                    // 脱头盔：精确光头大小
                    if (eva.helmetTransform != null)
                    {
                        centerWorld = eva.helmetTransform.position;
                        visualRadius = 0.16f;
                        return true;
                    }
                    Transform evaBody = _stick.BodyTransform;
                    if (evaBody != null)
                    {
                        centerWorld = evaBody.position + evaBody.up * 0.35f;
                        visualRadius = 0.16f;
                        return true;
                    }
                }
            }

            return false;
        }

        private bool ResolveHelmetSphereRel(out Vector3 centerRel, out float radius)
        {
            centerRel = Vector3.zero;
            radius = 0.34f;
            Vector3 worldCenter;
            float visualR;
            if (!TryGetHelmetCutoutWorld(out worldCenter, out visualR))
            {
                return false;
            }

            float fallMargin = 0f;
            KerbalEVA eva = _stick != null ? _stick.Eva : null;
            if (eva != null && eva.vessel != null && !eva.vessel.LandedOrSplashed && eva.vessel.verticalSpeed < -2.0)
            {
                fallMargin = Mathf.Clamp((float)(-eva.vessel.verticalSpeed) * 0.005f, 0f, 0.08f);
            }

            // CPU 绕流紧贴真实头盔表面 (+0.012 m)，缩小烟雾规模后也能贴着头盔弧面流动不留明显空隙；头盔内部由 Shader SDF 零穿模兜底
            centerRel = worldCenter - _groundAnchorWorld;
            radius = visualR + 0.012f + fallMargin;
            return true;
        }

        private static Vector3 ResolveUp(Vector3 worldPos)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            if (body != null)
            {
                Vector3d up = FlightGlobals.getUpAxis(body, (Vector3d)worldPos);
                if (up.sqrMagnitude > 1e-8)
                {
                    return ((Vector3)up).normalized;
                }
            }
            return Vector3.up;
        }

        private void OnDestroy()
        {
            Active.Remove(this);

            if (_stick != null)
            {
                float stickFade = _cfg != null ? _cfg.stickFadeSeconds : 0.3f;
                _stick.SetFadeSeconds(stickFade);
                _stick.Hide();
                if (stickFade <= 0f) Destroy(_stick.gameObject);
                else Destroy(_stick.gameObject, stickFade);
                _stick = null;
            }

            if (_waterBubbles != null)
            {
                Destroy(_waterBubbles.gameObject);
                _waterBubbles = null;
            }

            if (_nozzleSparks != null)
            {
                Destroy(_nozzleSparks.gameObject);
                _nozzleSparks = null;
            }

            if (_evicted && Owner != null)
            {
                Owner.OnSmokeEvicted(this);
            }
        }
    }
}
