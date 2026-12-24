using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 全局单例（跨场景常驻）：管理所有 T2 puff 场 GameObject 的生成、数量上限与清理
    /// （M1b 契约 §五，2026-12-02）。渲染细节在 <see cref="SmokeRenderer"/>，
    /// 发射历史在 <see cref="EmissionHistory"/>；本类只做生命周期编排（血统收窄，不发明新生命周期）。
    /// <para>
    /// v2.4 留痕冻结（FreezeTrail）已随 SmokeVolume 状态机作废（用户裁决 2026-12-02：
    /// 世界锚定 puff 场按构造免费无缝，不再需要冻结/续接节律）。
    /// </para>
    /// <para>
    /// 全局 cfg 读取沿用现版做法：PluginData 目录被 KSP 的 UrlDir 扫描明确跳过，
    /// 所以按 <c>KSPUtil.ApplicationRootPath</c> 绝对路径 <c>ConfigNode.Load</c> 直读，
    /// 再退一步查 GameDatabase；键过滤单点引用 <see cref="RescueSmokeConfig.KnownKeys"/>
    /// （v2.12 P0-a 白名单单点化血统）。
    /// </para>
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EveryScene, true)]
    public class RescueSmokeAddon : MonoBehaviour
    {
        /// <summary>当前场景中的唯一实例；未就绪时为 null。</summary>
        public static RescueSmokeAddon Instance { get; private set; }

        /// <summary>
        /// 全局配置（<c>GameData\RescueSmoke\PluginData\RescueSmoke.cfg</c> 的
        /// <c>RESCUE_SMOKE</c> 节点）；null = 文件缺失或读取失败，此时用 PartModule 传入的配置。
        /// </summary>
        public RescueSmokeConfig GlobalConfig { get; private set; }

        /// <summary>当前存活（未销毁）的 puff 场数。</summary>
        public int Count
        {
            get
            {
                PruneDestroyed();
                return _fields.Count;
            }
        }

        private const string FieldObjectName = "RescueSmokePuffField";
        private const float FootOffset = 0.9f;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;

        private readonly List<SmokeRenderer> _fields = new List<SmokeRenderer>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (GameEvents.onLevelWasLoaded != null)
            {
                GameEvents.onLevelWasLoaded.Add(OnGameSceneLoaded);
            }

            DontDestroyOnLoad(gameObject);
        }

        /// <summary>每帧剔除已被销毁的场引用，并确保主相机有深度纹理。</summary>
        private void Update()
        {
            PruneDestroyed();
            EnsureCameraDepth();
        }

        /// <summary>
        /// 飞行场景里确保主相机有深度纹理（体积烟软深度依赖 <c>_CameraDepthTexture</c>）。
        /// 只在缺失时设置一次；相机重建（IVA/场景切换）后会自动补上。
        /// </summary>
        private void EnsureCameraDepth()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT)
            {
                return;
            }

            FlightCamera flightCamera = FlightCamera.fetch;
            if (flightCamera == null)
            {
                return;
            }

            Camera cam = flightCamera.mainCamera;
            if (cam == null)
            {
                return;
            }

            if ((cam.depthTextureMode & DepthTextureMode.Depth) == 0)
            {
                cam.depthTextureMode |= DepthTextureMode.Depth;
            }
        }

        /// <summary>场景切换：清空旧场景残留的场（GameObject 随场景卸载自毁，这里只是保险）。</summary>
        private void OnGameSceneLoaded(GameScenes scene)
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            if (GameEvents.onLevelWasLoaded != null)
            {
                GameEvents.onLevelWasLoaded.Remove(OnGameSceneLoaded);
            }

            ClearAll();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// 在 <paramref name="part"/> 背包/脚底生成一个跟随该 part 的 T2 puff 场；
        /// 超过 <paramref name="maxSmokes"/>（patch 字段，M1b 不再走全局 cfg 键）时先销毁最旧的。
        /// 全局配置存在时用它覆盖 <paramref name="cfg"/>，随后难度选项再覆盖两者的映射键。
        /// 返回新场（失败时为 null）。
        /// </summary>
        public SmokeRenderer StartSmoke(Part part, RescueSmokeConfig cfg, int maxSmokes)
        {
            if (part == null)
            {
                Debug.LogWarning("[RescueSmoke] StartSmoke ignored: part is null");
                return null;
            }

            RescueSmokeConfig effective = GlobalConfig ?? cfg ?? new RescueSmokeConfig();

            V5Cfg.ApplyUserParams();

            // 锚点优先取 KerbalEVA 的背包 Transform：烟从小绿人背包喷出；拿不到时退回
            // part.transform + FootOffset（脚底）。（契约 §一：沿用现版锚点逻辑。）
            Transform anchor;
            float anchorOffset;
            ResolveAnchor(part, out anchor, out anchorOffset);
            Vector3 pos = anchor.position - anchor.up * anchorOffset;

            PruneDestroyed();
            EnforceLimit(maxSmokes);

            GameObject go = new GameObject(FieldObjectName);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;

            SmokeRenderer field = go.AddComponent<SmokeRenderer>();
            field.Init(pos, effective, anchor, anchorOffset);
            _fields.Add(field);

            Debug.Log("[RescueSmoke] start V5 plume at " + pos +
                      " (anchor=" + anchor.name + ")");
            return field;
        }

        /// <summary>
        /// 取烟源锚点：优先 <see cref="KerbalEVA.BackpackTransform"/>（背包），
        /// 拿不到时退回 part.transform 并用 <see cref="FootOffset"/> 落到脚底（血统）。
        /// </summary>
        private static void ResolveAnchor(Part part, out Transform anchor, out float footOffset)
        {
            KerbalEVA eva = part.FindModuleImplementing<KerbalEVA>();
            if (eva != null && eva.BackpackTransform != null)
            {
                anchor = eva.BackpackTransform;
                footOffset = 0f;
                return;
            }

            anchor = part.transform;
            footOffset = FootOffset;
        }

        /// <summary>
        /// 关闭一个场：停止发射；存量 puff 按各自衰亡窗（≤ puffFadeEnd 秒）自然散尽后自毁。
        /// 对象留在列表里直到自然销毁，随后由 <see cref="PruneDestroyed"/> 剔除。
        /// </summary>
        public void StopSmoke(SmokeRenderer field)
        {
            if (field == null)
            {
                return;
            }

            field.BeginShutdown();
            Debug.Log("[RescueSmoke] stop smoke requested; puff field will age out");
        }

        /// <summary>销毁全部现存场（场景切换/调试用）。</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                SmokeRenderer field = _fields[i];
                if (field != null)
                {
                    Destroy(field.gameObject);
                }
            }

            _fields.Clear();
        }

        /// <summary>销毁最旧的场直到数量低于上限；列表保持生成顺序（旧 → 新）。</summary>
        private void EnforceLimit(int maxSmokes)
        {
            int limit = Mathf.Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes);
            while (_fields.Count >= limit)
            {
                SmokeRenderer oldest = _fields[0];
                _fields.RemoveAt(0);

                if (oldest != null)
                {
                    // 先标记「被上限驱逐」，OnDestroy 时回调所属模块复位开关，
                    // 避免模块 0.5 s 巡检发现场为 null 又补建、再踢掉别的场形成死循环（血统）。
                    // M1（Task 5）：超限不再整根瞬灭——停发 + 1.5 s 灭绝系数淡出，倒计时到 0 自毁。
                    oldest.MarkEvicted();
                    oldest.BeginEvictFade();
                }
            }
        }

        private void PruneDestroyed()
        {
            for (int i = _fields.Count - 1; i >= 0; i--)
            {
                if (_fields[i] == null)
                {
                    _fields.RemoveAt(i);
                }
            }
        }
    }
}
