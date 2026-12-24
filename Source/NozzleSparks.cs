using UnityEngine;
using UnityEngine.Rendering;

namespace RescueSmoke
{
    /// <summary>
    /// 轻量程序化烟雾罐喷口火星粒子（0 外部贴图资产）：
    /// - 点火瞬间（前 0.45 s）喷出一小簇明亮炽黄/橙红点火火星；
    /// - 持续发烟期间喷口零星飞溅克制的小火星，受当地重力划出微抛物线；
    /// - 水下或真空或停发时自动熄灭。
    /// </summary>
    public sealed class NozzleSparks : MonoBehaviour
    {
        private const int MaxSparks = 48;
        private const int SparkTexSize = 16;

        private static Texture2D _sparkTexture;

        private ParticleSystem _ps;
        private ParticleSystemRenderer _renderer;
        private Material _material;
        private readonly ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[MaxSparks];
        private bool _active;
        private float _igniteTimer;

        public static NozzleSparks Create(Transform parent)
        {
            GameObject go = new GameObject("RescueSmokeNozzleSparks");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }
            NozzleSparks ns = go.AddComponent<NozzleSparks>();
            ns.Init();
            return ns;
        }

        private void Init()
        {
            _ps = gameObject.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MaxSparks;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.022f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.92f, 0.55f, 1.0f),
                new Color(1.00f, 0.55f, 0.12f, 1.0f));
            main.gravityModifier = 0f;

            var emission = _ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = _ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.008f;

            var sizeOverLife = _ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0.0f, 1.0f);
            sizeCurve.AddKey(0.6f, 0.7f);
            sizeCurve.AddKey(1.0f, 0.1f);
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLife = _ps.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1.0f, 0.96f, 0.70f), 0.0f),
                    new GradientColorKey(new Color(1.0f, 0.52f, 0.10f), 0.55f),
                    new GradientColorKey(new Color(0.85f, 0.18f, 0.02f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(1.0f, 0.0f),
                    new GradientAlphaKey(0.9f, 0.5f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colorOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            _renderer = _ps.GetComponent<ParticleSystemRenderer>();
            if (_renderer != null)
            {
                _material = CreateSparkMaterial();
                _renderer.sharedMaterial = _material;
                _renderer.renderMode = ParticleSystemRenderMode.Stretch;
                _renderer.lengthScale = 2.4f;
                _renderer.velocityScale = 0.045f;
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }
        }

        public void TriggerIgnitionBurst()
        {
            _igniteTimer = 0.45f;
        }

        public void Sync(Vector3 nozzleWorld, Vector3 upAxis, Vector3 nozzleAxis, Vector3 windVel,
                         bool activeEmitting, float gravityG, float dt)
        {
            if (_ps == null) return;

            transform.position = nozzleWorld;
            Vector3 dir = (nozzleAxis.sqrMagnitude > 1e-4f ? nozzleAxis : upAxis).normalized;
            transform.rotation = Quaternion.LookRotation(dir);

            var emission = _ps.emission;
            if (activeEmitting && !MapView.MapIsEnabled)
            {
                if (!_active)
                {
                    _active = true;
                    _igniteTimer = 0.45f;
                    _ps.Play();
                }

                if (_igniteTimer > 0f && !FlightDriver.Pause)
                {
                    _igniteTimer -= dt;
                }

                // 点火前 0.45s 喷出一小簇点火火星，之后转为克制的间歇零星火星
                emission.rateOverTime = _igniteTimer > 0f ? 65f : 16f;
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
            float gravAccel = 9.81f * Mathf.Clamp(gravityG, 0.05f, 4.0f);
            float drag = Mathf.Exp(-dt * 3.8f);

            for (int i = 0; i < n; i++)
            {
                Vector3 v = _particles[i].velocity;
                v = v * drag + (windVel * 0.35f - upAxis * gravAccel) * dt;
                _particles[i].velocity = v;
            }

            _ps.SetParticles(_particles, n);
        }

        private static Material CreateSparkMaterial()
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

            Material mat = new Material(shader);
            mat.name = "RescueSmokeNozzleSparkMat";
            mat.mainTexture = GetSparkTexture();
            if (mat.HasProperty("_TintColor"))
            {
                mat.SetColor("_TintColor", new Color(1f, 0.92f, 0.78f, 0.95f));
            }
            else if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", Color.white);
            }
            return mat;
        }

        private static Texture2D GetSparkTexture()
        {
            if (_sparkTexture != null) return _sparkTexture;

            Texture2D tex = new Texture2D(SparkTexSize, SparkTexSize, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[SparkTexSize * SparkTexSize];
            float half = (SparkTexSize - 1) * 0.5f;
            for (int y = 0; y < SparkTexSize; y++)
            {
                for (int x = 0; x < SparkTexSize; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a;
                    pixels[y * SparkTexSize + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _sparkTexture = tex;
            return _sparkTexture;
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
