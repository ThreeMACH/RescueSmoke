using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 全局单例（跨场景常驻）：管理所有烟源 GameObject 的生成、数量上限与清理。
    /// 材质/生命周期细节在 <see cref="SmokeVolume"/>。Task 4 起把内置占位材质
    /// 换成真体积 raymarch 材质；Task 8 起额外读 <c>PluginData\RescueSmoke.cfg</c>
    /// 的全局配置（<see cref="GlobalConfig"/>），并在场景切换时清空烟源。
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

        /// <summary>当前存活（未销毁、未过期）的烟源数。</summary>
        public int Count
        {
            get
            {
                PruneDestroyed();
                return _volumes.Count;
            }
        }

        private const string VolumeObjectName = "RescueSmokeVolume";
        private const string GlobalConfigNodeName = "RESCUE_SMOKE";
        private const string GlobalConfigRelativePath = "GameData/RescueSmoke/PluginData/RescueSmoke.cfg";
        private const float FootOffset = 0.9f;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;

        /// <summary>全局 cfg 里会解析的键（与 <see cref="RescueSmokeConfig.Load"/> 对应）。</summary>
        private static readonly string[] GlobalConfigKeys =
        {
            "color", "colorR", "colorG", "colorB",
            "duration", "width", "topWidth", "bottomWidth", "height",
            "windLeanDegMax", "windLeanMax", "fadeOut",
            "steps", "maxSmokes", "windScale", "followPlayer"
        };

        private readonly List<SmokeVolume> _volumes = new List<SmokeVolume>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            LoadGlobalConfig();
            LoadVolumeShader();

            if (GameEvents.onLevelWasLoaded != null)
            {
                GameEvents.onLevelWasLoaded.Add(OnGameSceneLoaded);
            }

            DontDestroyOnLoad(gameObject);
        }

        /// <summary>
        /// 启动时读一次全局配置。配置文件缺失/解析失败只 LogWarning，<see cref="GlobalConfig"/> 留 null，
        /// Spawn 时回落到 PartModule 传入的配置。
        /// </summary>
        private void LoadGlobalConfig()
        {
            GlobalConfig = null;

            try
            {
                ConfigNode node = ResolveGlobalConfigNode();
                if (node == null)
                {
                    Debug.LogWarning("[RescueSmoke] no " + GlobalConfigNodeName +
                                     " node found; using module config");
                    return;
                }

                GlobalConfig = RescueSmokeConfig.Load(ToDictionary(node));
                Debug.Log("[RescueSmoke] global config loaded: steps=" + GlobalConfig.steps +
                          " maxSmokes=" + GlobalConfig.maxSmokes +
                          " bottom=" + GlobalConfig.bottomWidth +
                          " top=" + GlobalConfig.topWidth +
                          " height=" + GlobalConfig.height +
                          " windLeanDegMax=" + GlobalConfig.windLeanDegMax +
                          " fadeOut=" + GlobalConfig.fadeOut);
            }
            catch (Exception exception)
            {
                GlobalConfig = null;
                Debug.LogWarning("[RescueSmoke] global config load failed: " + exception.Message +
                                 "; using module config");
            }
        }

        /// <summary>
        /// 取全局配置节点：先按路径直读 <c>GameData/RescueSmoke/PluginData/RescueSmoke.cfg</c>
        /// —— KSP 的 <c>UrlDir</c> 扫描会明确跳过名为 <c>PluginData</c> 的目录，
        /// 所以 <see cref="GameDatabase"/> 里查不到这个文件；再退一步查 GameDatabase，
        /// 允许把同名节点放到 PluginData 之外或由 ModuleManager 打补丁。
        /// </summary>
        private static ConfigNode ResolveGlobalConfigNode()
        {
            string path = KSPUtil.ApplicationRootPath + GlobalConfigRelativePath;
            if (File.Exists(path))
            {
                ConfigNode file = ConfigNode.Load(path);
                if (file == null)
                {
                    Debug.LogWarning("[RescueSmoke] config file unreadable: " + path);
                }
                else if (!file.HasNode(GlobalConfigNodeName))
                {
                    Debug.LogWarning("[RescueSmoke] " + path + " has no " + GlobalConfigNodeName + " node");
                }
                else
                {
                    return file.GetNode(GlobalConfigNodeName);
                }
            }
            else
            {
                Debug.LogWarning("[RescueSmoke] config file not found: " + path);
            }

            GameDatabase database = GameDatabase.Instance;
            if (database != null)
            {
                ConfigNode[] nodes = database.GetConfigNodes(GlobalConfigNodeName);
                if (nodes != null && nodes.Length > 0)
                {
                    if (nodes.Length > 1)
                    {
                        Debug.LogWarning("[RescueSmoke] " + nodes.Length + " " + GlobalConfigNodeName +
                                         " nodes in GameDatabase; using the first");
                    }

                    return nodes[0];
                }
            }

            return null;
        }

        /// <summary>把 ConfigNode 的已知键转成 <see cref="RescueSmokeConfig.Load"/> 需要的字典。</summary>
        private static Dictionary<string, string> ToDictionary(ConfigNode node)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            for (int i = 0; i < GlobalConfigKeys.Length; i++)
            {
                string key = GlobalConfigKeys[i];
                if (node.HasValue(key))
                {
                    values[key] = node.GetValue(key);
                }
            }

            return values;
        }

        /// <summary>
        /// 启动时尝试加载体积 shader（bundle 缺失/损坏不影响触发，SmokeVolume 会回退占位材质）。
        /// 只尝试一次；失败后的重试由 <see cref="SmokeShaderLoader.Load"/> 在每次生成时自然触发。
        /// </summary>
        private static void LoadVolumeShader()
        {
            Shader shader = SmokeShaderLoader.Load();
            if (shader != null)
            {
                Debug.Log("[RescueSmoke] shader loaded: " + shader.name);
                return;
            }

            Debug.LogWarning("[RescueSmoke] volume shader unavailable; placeholder material in use");
        }

        /// <summary>每帧剔除已被销毁（生命周期结束/场景卸载）的烟源引用，并确保主相机有深度纹理。</summary>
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

        /// <summary>场景切换：清空旧场景残留的烟源（GameObject 自己也会被场景卸载销毁，这里只是保险）。</summary>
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
        /// 在 <paramref name="part"/> 脚底生成一个跟随该 part 的烟源；超过
        /// <see cref="RescueSmokeConfig.maxSmokes"/> 时先销毁最旧的。
        /// 全局配置存在时用它覆盖 <paramref name="cfg"/>，随后难度选项再覆盖两者的
        /// height / windLeanDegMax。返回新烟源（失败时为 null）。
        /// </summary>
        public SmokeVolume StartSmoke(Part part, RescueSmokeConfig cfg)
        {
            if (part == null)
            {
                Debug.LogWarning("[RescueSmoke] StartSmoke ignored: part is null");
                return null;
            }

            RescueSmokeConfig effective = GlobalConfig ?? cfg ?? new RescueSmokeConfig();

            // 难度选项优先级最高：无论用全局 cfg 还是 PartModule 字段，都在最终对象上再覆盖一次。
            // 这里直接改 effective（全局 cfg 时即 GlobalConfig 本身）：每次 StartSmoke 都会重新按
            // 当前存档的难度选项覆盖，所以不会把旧值带给下一个存档。
            RescueSmokeParams.ApplyTo(effective);

            // 锚点优先取 KerbalEVA 的背包 Transform：烟从小绿人背包喷出（不是脚底）；
            // 拿不到时退回 part.transform + FootOffset（脚底）。
            Transform anchor;
            float anchorOffset;
            ResolveAnchor(part, out anchor, out anchorOffset);
            Vector3 pos = anchor.position - anchor.up * anchorOffset;

            PruneDestroyed();
            EnforceLimit(effective.maxSmokes);

            GameObject go = new GameObject(VolumeObjectName);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = SmokeMesh.Get();

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            SmokeVolume volume = go.AddComponent<SmokeVolume>();
            volume.Init(pos, effective, anchor, anchorOffset);
            _volumes.Add(volume);

            Debug.Log("[RescueSmoke] start smoke at " + pos +
                      " (anchor=" + anchor.name + ", bottom=" + effective.bottomWidth + "m top=" + effective.topWidth +
                      "m height=" + effective.height + "m windLeanDegMax=" + effective.windLeanDegMax +
                      "m fadeOut=" + effective.fadeOut + "s)");
            return volume;
        }

        /// <summary>
        /// 取烟源跟随锚点：优先 <see cref="KerbalEVA.BackpackTransform"/>（背包），
        /// 拿不到时退回 part.transform 并用 <see cref="FootOffset"/> 落到脚底。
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
        /// 关闭一个烟源：停止跟随并进入 <c>fadeOut</c> 秒淡出；不立即销毁。
        /// 对象留在列表里直到自然销毁，随后由 <see cref="PruneDestroyed"/> 剔除。
        /// </summary>
        public void StopSmoke(SmokeVolume volume)
        {
            if (volume == null)
            {
                return;
            }

            volume.BeginShutdown();
            Debug.Log("[RescueSmoke] stop smoke requested; fading out");
        }

        /// <summary>销毁全部现存烟源（场景切换/调试用）。</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _volumes.Count; i++)
            {
                SmokeVolume volume = _volumes[i];
                if (volume != null)
                {
                    Destroy(volume.gameObject);
                }
            }

            _volumes.Clear();
        }

        /// <summary>销毁最旧的烟源直到数量低于上限；列表保持生成顺序（旧 → 新）。</summary>
        private void EnforceLimit(int maxSmokes)
        {
            int limit = Mathf.Clamp(maxSmokes, MinMaxSmokes, MaxMaxSmokes);
            while (_volumes.Count >= limit)
            {
                SmokeVolume oldest = _volumes[0];
                _volumes.RemoveAt(0);

                if (oldest != null)
                {
                    // 先标记「被上限驱逐」，OnDestroy 时回调所属模块复位开关，
                    // 避免模块 0.5 s 巡检发现 _volume==null 又补建、再踢掉别的烟源形成死循环。
                    oldest.MarkEvicted();
                    Destroy(oldest.gameObject);
                }
            }
        }

        private void PruneDestroyed()
        {
            for (int i = _volumes.Count - 1; i >= 0; i--)
            {
                if (_volumes[i] == null)
                {
                    _volumes.RemoveAt(i);
                }
            }
        }
    }
}
