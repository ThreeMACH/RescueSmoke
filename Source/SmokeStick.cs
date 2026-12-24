using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 烟雾发射棒（V5.6 精修版）：
    /// 1) 紧贴小绿人背包左侧外挂，带上下金属抱箍与固定卡扣，告别悬空感；
    /// 2) 采用受光材质（KSP/Diffuse 优先）与低饱和哑光安全橙配色，自然融入小绿人装备；
    /// 3) 罐身上部后外侧集成一体化求救频闪信号灯（金属灯座 + 发光灯珠 + 柔和光晕），
    ///    开启求救烟雾时按海事双闪节律发出求救信号光，关闭时熄灭。
    /// </summary>
    public sealed partial class SmokeStick : MonoBehaviour
    {
        // ---- 罐体几何常量（70% 迷你战术比例：总长 ~12.7cm / 直径 4.0cm，契合小绿人背包比例）----
        private const float CanisterRadiusMeters = 0.020f;
        private const float CanisterBottomY = 0.003f;
        private const float CanisterTopY = 0.098f;
        private const int CanisterSegments = 20;

        private const float SkirtBottomY = -0.004f;
        private const float SkirtTopY = 0.006f;
        private const float SkirtRadiusMeters = 0.021f;

        private const float BandBottomY = 0.068f;
        private const float BandTopY = 0.080f;
        private const float BandRadiusMeters = 0.0208f;

        private const float ShoulderTopY = 0.110f;
        private const float NeckRadiusMeters = 0.0115f;
        private const float NeckTopY = 0.118f;

        private const float RimOuterRadiusMeters = 0.0135f;
        private const float RimInnerRadiusMeters = 0.007f;
        private const float RimTopY = 0.123f;
        private const float BoreBottomY = 0.112f;
        private const float NozzleHeightMeters = 0.125f;

        // ---- 挂点常量（永远固定在背包左后下壁，喷口低于头盔下沿并斜向后外喷出，绝不穿模头盔）----
        private const float SideOffsetMeters = 0.132f;
        private const float SideSign = -1f;
        private const float BackOffsetMeters = 0.194f;
        private const float BaseUpOffsetMeters = -0.060f;
        private const float OutwardTiltDegrees = 24f;
        private const float BackwardTiltDegrees = 20f;

        private const float PivotLocalY = 0.044f;
        private const float ChutePitchBackDegrees = -125f; // 绕局部 +X 负向旋转，将喷口从后上方平滑翻至后下方
        private const float ChuteRotateSeconds = 0.30f;

        private const float ShowScaleSeconds = 0.3f;

        // ---- 低饱和哑光写实配色 ----
        private static readonly Color BodyColor = new Color(0.75f, 0.37f, 0.17f, 1f);
        private static readonly Color BandColor = new Color(0.76f, 0.74f, 0.68f, 1f);
        private static readonly Color FittingColor = new Color(0.18f, 0.19f, 0.21f, 1f);

        // ---- 一体化求救信号灯参数（安装于罐身上部后外侧肩部）----
        private static readonly Vector3 BeaconLocalPos = new Vector3(-0.007f, 0.090f, -0.0195f);
        private static readonly Vector3 BeaconLocalDir = new Vector3(-0.32f, 0.34f, -0.88f).normalized;
        private const float BeaconHousingRadius = 0.0092f;
        private const float BeaconHousingDepth = 0.0058f;
        private const float BeaconLensRadius = 0.0072f;
        private const float BeaconHaloSize = 0.105f;
        private const int BeaconHaloTexSize = 32;

        // 海事求救双闪频闪节律（1.4 s 周期内双闪）
        private const float StrobePeriodSec = 1.40f;
        private static readonly Color BeaconOnColor = new Color(1.00f, 0.74f, 0.34f, 1f);
        private static readonly Color BeaconHaloColor = new Color(1.00f, 0.48f, 0.10f, 1f);
        private static readonly Color BeaconOffColor = new Color(0.32f, 0.09f, 0.03f, 1f);
        private const float BeaconLightRange = 2.6f;
        private const float BeaconLightPeakIntensity = 1.85f;
        private const float BeaconSpotAngle = 115f;

        private static Mesh _bodyMesh;
        private static Mesh _bandMesh;
        private static Mesh _fittingsMesh;
        private static Mesh _beaconHousingMesh;
        private static Mesh _beaconLensMesh;
        private static Mesh _haloQuadMesh;
        private static Texture2D _haloTexture;

        private Transform _body;
        private Transform _followBone;
        private bool _hasBoneLocal;
        private Vector3 _boneLocalPos;
        private Quaternion _boneLocalRot;
        private KerbalEVA _eva;
        private ModuleEvaChute _chute;
        private float _chutePitchBlend;
        private Material _bodyMaterial;
        private Material _bandMaterial;
        private Material _fittingsMaterial;
        private Material _beaconHousingMaterial;
        private Material _beaconLensMaterial;
        private Material _beaconHaloMaterial;

        private Transform _beaconHaloTransform;
        private MeshRenderer _beaconHaloRenderer;
        private Light _beaconLight;
        private Camera _cachedCam;
        private float _lastBeaconLevel;

        private Vector3 _nozzlePosition;
        private Vector3 _nozzleAxis = Vector3.up;
        private bool _hasNozzlePosition;

        private bool _shown;
        private bool _beaconActive;
        private float _shownScale;
        private float _fadeSeconds = ShowScaleSeconds;

        // ---- 遇难遗留信标独立物理状态（落地斜躺 / 动态海面漂浮）----
        private bool _detached;
        private bool _detachedGrounded;
        private Vector3 _detachedVel;
        private Vector3 _detachedLayDir = Vector3.forward;
        private CelestialBody _detachedBody;
        private double _detachedLat;
        private double _detachedLon;
        private double _detachedAlt;
        private bool _hasDetachedPin;

        public static SmokeStick Create(Transform anchor)
        {
            KerbalEVA eva;
            Transform body = ResolveBody(anchor, out eva);
            if (body == null)
            {
                Debug.LogWarning("[RescueSmoke] smoke canister skipped: no backpack/part anchor");
                return null;
            }

            GameObject go = new GameObject("RescueSmokeStick");
            SmokeStick stick = go.AddComponent<SmokeStick>();
            stick._body = body;
            stick._eva = eva;
            stick._chute = ResolveEvaChute(anchor, body);
            stick._followBone = ResolveFollowBone(anchor, body, eva);
            stick._chutePitchBlend = stick.IsChuteCurrentlyDeployed() ? 1f : 0f;
            stick._beaconActive = true;

            stick.BuildVisuals();
            stick.UpdatePose();
            stick.transform.localScale = Vector3.zero;
            return stick;
        }

        public Vector3 NozzlePosition
        {
            get
            {
                UpdatePose();
                return _hasNozzlePosition ? _nozzlePosition : transform.position;
            }
        }

        public Vector3 NozzleAxis
        {
            get { return _nozzleAxis; }
        }

        public Transform BodyTransform
        {
            get { return _body; }
        }

        public KerbalEVA Eva
        {
            get { return _eva; }
        }

        public bool IsChuteDeployed
        {
            get { return _chutePitchBlend > 0.5f; }
        }

        public bool IsSwitchingMount
        {
            get { return false; }
        }

        public bool IsDetached
        {
            get { return _detached; }
        }

        public Vector3 BeaconWorldPos
        {
            get { return _beaconHaloTransform != null ? _beaconHaloTransform.position : _nozzlePosition; }
        }

        public float BeaconFlashLevel
        {
            get { return _lastBeaconLevel; }
        }

        /// <summary>
        /// 脱离小绿人进入独立遇难信标物理模式：受当地重力下落、触地自然斜躺、落海随动态海浪漂浮。
        /// </summary>
        public void DetachAsDroppedBeacon(Vector3 inheritedVelocity)
        {
            if (_detached) return;
            _detached = true;
            _detachedGrounded = false;
            _body = null;
            _followBone = null;
            _eva = null;
            _chute = null;
            _shown = true;
            _beaconActive = true;

            Vector3 up = ResolveLocalUp(transform.position);
            Vector3 clampedVel = Vector3.ClampMagnitude(inheritedVelocity, 6.0f);
            Vector3 randHoriz = Vector3.ProjectOnPlane(UnityEngine.Random.onUnitSphere, up);
            if (randHoriz.sqrMagnitude < 1e-4f) randHoriz = Vector3.Cross(up, Vector3.right);
            randHoriz.Normalize();

            _detachedLayDir = randHoriz;
            _detachedVel = clampedVel * 0.45f + randHoriz * UnityEngine.Random.Range(0.5f, 1.3f) + up * 0.7f;
        }

        public void Show()
        {
            _shown = true;
            _beaconActive = true;
        }

        public void Hide()
        {
            _shown = false;
            _beaconActive = false;
        }

        public void SetBeaconActive(bool active)
        {
            _beaconActive = active;
        }

        public void SetFadeSeconds(float seconds)
        {
            _fadeSeconds = Mathf.Clamp(seconds, 0f, 2f);
        }

        private static Transform ResolveBody(Transform anchor, out KerbalEVA eva)
        {
            eva = null;
            if (anchor == null)
            {
                return null;
            }

            Part part = anchor.GetComponentInParent<Part>();
            if (part != null)
            {
                KerbalEVA module = part.FindModuleImplementing<KerbalEVA>();
                if (module != null)
                {
                    eva = module;
                    return module.transform;
                }

                return part.transform;
            }

            return anchor;
        }

        /// <summary>
        /// 解析跟随小绿人走路晃动的上身脊柱骨骼（不 SetParent，避免换背包时连带隐藏）：
        /// 优先绑定真正参与行走动画驱动背包晃动的胸椎骨 bn_spB01 / bn_spC01 / bn_spA01，
        /// 找不到时再回退 KerbalEVA.BackpackTransform 或身体根节点。
        /// </summary>
        private static Transform ResolveFollowBone(Transform anchor, Transform body, KerbalEVA eva)
        {
            if (body != null)
            {
                string[] spineNames = { "bn_spB01", "bn_spC01", "bn_spA01" };
                Transform[] all = body.GetComponentsInChildren<Transform>(true);
                for (int s = 0; s < spineNames.Length; s++)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && all[i].name == spineNames[s])
                        {
                            return all[i];
                        }
                    }
                }
            }
            if (eva != null && eva.BackpackTransform != null && eva.BackpackTransform != body)
            {
                return eva.BackpackTransform;
            }
            if (anchor != null && anchor != body)
            {
                return anchor;
            }
            return body;
        }

        private static ModuleEvaChute ResolveEvaChute(Transform anchor, Transform body)
        {
            Part part = anchor != null ? anchor.GetComponentInParent<Part>() : null;
            if (part == null && body != null) part = body.GetComponentInParent<Part>();
            return part != null ? part.FindModuleImplementing<ModuleEvaChute>() : null;
        }

        private bool IsChuteCurrentlyDeployed()
        {
            if (_chute == null) return false;
            return _chute.deploymentState == ModuleParachute.deploymentStates.SEMIDEPLOYED ||
                   _chute.deploymentState == ModuleParachute.deploymentStates.DEPLOYED;
        }

        private bool ShouldPitchBackwardForFlight()
        {
            if (IsChuteCurrentlyDeployed()) return true;
            if (_eva != null && _eva.vessel != null)
            {
                Vessel v = _eva.vessel;
                if (!v.LandedOrSplashed && v.verticalSpeed < -2.5)
                {
                    return true;
                }
            }
            return false;
        }

        private void LateUpdate()
        {
            if (_detached)
            {
                UpdateDetachedPhysics(Time.deltaTime);
            }
            else
            {
                float targetBlend = ShouldPitchBackwardForFlight() ? 1f : 0f;
                _chutePitchBlend = Mathf.MoveTowards(_chutePitchBlend, targetBlend, Time.deltaTime / ChuteRotateSeconds);
                UpdatePose();
            }

            UpdateShownScale();
            UpdateBeaconStrobe();
        }

        private void UpdateDetachedPhysics(float dt)
        {
            if (FlightDriver.Pause || dt <= 0f) return;
            dt = Mathf.Min(dt, 0.08f);

            CelestialBody body = FlightGlobals.currentMainBody;
            Vector3 pos = transform.position;
            Vector3 up = ResolveLocalUp(pos);
            double ut = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : 0.0;

            if (body != null && body.ocean)
            {
                double waterAlt = OceanSurfaceSampler.SampleSurfaceAltitude(body, pos, ut, null);
                double curAlt = FlightGlobals.getAltitudeAtPos((Vector3d)pos, body);
                if (curAlt <= waterAlt + 0.03)
                {
                    // 海面漂浮态：随实时动态海浪上下起伏并柔和摇摆，罐口朝上微露水面冒烟
                    _detachedGrounded = false;
                    _hasDetachedPin = false;
                    _detachedVel *= Mathf.Exp(-dt * 5.0f);
                    pos += Vector3.ProjectOnPlane(_detachedVel, up) * dt;

                    double lat, lon, altTmp;
                    body.GetLatLonAlt((Vector3d)pos, out lat, out lon, out altTmp);
                    double targetAlt = waterAlt - 0.035;
                    pos = (Vector3)body.GetWorldSurfacePosition(lat, lon, targetAlt);

                    Vector3 sideA = Vector3.ProjectOnPlane(_detachedLayDir, up);
                    if (sideA.sqrMagnitude < 1e-4f) sideA = Vector3.Cross(up, Vector3.right);
                    sideA.Normalize();
                    Vector3 sideB = Vector3.Cross(up, sideA).normalized;

                    float t = Time.time;
                    Vector3 bobAxis = (up + sideA * (Mathf.Sin(t * 2.1f) * 0.22f) + sideB * (Mathf.Cos(t * 1.7f) * 0.18f)).normalized;
                    Vector3 fwd = Vector3.ProjectOnPlane(sideA, bobAxis).normalized;
                    Quaternion targetRot = Quaternion.LookRotation(fwd, bobAxis);

                    transform.position = pos;
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Clamp01(dt * 6f));
                    _nozzleAxis = NormalizeOr(transform.rotation * Vector3.up, up);
                    _nozzlePosition = transform.position + _nozzleAxis * NozzleHeightMeters;
                    _hasNozzlePosition = true;
                    return;
                }
            }

            if (_detachedGrounded && _hasDetachedPin && _detachedBody == body && body != null)
            {
                // 已落地停稳：锚定地表经纬度防 FloatingOrigin 漂移
                transform.position = (Vector3)body.GetWorldSurfacePosition(_detachedLat, _detachedLon, _detachedAlt);
                _nozzleAxis = NormalizeOr(transform.rotation * Vector3.up, up);
                _nozzlePosition = transform.position + _nozzleAxis * NozzleHeightMeters;
                _hasNozzlePosition = true;
                return;
            }

            // 重力自由下落
            float grav = body != null ? (float)FlightGlobals.getGeeForceAtPosition((Vector3d)pos, body).magnitude : 9.81f;
            _detachedVel -= up * (grav * dt);
            Vector3 nextPos = pos + _detachedVel * dt;

            // 落地检测：Raycast 地形/建筑 + TerrainAltitude 兜底
            bool hitGround = false;
            Vector3 groundPos = nextPos;
            Vector3 groundNormal = up;

            const int terrainMask = (1 << 0) | (1 << 15);
            Vector3 seg = nextPos - pos;
            float segLen = seg.magnitude;
            RaycastHit hit;
            if (segLen > 1e-4f && Physics.Raycast(pos + up * 0.05f, seg / segLen, out hit, segLen + 0.08f, terrainMask, QueryTriggerInteraction.Ignore))
            {
                hitGround = true;
                groundPos = hit.point + hit.normal * (CanisterRadiusMeters + 0.006f);
                groundNormal = hit.normal;
            }
            else if (body != null)
            {
                double lat, lon, altNext;
                body.GetLatLonAlt((Vector3d)nextPos, out lat, out lon, out altNext);
                double terrainAlt = body.TerrainAltitude(lat, lon, true);
                double floorAlt = terrainAlt + CanisterRadiusMeters + 0.006;
                if (altNext <= floorAlt)
                {
                    hitGround = true;
                    groundPos = (Vector3)body.GetWorldSurfacePosition(lat, lon, floorAlt);
                    groundNormal = up;
                }
            }

            if (hitGround)
            {
                float vn = Vector3.Dot(_detachedVel, groundNormal);
                if (vn < -1.2f)
                {
                    // 一次柔和阻尼弹跳
                    _detachedVel = (_detachedVel - groundNormal * vn) * 0.45f + groundNormal * (-vn * 0.25f);
                    transform.position = groundPos;
                }
                else
                {
                    // 停稳自然斜躺（罐口微翘 18° 防插地，信号灯朝向上外方）
                    _detachedGrounded = true;
                    _detachedVel = Vector3.zero;
                    transform.position = groundPos;

                    if (body != null)
                    {
                        _detachedBody = body;
                        body.GetLatLonAlt((Vector3d)groundPos, out _detachedLat, out _detachedLon, out _detachedAlt);
                        _hasDetachedPin = true;
                    }

                    Vector3 layHoriz = Vector3.ProjectOnPlane(_detachedLayDir, groundNormal);
                    if (layHoriz.sqrMagnitude < 1e-4f) layHoriz = Vector3.Cross(groundNormal, Vector3.right);
                    layHoriz.Normalize();

                    Vector3 layAxis = (layHoriz * Mathf.Cos(18f * Mathf.Deg2Rad) + groundNormal * Mathf.Sin(18f * Mathf.Deg2Rad)).normalized;
                    // 让局部 -Z（信号灯所在面）朝向上外侧，从而求救灯清楚朝天闪烁
                    Vector3 layForward = Vector3.ProjectOnPlane(-groundNormal, layAxis).normalized;
                    transform.rotation = Quaternion.LookRotation(layForward, layAxis);
                }
            }
            else
            {
                transform.position = nextPos;
                transform.Rotate(new Vector3(110f, 65f, 40f) * dt, Space.Self);
            }

            _nozzleAxis = NormalizeOr(transform.rotation * Vector3.up, up);
            _nozzlePosition = transform.position + _nozzleAxis * NozzleHeightMeters;
            _hasNozzlePosition = true;
        }

        private static Vector3 ResolveLocalUp(Vector3 worldPos)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            if (body != null)
            {
                Vector3d up = FlightGlobals.getUpAxis(body, (Vector3d)worldPos);
                if (up.sqrMagnitude > 1e-8) return ((Vector3)up).normalized;
            }
            return Vector3.up;
        }

        private void UpdateShownScale()
        {
            float target = _shown ? 1f : 0f;
            if (_fadeSeconds <= 0f)
            {
                _shownScale = target;
            }
            else
            {
                _shownScale = Mathf.MoveTowards(_shownScale, target, Time.deltaTime / _fadeSeconds);
            }

            transform.localScale = new Vector3(_shownScale, _shownScale, _shownScale);
        }

        private void UpdatePose()
        {
            if (_body == null)
            {
                return;
            }

            Vector3 basePos;
            Quaternion baseRot;

            if (_followBone != null && _followBone != _body)
            {
                if (!_hasBoneLocal)
                {
                    Vector3 refPos;
                    Quaternion refRot;
                    ComputeBodyReferencePose(out refPos, out refRot);
                    _boneLocalPos = _followBone.InverseTransformPoint(refPos);
                    _boneLocalRot = Quaternion.Inverse(_followBone.rotation) * refRot;
                    _hasBoneLocal = true;
                }

                basePos = _followBone.TransformPoint(_boneLocalPos);
                baseRot = _followBone.rotation * _boneLocalRot;

                // 安全距离兜底：若骨骼动画/缩放异常导致偏移超过 0.45 m，立刻回退身体基准位姿，绝不脱离小绿人
                if ((basePos - _body.position).sqrMagnitude > 0.45f * 0.45f)
                {
                    ComputeBodyReferencePose(out basePos, out baseRot);
                }
            }
            else
            {
                ComputeBodyReferencePose(out basePos, out baseRot);
            }

            // 开伞时绕卡扣枢轴（PivotLocalY）原地向后下方平滑旋转，底座卡扣纹丝不动、绝不错位
            float smoothT = _chutePitchBlend * _chutePitchBlend * (3f - 2f * _chutePitchBlend);
            Quaternion pivotRot = Quaternion.AngleAxis(smoothT * ChutePitchBackDegrees, Vector3.right);
            Vector3 pivotLocal = new Vector3(0f, PivotLocalY, 0f);
            Vector3 worldPos = basePos + baseRot * (pivotLocal - (pivotRot * pivotLocal));
            Quaternion worldRot = baseRot * pivotRot;
            Vector3 axis = NormalizeOr(worldRot * Vector3.up, Vector3.up);

            transform.position = worldPos;
            transform.rotation = worldRot;
            _nozzlePosition = worldPos + axis * NozzleHeightMeters;
            _nozzleAxis = axis;
            _hasNozzlePosition = true;
        }

        private void ComputeBodyReferencePose(out Vector3 basePosition, out Quaternion rotation)
        {
            Vector3 up = NormalizeOr(_body.up, Vector3.up);
            Vector3 right = NormalizeOr(_body.right, Vector3.right);
            Vector3 forward = NormalizeOr(_body.forward, Vector3.forward);
            Vector3 side = right * SideSign;

            float sideRad = OutwardTiltDegrees * Mathf.Deg2Rad;
            float backRad = BackwardTiltDegrees * Mathf.Deg2Rad;
            Vector3 axis = up
                           + side * Mathf.Tan(sideRad)
                           + (-forward) * Mathf.Tan(backRad);
            axis.Normalize();

            // 显式正交基：局部 +Y = 罐轴，+X = 朝向背包，-Z = 朝向背后
            Vector3 stickForward = Vector3.ProjectOnPlane(forward, axis);
            if (stickForward.sqrMagnitude < 1e-6f)
            {
                stickForward = Vector3.Cross(right, axis);
            }
            stickForward.Normalize();

            basePosition = _body.position
                           + up * BaseUpOffsetMeters
                           + forward * (-BackOffsetMeters)
                           + side * SideOffsetMeters;
            rotation = Quaternion.LookRotation(stickForward, axis);
        }

        private void UpdateBeaconStrobe()
        {
            float level = 0f;
            if (_beaconActive && _shownScale > 0.05f && !MapView.MapIsEnabled)
            {
                level = EvaluateDistressStrobe(Time.realtimeSinceStartup);
            }
            _lastBeaconLevel = level;

            if (_beaconLensMaterial != null)
            {
                Color c = Color.Lerp(BeaconOffColor, BeaconOnColor, level);
                if (_beaconLensMaterial.HasProperty("_Color"))
                {
                    _beaconLensMaterial.SetColor("_Color", c);
                }
                if (_beaconLensMaterial.HasProperty("_TintColor"))
                {
                    _beaconLensMaterial.SetColor("_TintColor", c);
                }
            }

            if (_beaconHaloRenderer != null && _beaconHaloMaterial != null)
            {
                bool showHalo = _beaconActive && _shownScale > 0.1f && level > 0.08f && !MapView.MapIsEnabled;
                _beaconHaloRenderer.enabled = showHalo;
                if (showHalo)
                {
                    float alpha = Mathf.Clamp01(level * 0.95f);
                    Color hc = new Color(BeaconHaloColor.r, BeaconHaloColor.g, BeaconHaloColor.b, alpha);
                    if (_beaconHaloMaterial.HasProperty("_TintColor"))
                    {
                        _beaconHaloMaterial.SetColor("_TintColor", hc);
                    }
                    else if (_beaconHaloMaterial.HasProperty("_Color"))
                    {
                        _beaconHaloMaterial.SetColor("_Color", hc);
                    }

                    if (_beaconHaloTransform != null)
                    {
                        Camera cam = ResolveCamera();
                        if (cam != null)
                        {
                            _beaconHaloTransform.rotation = cam.transform.rotation;
                        }
                        float s = Mathf.Lerp(0.55f, 1.35f, level);
                        _beaconHaloTransform.localScale = new Vector3(s, s, s);
                    }
                }
            }

            if (_beaconLight != null)
            {
                float flash = Mathf.Clamp01((level - 0.12f) / 0.88f);
                bool lightOn = _beaconActive && _shownScale > 0.1f && flash > 0.02f && !MapView.MapIsEnabled;
                _beaconLight.enabled = lightOn;
                if (lightOn)
                {
                    _beaconLight.intensity = BeaconLightPeakIntensity * flash;
                }
            }
        }

        /// <summary>海事求救双闪频闪包络（0..1）：1.4 s 内急速双闪，其余时间留极微余辉。</summary>
        private static float EvaluateDistressStrobe(float realtime)
        {
            float t = realtime % StrobePeriodSec;
            if (t < 0f) t += StrobePeriodSec;

            // 第一闪：0.00..0.15 s；第二闪：0.25..0.40 s
            float p1 = PulseWindow(t, 0.00f, 0.15f, 0.025f);
            float p2 = PulseWindow(t, 0.25f, 0.40f, 0.025f);
            float peak = Mathf.Max(p1, p2);
            return Mathf.Lerp(0.08f, 1.0f, peak);
        }

        private static float PulseWindow(float t, float start, float end, float edge)
        {
            if (t <= start || t >= end) return 0f;
            float rise = Mathf.Clamp01((t - start) / edge);
            float fall = Mathf.Clamp01((end - t) / edge);
            return Mathf.Min(rise, fall);
        }

        private Camera ResolveCamera()
        {
            if (_cachedCam != null && _cachedCam.isActiveAndEnabled)
            {
                return _cachedCam;
            }
            if (FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null)
            {
                _cachedCam = FlightCamera.fetch.mainCamera;
                return _cachedCam;
            }
            _cachedCam = Camera.main;
            return _cachedCam;
        }

        private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback)
        {
            if (value.sqrMagnitude < 1e-6f)
            {
                return fallback;
            }

            value.Normalize();
            return value;
        }

        private void BuildVisuals()
        {
            CreateLitVisual("CanisterBody", GetBodyMesh(), BodyColor, out _bodyMaterial);
            CreateLitVisual("CanisterBand", GetBandMesh(), BandColor, out _bandMaterial);
            CreateLitVisual("CanisterFittings", GetFittingsMesh(), FittingColor, out _fittingsMaterial);
            BuildIntegratedBeacon();
        }

        private void BuildIntegratedBeacon()
        {
            GameObject mount = new GameObject("IntegratedBeacon");
            mount.transform.SetParent(transform, false);
            mount.transform.localPosition = BeaconLocalPos;
            mount.transform.localRotation = Quaternion.FromToRotation(Vector3.up, BeaconLocalDir);

            // 1) 深灰金属灯座
            GameObject housingGo = new GameObject("BeaconHousing");
            housingGo.transform.SetParent(mount.transform, false);
            MeshFilter hf = housingGo.AddComponent<MeshFilter>();
            hf.sharedMesh = GetBeaconHousingMesh();
            MeshRenderer hr = housingGo.AddComponent<MeshRenderer>();
            _beaconHousingMaterial = CreateLitMaterial(FittingColor, "RescueSmokeBeaconHousing");
            hr.sharedMaterial = _beaconHousingMaterial;
            hr.enabled = _beaconHousingMaterial != null;
            hr.shadowCastingMode = ShadowCastingMode.On;
            hr.receiveShadows = true;

            // 2) 自发光信号灯罩/灯珠（嵌于灯座顶部）
            GameObject lensGo = new GameObject("BeaconLens");
            lensGo.transform.SetParent(mount.transform, false);
            lensGo.transform.localPosition = new Vector3(0f, BeaconHousingDepth * 0.85f, 0f);
            MeshFilter lf = lensGo.AddComponent<MeshFilter>();
            lf.sharedMesh = GetBeaconLensMesh();
            MeshRenderer lr = lensGo.AddComponent<MeshRenderer>();
            _beaconLensMaterial = CreateUnlitMaterial(BeaconOffColor, "RescueSmokeBeaconLens");
            lr.sharedMaterial = _beaconLensMaterial;
            lr.enabled = _beaconLensMaterial != null;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;

            // 3) 柔和加法微光晕（Billboard）
            GameObject haloGo = new GameObject("BeaconHalo");
            haloGo.transform.SetParent(mount.transform, false);
            haloGo.transform.localPosition = new Vector3(0f, BeaconHousingDepth + BeaconLensRadius * 0.55f, 0f);
            MeshFilter hqf = haloGo.AddComponent<MeshFilter>();
            hqf.sharedMesh = GetHaloQuadMesh();
            _beaconHaloRenderer = haloGo.AddComponent<MeshRenderer>();
            _beaconHaloMaterial = CreateHaloMaterial();
            _beaconHaloRenderer.sharedMaterial = _beaconHaloMaterial;
            _beaconHaloRenderer.enabled = false;
            _beaconHaloRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _beaconHaloRenderer.receiveShadows = false;
            _beaconHaloTransform = haloGo.transform;

            // 4) 瞬时频闪聚光灯（朝信号灯法线方向背离头盔照射，避免无阴影点光穿透照亮头盔内侧）
            GameObject lightGo = new GameObject("BeaconLight");
            lightGo.transform.SetParent(mount.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, BeaconHousingDepth + BeaconLensRadius + 0.035f, 0f);
            lightGo.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, Vector3.up);
            _beaconLight = lightGo.AddComponent<Light>();
            _beaconLight.type = LightType.Spot;
            _beaconLight.spotAngle = BeaconSpotAngle;
            _beaconLight.color = BeaconHaloColor;
            _beaconLight.range = BeaconLightRange;
            _beaconLight.intensity = 0f;
            _beaconLight.shadows = LightShadows.None;
            _beaconLight.enabled = false;
        }

        private void CreateLitVisual(string partName, Mesh mesh, Color color, out Material material)
        {
            GameObject visual = new GameObject(partName);
            visual.transform.SetParent(transform, false);

            MeshFilter filter = visual.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = visual.AddComponent<MeshRenderer>();
            material = CreateLitMaterial(color, "RescueSmokeStick" + partName);
            renderer.sharedMaterial = material;
            renderer.enabled = material != null;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        private static Material CreateLitMaterial(Color color, string name)
        {
            string[] candidates =
            {
                "KSP/Diffuse",
                "KSP/Specular",
                "Legacy Shaders/Diffuse",
                "Standard",
                "KSP/Unlit",
                "Unlit/Color"
            };

            Shader shader = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                shader = Shader.Find(candidates[i]);
                if (shader != null) break;
            }

            if (shader == null)
            {
                Debug.LogWarning("[RescueSmoke] smoke canister: no built-in shader found");
                return null;
            }

            Material material = new Material(shader);
            material.name = name;
            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }
            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", 0.18f);
            }
            return material;
        }

        private static Material CreateUnlitMaterial(Color color, string name)
        {
            string[] candidates =
            {
                "KSP/Unlit",
                "Unlit/Color",
                "Sprites/Default",
                "Legacy Shaders/Diffuse"
            };

            Shader shader = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                shader = Shader.Find(candidates[i]);
                if (shader != null) break;
            }

            if (shader == null) return null;

            Material material = new Material(shader);
            material.name = name;
            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }
            if (material.HasProperty("_TintColor"))
            {
                material.SetColor("_TintColor", color);
            }
            return material;
        }

        private static Material CreateHaloMaterial()
        {
            string[] candidates =
            {
                "KSP/Particles/Additive",
                "Legacy Shaders/Particles/Additive",
                "Mobile/Particles/Additive",
                "Sprites/Default"
            };

            Shader shader = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                shader = Shader.Find(candidates[i]);
                if (shader != null) break;
            }

            if (shader == null) return null;

            Material material = new Material(shader);
            material.name = "RescueSmokeBeaconHalo";
            material.mainTexture = GetHaloTexture();
            return material;
        }

        private static Texture2D GetHaloTexture()
        {
            if (_haloTexture != null) return _haloTexture;

            Texture2D tex = new Texture2D(BeaconHaloTexSize, BeaconHaloTexSize, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[BeaconHaloTexSize * BeaconHaloTexSize];
            float half = (BeaconHaloTexSize - 1) * 0.5f;
            for (int y = 0; y < BeaconHaloTexSize; y++)
            {
                for (int x = 0; x < BeaconHaloTexSize; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = Mathf.Pow(a, 1.75f);
                    float core = Mathf.Clamp01(1f - r * 2.4f);
                    float brightness = Mathf.Clamp01(a + core * core * 0.65f);
                    pixels[y * BeaconHaloTexSize + x] = new Color(1f, 1f, 1f, brightness);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _haloTexture = tex;
            return _haloTexture;
        }

        private static Mesh GetBodyMesh()
        {
            if (_bodyMesh == null) _bodyMesh = BuildBodyMesh();
            return _bodyMesh;
        }

        private static Mesh GetBandMesh()
        {
            if (_bandMesh == null) _bandMesh = BuildBandMesh();
            return _bandMesh;
        }

        private static Mesh GetFittingsMesh()
        {
            if (_fittingsMesh == null) _fittingsMesh = BuildFittingsMesh();
            return _fittingsMesh;
        }

        private static Mesh GetBeaconHousingMesh()
        {
            if (_beaconHousingMesh == null)
            {
                MeshBuilder b = new MeshBuilder();
                b.AddCylinderSide(-0.004f, BeaconHousingDepth, BeaconHousingRadius, BeaconHousingRadius * 0.90f, 14, false);
                b.AddDisc(-0.004f, BeaconHousingRadius, 14, false);
                b.AddDisc(BeaconHousingDepth, BeaconHousingRadius * 0.90f, 14, true);
                _beaconHousingMesh = b.Build("RescueSmokeBeaconHousingMesh");
            }
            return _beaconHousingMesh;
        }

        private static Mesh GetBeaconLensMesh()
        {
            if (_beaconLensMesh == null)
            {
                _beaconLensMesh = BuildDomeMesh(BeaconLensRadius, 14, 7);
            }
            return _beaconLensMesh;
        }

        private static Mesh GetHaloQuadMesh()
        {
            if (_haloQuadMesh == null)
            {
                float h = BeaconHaloSize * 0.5f;
                Mesh m = new Mesh();
                m.name = "RescueSmokeBeaconHaloQuad";
                m.vertices = new Vector3[]
                {
                    new Vector3(-h, -h, 0f),
                    new Vector3( h, -h, 0f),
                    new Vector3( h,  h, 0f),
                    new Vector3(-h,  h, 0f)
                };
                m.normals = new Vector3[] { -Vector3.forward, -Vector3.forward, -Vector3.forward, -Vector3.forward };
                m.uv = new Vector2[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f)
                };
                m.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
                m.RecalculateBounds();
                m.hideFlags = HideFlags.DontSave;
                _haloQuadMesh = m;
            }
            return _haloQuadMesh;
        }

        private static Mesh BuildDomeMesh(float radius, int segments, int rings)
        {
            List<Vector3> verts = new List<Vector3>();
            List<Vector3> norms = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                // 从底缘略下 (-15°) 到顶部 (+90°)，保证半球嵌进灯座无缝隙
                float phi = Mathf.Lerp(-0.20f, Mathf.PI * 0.5f, (float)r / rings);
                float y = Mathf.Sin(phi) * radius;
                float ringR = Mathf.Cos(phi) * radius;

                for (int s = 0; s <= segments; s++)
                {
                    float theta = Mathf.PI * 2f * s / segments;
                    float x = Mathf.Cos(theta) * ringR;
                    float z = Mathf.Sin(theta) * ringR;
                    Vector3 v = new Vector3(x, y, z);
                    verts.Add(v);
                    norms.Add(v.normalized);
                    uvs.Add(new Vector2((float)s / segments, (float)r / rings));
                }
            }

            int stride = segments + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a = r * stride + s;
                    int b = a + stride;
                    int c = b + 1;
                    int d = a + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "RescueSmokeBeaconLensDome";
            mesh.vertices = verts.ToArray();
            mesh.normals = norms.ToArray();
            mesh.uv = uvs.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            mesh.hideFlags = HideFlags.DontSave;
            return mesh;
        }

        private static Mesh BuildBodyMesh()
        {
            MeshBuilder builder = new MeshBuilder();
            builder.AddCylinderSide(CanisterBottomY, CanisterTopY, CanisterRadiusMeters, CanisterRadiusMeters,
                CanisterSegments, false);
            builder.AddDisc(CanisterBottomY, CanisterRadiusMeters, CanisterSegments, false);
            builder.AddDisc(CanisterTopY, CanisterRadiusMeters, CanisterSegments, true);
            return builder.Build("RescueSmokeCanisterBody");
        }

        private static Mesh BuildBandMesh()
        {
            MeshBuilder builder = new MeshBuilder();
            builder.AddCylinderSide(BandBottomY, BandTopY, BandRadiusMeters, BandRadiusMeters,
                CanisterSegments, false);
            builder.AddAnnulus(BandBottomY, CanisterRadiusMeters, BandRadiusMeters, CanisterSegments, false);
            builder.AddAnnulus(BandTopY, CanisterRadiusMeters, BandRadiusMeters, CanisterSegments, true);
            return builder.Build("RescueSmokeCanisterBand");
        }

        private static Mesh BuildFittingsMesh()
        {
            MeshBuilder builder = new MeshBuilder();

            // 底盖裙边
            builder.AddCylinderSide(SkirtBottomY, SkirtTopY, SkirtRadiusMeters, SkirtRadiusMeters,
                CanisterSegments, false);
            builder.AddDisc(SkirtBottomY, SkirtRadiusMeters, CanisterSegments, false);

            // 肩锥 + 短颈 + 口环 + 内孔
            builder.AddCylinderSide(CanisterTopY, ShoulderTopY, CanisterRadiusMeters, NeckRadiusMeters,
                CanisterSegments, false);
            builder.AddCylinderSide(ShoulderTopY, NeckTopY, NeckRadiusMeters, NeckRadiusMeters,
                CanisterSegments, false);
            builder.AddCylinderSide(NeckTopY, RimTopY, RimOuterRadiusMeters, RimOuterRadiusMeters,
                CanisterSegments, false);
            builder.AddAnnulus(RimTopY, RimInnerRadiusMeters, RimOuterRadiusMeters, CanisterSegments, true);
            builder.AddCylinderSide(BoreBottomY, RimTopY, RimInnerRadiusMeters, RimInnerRadiusMeters,
                CanisterSegments, true);
            builder.AddDisc(BoreBottomY, RimInnerRadiusMeters, CanisterSegments, true);

            // 上下两道战术固定抱箍 + 朝向背包（+X）的连接卡扣，枢轴位于两道抱箍之间
            const float clampR = CanisterRadiusMeters + 0.0018f;
            AddClampWithBracket(builder, 0.021f, 0.030f, clampR);
            AddClampWithBracket(builder, 0.055f, 0.064f, clampR);

            return builder.Build("RescueSmokeCanisterFittings");
        }

        private static void AddClampWithBracket(MeshBuilder builder, float yBottom, float yTop, float clampR)
        {
            builder.AddCylinderSide(yBottom, yTop, clampR, clampR, CanisterSegments, false);
            builder.AddAnnulus(yBottom, CanisterRadiusMeters, clampR, CanisterSegments, false);
            builder.AddAnnulus(yTop, CanisterRadiusMeters, clampR, CanisterSegments, true);

            // 连接卡扣桥（沿 +X 并略向前 +Z 伸向背包左后侧壁）
            builder.AddBox(
                new Vector3(CanisterRadiusMeters - 0.0015f, yBottom + 0.0008f, -0.0045f),
                new Vector3(CanisterRadiusMeters + 0.024f, yTop - 0.0008f, 0.010f));
        }

        private void OnDestroy()
        {
            if (_bodyMaterial != null) { Destroy(_bodyMaterial); _bodyMaterial = null; }
            if (_bandMaterial != null) { Destroy(_bandMaterial); _bandMaterial = null; }
            if (_fittingsMaterial != null) { Destroy(_fittingsMaterial); _fittingsMaterial = null; }
            if (_beaconHousingMaterial != null) { Destroy(_beaconHousingMaterial); _beaconHousingMaterial = null; }
            if (_beaconLensMaterial != null) { Destroy(_beaconLensMaterial); _beaconLensMaterial = null; }
            if (_beaconHaloMaterial != null) { Destroy(_beaconHaloMaterial); _beaconHaloMaterial = null; }
        }

        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            public void AddCylinderSide(float yBottom, float yTop, float radiusBottom, float radiusTop,
                int segments, bool inward)
            {
                float dy = yTop - yBottom;
                float dr = radiusTop - radiusBottom;
                float len = Mathf.Sqrt(dy * dy + dr * dr);
                if (len < 1e-6f) len = 1e-6f;

                int baseIndex = _vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = Mathf.PI * 2f * i / segments;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    Vector3 normal = new Vector3(dy * cos, -dr, dy * sin) / len;
                    if (inward) normal = -normal;

                    _vertices.Add(new Vector3(cos * radiusBottom, yBottom, sin * radiusBottom));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2((float)i / segments, 0f));

                    _vertices.Add(new Vector3(cos * radiusTop, yTop, sin * radiusTop));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2((float)i / segments, 1f));
                }

                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    int bottom = baseIndex + i * 2;
                    int top = bottom + 1;
                    int bottomNext = baseIndex + next * 2;
                    int topNext = bottomNext + 1;

                    if (!inward)
                    {
                        _triangles.Add(bottom); _triangles.Add(top); _triangles.Add(topNext);
                        _triangles.Add(bottom); _triangles.Add(topNext); _triangles.Add(bottomNext);
                    }
                    else
                    {
                        _triangles.Add(bottom); _triangles.Add(topNext); _triangles.Add(top);
                        _triangles.Add(bottom); _triangles.Add(bottomNext); _triangles.Add(topNext);
                    }
                }
            }

            public void AddDisc(float y, float radius, int segments, bool normalUp)
            {
                Vector3 normal = normalUp ? Vector3.up : Vector3.down;
                int center = _vertices.Count;
                _vertices.Add(new Vector3(0f, y, 0f));
                _normals.Add(normal);
                _uvs.Add(new Vector2(0.5f, 0.5f));

                int ring = _vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = Mathf.PI * 2f * i / segments;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    _vertices.Add(new Vector3(cos * radius, y, sin * radius));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(0.5f + 0.5f * cos, 0.5f + 0.5f * sin));
                }

                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    if (normalUp)
                    {
                        _triangles.Add(center); _triangles.Add(ring + next); _triangles.Add(ring + i);
                    }
                    else
                    {
                        _triangles.Add(center); _triangles.Add(ring + i); _triangles.Add(ring + next);
                    }
                }
            }

            public void AddAnnulus(float y, float innerRadius, float outerRadius, int segments, bool normalUp)
            {
                Vector3 normal = normalUp ? Vector3.up : Vector3.down;
                int baseIndex = _vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = Mathf.PI * 2f * i / segments;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);

                    _vertices.Add(new Vector3(cos * innerRadius, y, sin * innerRadius));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(0.5f + 0.5f * cos * innerRadius / outerRadius,
                        0.5f + 0.5f * sin * innerRadius / outerRadius));

                    _vertices.Add(new Vector3(cos * outerRadius, y, sin * outerRadius));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(0.5f + 0.5f * cos, 0.5f + 0.5f * sin));
                }

                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    int inner = baseIndex + i * 2;
                    int outer = inner + 1;
                    int innerNext = baseIndex + next * 2;
                    int outerNext = innerNext + 1;

                    if (normalUp)
                    {
                        _triangles.Add(inner); _triangles.Add(outerNext); _triangles.Add(outer);
                        _triangles.Add(inner); _triangles.Add(innerNext); _triangles.Add(outerNext);
                    }
                    else
                    {
                        _triangles.Add(inner); _triangles.Add(outer); _triangles.Add(outerNext);
                        _triangles.Add(inner); _triangles.Add(outerNext); _triangles.Add(innerNext);
                    }
                }
            }

            public void AddBox(Vector3 min, Vector3 max)
            {
                AddQuad(new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), Vector3.forward);
                AddQuad(new Vector3(max.x, min.y, min.z), new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), Vector3.back);
                AddQuad(new Vector3(max.x, min.y, max.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), Vector3.right);
                AddQuad(new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), Vector3.left);
                AddQuad(new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z), Vector3.up);
                AddQuad(new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.down);
            }

            private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int i = _vertices.Count;
                _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
                _normals.Add(n); _normals.Add(n); _normals.Add(n); _normals.Add(n);
                _uvs.Add(new Vector2(0f, 0f)); _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f)); _uvs.Add(new Vector2(0f, 1f));
                _triangles.Add(i); _triangles.Add(i + 1); _triangles.Add(i + 2);
                _triangles.Add(i); _triangles.Add(i + 2); _triangles.Add(i + 3);
            }

            public Mesh Build(string meshName)
            {
                Mesh mesh = new Mesh();
                mesh.name = meshName;
                mesh.vertices = _vertices.ToArray();
                mesh.normals = _normals.ToArray();
                mesh.uv = _uvs.ToArray();
                mesh.triangles = _triangles.ToArray();
                mesh.RecalculateBounds();
                mesh.hideFlags = HideFlags.DontSave;
                return mesh;
            }
        }
    }
}
