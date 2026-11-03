using System;
using UnityEngine;

namespace RescueSmoke
{
    /// <summary>
    /// 全局单例（跨场景常驻）。Task 2 只做骨架：记录触发请求的位置；
    /// Task 3/4 在这里实现烟源 GameObject 的生成与生命周期。
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EveryScene, true)]
    public class RescueSmokeAddon : MonoBehaviour
    {
        /// <summary>当前场景中的唯一实例；未就绪时为 null。</summary>
        public static RescueSmokeAddon Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>在 <paramref name="part"/> 位置生成求救烟雾（本任务为日志占位）。</summary>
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

            Debug.Log("[RescueSmoke] spawn requested at " + part.transform.position);
        }
    }
}
