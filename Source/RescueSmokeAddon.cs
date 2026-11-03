using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 全局单例（跨场景常驻）：管理所有烟源 GameObject 的生成、数量上限与清理。
    /// 材质/生命周期细节在 <see cref="SmokeVolume"/>。Task 4 起把内置占位材质
    /// 换成真体积 raymarch 材质，本类的生成/上限逻辑不需要改。
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EveryScene, true)]
    public class RescueSmokeAddon : MonoBehaviour
    {
        /// <summary>当前场景中的唯一实例；未就绪时为 null。</summary>
        public static RescueSmokeAddon Instance { get; private set; }

        private const string VolumeObjectName = "RescueSmokeVolume";
        private const float FootOffset = 0.9f;
        private const int MinMaxSmokes = 1;
        private const int MaxMaxSmokes = 16;

        private readonly List<SmokeVolume> _volumes = new List<SmokeVolume>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            LoadVolumeShader();
            DontDestroyOnLoad(gameObject);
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

        /// <summary>每帧剔除已被销毁（生命周期结束/场景卸载）的烟源引用。</summary>
        private void Update()
        {
            PruneDestroyed();
        }

        private void OnDestroy()
        {
            _volumes.Clear();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// 在 <paramref name="part"/> 脚底生成一个烟源；超过 <see cref="RescueSmokeConfig.maxSmokes"/>
        /// 时先销毁最旧的。返回前会记录 spawn 日志。
        /// </summary>
        public void Spawn(Part part, RescueSmokeConfig cfg)
        {
            if (part == null)
            {
                Debug.LogWarning("[RescueSmoke] Spawn ignored: part is null");
                return;
            }

            if (cfg == null)
            {
                cfg = new RescueSmokeConfig();
            }

            Vector3 pos = part.transform.position - part.transform.up * FootOffset;

            Vessel vessel = part.vessel;
            if (vessel != null && vessel.Splashed && vessel.mainBody != null)
            {
                pos = LiftToSeaLevel(pos, vessel.mainBody);
            }

            PruneDestroyed();
            EnforceLimit(cfg.maxSmokes);

            GameObject go = new GameObject(VolumeObjectName);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = SmokeMesh.Get();

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            SmokeVolume volume = go.AddComponent<SmokeVolume>();
            volume.Init(pos, cfg);
            _volumes.Add(volume);

            Debug.Log("[RescueSmoke] spawn at " + pos);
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

        /// <summary>
        /// 溅落（水面）时把烟源从水下抬到海平面（altitude = 0）。
        /// KSP 没有通用的「按世界点取水面高度」API，用 getAltitudeAtPos 判断，
        /// 再沿天体径向移到 body.Radius（海平面）上。
        /// </summary>
        private static Vector3 LiftToSeaLevel(Vector3 pos, CelestialBody body)
        {
            double altitude = FlightGlobals.getAltitudeAtPos((Vector3d)pos, body);
            if (altitude >= 0.0)
            {
                return pos;
            }

            Vector3d radial = ((Vector3d)pos - body.position).normalized;
            Vector3d seaLevel = body.position + radial * body.Radius;
            return (Vector3)seaLevel;
        }
    }
}
