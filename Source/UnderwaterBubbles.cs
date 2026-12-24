using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 轻量程序化水下气泡流（0 外部资产，仅在喷口浸没水下时发射，到达海平面立即破裂消失）。
    /// 与 V5 体积橙色烟柱叠加，呈现真实海事烟雾棒水下剧烈冒泡上涌的效果。
    /// </summary>
    public sealed class UnderwaterBubbles : MonoBehaviour
    {
        private const int MaxBubbles = 128;
        private const int BubbleTexSize = 32;

        private static Texture2D _bubbleTexture;

        private ParticleSystem _ps;
        private ParticleSystemRenderer _renderer;
        private Material _material;
        private readonly ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[MaxBubbles];
        private bool _active;

        public static UnderwaterBubbles Create(Transform parent)
        {
            GameObject go = new GameObject("RescueSmokeWaterBubbles");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }
            UnderwaterBubbles ub = go.AddComponent<UnderwaterBubbles>();
            ub.Init();
            return ub;
        }

        private void Init()
        {
            _ps = gameObject.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MaxBubbles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.075f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.90f, 0.78f, 0.75f),
                new Color(1.00f, 0.68f, 0.42f, 0.62f));
            main.gravityModifier = 0f;

            var emission = _ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = _ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.022f;

            var sizeOverLife = _ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0.0f, 0.45f);
            sizeCurve.AddKey(0.25f, 1.0f);
            sizeCurve.AddKey(1.0f, 1.35f);
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLife = _ps.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1.0f, 0.85f, 0.70f), 0f),
                    new GradientColorKey(new Color(1.0f, 0.96f, 0.92f), 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(0.82f, 0.12f),
                    new GradientAlphaKey(0.68f, 0.82f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colorOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            _renderer = _ps.GetComponent<ParticleSystemRenderer>();
            if (_renderer != null)
            {
                _material = CreateBubbleMaterial();
                _renderer.sharedMaterial = _material;
                _renderer.renderMode = ParticleSystemRenderMode.Billboard;
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }
        }

        public void Sync(Vector3 nozzleWorld, Vector3 upAxis, Vector3 nozzleAxis, bool underwaterEmitting,
                         float gravityG, Vector3 groundAnchorWorld, double originAlt, float waterSurfaceAlt, float dt)
        {
            if (_ps == null) return;

            transform.position = nozzleWorld;
            Vector3 dir = (nozzleAxis.sqrMagnitude > 1e-4f ? nozzleAxis : upAxis).normalized;
            transform.rotation = Quaternion.LookRotation(dir);

            var emission = _ps.emission;
            if (underwaterEmitting && !MapView.MapIsEnabled)
            {
                if (!_active)
                {
                    _active = true;
                    _ps.Play();
                }
                emission.rateOverTime = 46f;
            }
            else
            {
                emission.rateOverTime = 0f;
                if (_active && _ps.particleCount == 0)
                {
                    _active = false;
                    _ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            int count = _ps.particleCount;
            if (count <= 0 || dt <= 0f || FlightDriver.Pause) return;

            int n = _ps.GetParticles(_particles);
            float riseAccel = 2.65f * Mathf.Clamp(Mathf.Pow(gravityG, 0.45f), 0.35f, 1.8f);
            Vector3 sideA = Vector3.Cross(upAxis, Vector3.forward);
            if (sideA.sqrMagnitude < 1e-4f) sideA = Vector3.Cross(upAxis, Vector3.right);
            sideA.Normalize();
            Vector3 sideB = Vector3.Cross(upAxis, sideA).normalized;

            bool modified = false;
            float now = Time.time;
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = _particles[i].position;
                float alt = (float)originAlt + Vector3.Dot(pos - groundAnchorWorld, upAxis);

                // 气泡冲出动态海平面立刻破裂消失，绝不飞到空中穿帮
                if (alt >= waterSurfaceAlt - 0.02f)
                {
                    _particles[i].remainingLifetime = 0f;
                    modified = true;
                    continue;
                }

                // 水下浮力上浮 + 气泡特征摇摆
                float seed = (_particles[i].randomSeed & 1023) * 0.061f;
                Vector3 vel = _particles[i].velocity;
                vel *= Mathf.Exp(-dt * 4.5f);
                Vector3 wobble = sideA * (Mathf.Sin(now * 5.2f + seed) * 0.28f)
                               + sideB * (Mathf.Cos(now * 4.6f + seed * 1.3f) * 0.28f);
                vel += (upAxis * riseAccel + wobble) * (dt * 4.5f);
                _particles[i].velocity = vel;
                modified = true;
            }

            if (modified)
            {
                _ps.SetParticles(_particles, n);
            }
        }

        private static Material CreateBubbleMaterial()
        {
            string[] candidates =
            {
                "KSP/Particles/Alpha Blended",
                "Legacy Shaders/Particles/Alpha Blended",
                "Mobile/Particles/Alpha Blended",
                "Sprites/Default"
            };

            Shader shader = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                shader = Shader.Find(candidates[i]);
                if (shader != null) break;
            }

            if (shader == null) return null;

            Material mat = new Material(shader);
            mat.name = "RescueSmokeWaterBubbleMat";
            mat.mainTexture = GetBubbleTexture();
            if (mat.HasProperty("_TintColor"))
            {
                mat.SetColor("_TintColor", Color.white);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", Color.white);
            }
            return mat;
        }

        private static Texture2D GetBubbleTexture()
        {
            if (_bubbleTexture != null) return _bubbleTexture;

            Texture2D tex = new Texture2D(BubbleTexSize, BubbleTexSize, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[BubbleTexSize * BubbleTexSize];
            float half = (BubbleTexSize - 1) * 0.5f;
            for (int y = 0; y < BubbleTexSize; y++)
            {
                for (int x = 0; x < BubbleTexSize; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f)
                    {
                        pixels[y * BubbleTexSize + x] = Color.clear;
                        continue;
                    }

                    // 空心水泡边缘亮环 + 左上镜面高光点
                    float rim = Mathf.SmoothStep(0.45f, 0.88f, r) * (1f - Mathf.SmoothStep(0.88f, 1.0f, r));
                    float fill = 0.24f * (1f - r * r);
                    float hx = dx + 0.32f;
                    float hy = dy - 0.34f;
                    float spec = Mathf.Exp(-(hx * hx + hy * hy) * 14f) * 0.95f;
                    float alpha = Mathf.Clamp01(rim * 0.85f + fill + spec);
                    float lum = Mathf.Clamp01(0.82f + spec * 0.18f);
                    pixels[y * BubbleTexSize + x] = new Color(lum, lum, lum, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _bubbleTexture = tex;
            return _bubbleTexture;
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }
    }
}
