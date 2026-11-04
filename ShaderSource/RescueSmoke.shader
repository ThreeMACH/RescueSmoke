Shader "RescueSmoke/Volume"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 0.416, 0, 1)
        _DeepColor ("Deep Color", Color) = (0.72, 0.30, 0, 1)
        _RimColor ("Rim Color", Color) = (1, 0.56, 0.25, 1)
        _AmbientColor ("Ambient Color", Color) = (0.55, 0.65, 0.82, 1)
        _Density ("Density (1/m)", Float) = 0.45
        _BasePos ("Base Pos (world)", Vector) = (0,0,0,0)
        _Up ("Up (world)", Vector) = (0,1,0,0)
        _BoxSize ("Box Size (m)", Vector) = (24,28,24,0)
        _Center ("Box Center (world)", Vector) = (0,0,0,0)
        _Steps ("Steps", Float) = 48
        _Octaves ("Octaves", Float) = 5
        _NoiseScale ("Noise Scale (1/m)", Float) = 0.22
        _WarpMeters ("Warp (m)", Float) = 1.5
        _FlowSpeed ("Flow Speed (m/s)", Float) = 0.6
        _Soft ("Soft Depth (m)", Float) = 3.0
        _NearFade ("Near Fade (m)", Float) = 1.5
        _InsideFade ("Inside Fade", Float) = 0
        _Age ("Age 0..1", Float) = 0
        _AgeSec ("Age Sec", Float) = 0
        _Seed ("Seed", Float) = 0
        _Lean ("Lean (m)", Vector) = (0,0,0,0)
        _WindOffset ("Wind Offset (m)", Vector) = (0,0,0,0)
        _BottomRadius ("Bottom Radius (m)", Float) = 0.5
        _TopRadius ("Top Radius (m)", Float) = 5.0
        _Grow ("Grow 0..1", Float) = 1
        _SunDir ("Sun Dir", Vector) = (0,1,0,0)
        _SunColor ("Sun Color", Color) = (1,1,1,1)
        _SunIntensity ("Sun Intensity", Float) = 0.70
        _Ambient ("Ambient", Float) = 0.35
        _Daylight ("Daylight", Float) = 1
        _SelfShadow ("Self Shadow", Float) = 0.70
        _DepthAvailable ("Depth Available", Float) = 1
        _Jitter ("Jitter", Float) = 0.5
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off
            Cull Front
            ZTest Always
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            float4 _BaseColor;
            float4 _DeepColor;
            float4 _RimColor;
            float4 _AmbientColor;
            float4 _BasePos;
            float4 _Up;
            float4 _BoxSize;
            float4 _Center;
            float4 _Lean;
            float4 _WindOffset;
            float _BottomRadius;
            float _TopRadius;
            float _Grow;
            float4 _SunDir;
            float4 _SunColor;
            float _Density;
            float _Steps;
            float _Octaves;
            float _NoiseScale;
            float _WarpMeters;
            float _FlowSpeed;
            float _Soft;
            float _NearFade;
            float _InsideFade;
            float _Age;
            float _AgeSec;
            float _Seed;
            float _SunIntensity;
            float _Ambient;
            float _Daylight;
            float _SelfShadow;
            float _DepthAvailable;
            float _Jitter;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }

            float hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float noise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash13(i + float3(0, 0, 0));
                float n100 = hash13(i + float3(1, 0, 0));
                float n010 = hash13(i + float3(0, 1, 0));
                float n110 = hash13(i + float3(1, 1, 0));
                float n001 = hash13(i + float3(0, 0, 1));
                float n101 = hash13(i + float3(1, 0, 1));
                float n011 = hash13(i + float3(0, 1, 1));
                float n111 = hash13(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
            }

            float fbm(float3 p, int octaves)
            {
                float v = 0.0;
                float amp = 0.5;
                float norm = 0.0;

                for (int k = 0; k < 6; k++)
                {
                    if (k >= octaves) break;
                    v += amp * noise3(p);
                    norm += amp;
                    p = p.yzx * 2.03 + 19.19;
                    amp *= 0.5;
                }

                return v / max(norm, 1e-4);
            }

            // ray-box intersection (world axis aligned); returns (tNear, tFar)
            float2 rayBox(float3 ro, float3 rd, float3 c, float3 h)
            {
                float3 inv = 1.0 / rd;
                float3 t0 = (c - h - ro) * inv;
                float3 t1 = (c + h - ro) * inv;
                float3 tmin = min(t0, t1);
                float3 tmax = max(t0, t1);
                return float2(max(max(tmin.x, tmin.y), tmin.z), min(min(tmax.x, tmax.y), tmax.z));
            }

            // returns sigma (1/m); outputs normalized shape, height 0..1, horizontal offset from column axis
            float densityAt(float3 p, out float shapeOut, out float hOut, out float2 d2Out)
            {
                float3 base = _BasePos.xyz;
                float3 up = normalize(_Up.xyz + 1e-6);
                float H = max(_BoxSize.y, 0.001);
                float3 rel = p - base;
                float h = saturate(dot(rel, up) / H);

                // local horizontal basis (right/up/fwd)
                float3 helper = abs(up.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 right = normalize(cross(up, helper));
                float3 fwd = cross(right, up);

                // low-frequency domain warping
                float3 q = p * (_NoiseScale * 0.55) + _Seed;
                float2 w = float2(noise3(q + 13.1), noise3(q + 71.7)) - 0.5;
                float3 pw = p + float3(w.x, 0.0, w.y) * _WarpMeters;

                // upward flow + gentle swirl; wind is a lean offset below (never accumulated)
                float3 drift = float3(
                    sin(_AgeSec * 0.37) * 1.5,
                    -_AgeSec * _FlowSpeed,
                    cos(_AgeSec * 0.29) * 1.5) * _NoiseScale;
                float n = fbm(pw * _NoiseScale + drift, (int)_Octaves);

                // v4 column radius profile: narrow bottom, faster expansion, broad cauliflower top
                float rBottom = max(_BottomRadius, 0.05);
                float rTop = max(_TopRadius, rBottom);
                float radius = lerp(rBottom, rTop, pow(h, 0.65))
                    * (1.0 + 0.22 * (n - 0.5))
                    * saturate(_Grow);
                radius *= 1.0 + 0.35 * smoothstep(0.72, 1.0, h);

                float3 radialVec = rel - up * dot(rel, up);
                float2 d2 = float2(dot(radialVec, right), dot(radialVec, fwd));
                d2 -= _Lean.xy * pow(h, 1.35);
                float r = length(d2);
                float rn = r / max(radius, 0.001);

                float core = 1.0 - smoothstep(0.60, 1.02, rn);
                float halo = 0.30 * (1.0 - smoothstep(1.0, 1.45, rn));
                float radial = max(core, halo);

                float vert = smoothstep(-0.01, 0.04, h) * (1.0 - smoothstep(0.50, 1.0, h));

                float billow = smoothstep(0.24, 0.64, n);
                float shape = radial * vert * lerp(1.0, billow, 0.65);

                // only a thin ground-level haze; must not read as a wide skirt
                shape += radial * 0.30 * exp(-h * 18.0) * smoothstep(-0.02, 0.02, h);

                // side fade in local box space (x/z only; do not fade the bottom)
                float3 halfBox = _BoxSize.xyz * 0.5;
                float3 pL = float3(dot(rel, right), dot(rel, up), dot(rel, fwd));
                float3 centerL = float3(0.0, halfBox.y, 0.0);
                float3 bd = (halfBox - abs(pL - centerL)) / max(halfBox, 0.001);
                float sideFade = smoothstep(0.0, 0.10, min(bd.x, bd.z));

                shape *= sideFade;
                shapeOut = shape;
                hOut = h;
                d2Out = d2;

                // source is much denser than the column; shapeOut stays unboosted for lighting
                float sourceBoost = 1.0 + 2.2 * exp(-h * 7.0);
                return shape * _Density * sourceBoost;
            }

            float3 shade(float3 rd, float h, float2 d2, float shape)
            {
                float3 L = normalize(_SunDir.xyz);
                float cosT = dot(rd, L);
                float g = 0.38;
                float hg = (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * cosT, 1e-3), 1.5);
                float phase = lerp(1.0, hg, 0.60);

                // pseudo normal: outward at the sides, slightly up
                float3 N = normalize(float3(d2.x, 0.55 - 0.35 * h, d2.y) + 1e-4);
                float ndl = saturate(dot(N, L));

                // density self-shadowing
                float sunVis = lerp(0.80, 1.0, ndl) * exp(-_SelfShadow * shape * 1.5);
                float3 sun = _SunColor.rgb * _SunIntensity * phase * sunVis;

                // cool sky ambient, darker near the ground
                float sky = lerp(0.55, 1.0, smoothstep(0.0, 0.8, h));
                float3 ambient = _AmbientColor.rgb * _Ambient * sky * lerp(0.75, 1.0, shape);

                return ambient + sun;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 ro = _WorldSpaceCameraPos;
                float3 rd = i.world - ro;
                if (dot(rd, rd) < 1e-8)
                    discard;
                rd = normalize(rd);

                // ray/OBB intersection: transform the ray into the local basis
                // (origin = base, y = local up) so t stays in world meters.
                float3 up = normalize(_Up.xyz + 1e-6);
                float3 helper = abs(up.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 right = normalize(cross(up, helper));
                float3 fwd = cross(right, up);
                float3 relRo = ro - _BasePos.xyz;
                float3 roL = float3(dot(relRo, right), dot(relRo, up), dot(relRo, fwd));
                float3 rdL = float3(dot(rd, right), dot(rd, up), dot(rd, fwd));

                float3 halfBox = _BoxSize.xyz * 0.5;
                float2 tb = rayBox(roL, rdL, float3(0.0, halfBox.y, 0.0), halfBox);
                if (tb.x > tb.y || tb.y < 0.0)
                    discard;

                float t = max(tb.x, 0.0);
                float tEnd = tb.y;
                int steps = max(1, (int)_Steps);
                float dt = (tEnd - t) / steps;

                float2 uv = i.screen.xy / max(i.screen.w, 1e-5);
                float sceneZ = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                float3 camForward = -UNITY_MATRIX_V[2].xyz;

                // per-pixel jitter to break raymarch banding
                float jitter = frac(sin(dot(i.world, float3(12.9898, 78.233, 37.719))) * 43758.5453);
                t += dt * _Jitter * jitter;

                float3 col = 0.0;
                float trans = 1.0;

                for (int s = 0; s < steps; s++)
                {
                    float3 p = ro + rd * t;
                    float shape;
                    float h;
                    float2 d2;
                    float sigma = densityAt(p, shape, h, d2);

                    if (shape < 0.002)
                    {
                        t += dt;
                        continue;
                    }

                    // soft depth using eye depth, not ray distance
                    float forward = max(dot(rd, camForward), 1e-3);
                    float sampleEye = t * forward;
                    if (_DepthAvailable > 0.5)
                    {
                        float d = saturate((sceneZ - sampleEye) / max(_Soft, 0.01));
                        sigma *= smoothstep(0.0, 1.0, d);
                    }

                    // near-camera fade and inside-the-box thinning
                    sigma *= smoothstep(0.15 * _NearFade, _NearFade, t);
                    sigma *= lerp(1.0, 0.55, _InsideFade);

                    float a = 1.0 - exp(-max(sigma, 0.0) * dt);

                    float dense = smoothstep(0.10, 0.85, shape);
                    float3 albedo = lerp(_RimColor.rgb, _BaseColor.rgb, smoothstep(0.0, 0.55, dense));
                    albedo = lerp(albedo, _DeepColor.rgb, smoothstep(0.55, 1.0, dense));
                    albedo = lerp(albedo, _RimColor.rgb, saturate((1.0 - dense) * 0.25 + h * 0.10));

                    float3 sampleCol = albedo * shade(rd, h, d2, shape);
                    col += sampleCol * a * trans;
                    trans *= (1.0 - a);

                    if (trans < 0.015)
                        break;

                    t += dt;
                }

                // gentle highlight shoulder: compress only the over-bright part
                float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
                col = col / (1.0 + max(0.0, lum - 1.0) * 0.35);

                return fixed4(col, 1.0 - trans);
            }
            ENDCG
        }
    }
}
