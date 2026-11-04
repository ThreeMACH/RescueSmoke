Shader "RescueSmoke/Volume"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 0.35, 0, 1)
        _DeepColor ("Deep Color", Color) = (0.82, 0.287, 0, 1)
        _RimColor ("Rim Color", Color) = (1, 0.578, 0.35, 1)
        _AmbientColor ("Ambient Color", Color) = (0.55, 0.65, 0.82, 1)
        _Density ("Density (1/m)", Float) = 0.65
        _BasePos ("Base Pos (world)", Vector) = (0,0,0,0)
        _Up ("Up (world)", Vector) = (0,1,0,0)
        _BoxSize ("Box Size (m)", Vector) = (24,28,24,0)
        _Center ("Box Center (world)", Vector) = (0,0,0,0)
        _Steps ("Steps", Float) = 48
        _Octaves ("Octaves", Float) = 5
        _NoiseScale ("Noise Scale (1/m)", Float) = 0.22
        _WarpMeters ("Warp (m)", Float) = 1.5
        _FlowSpeed ("Flow Speed (m/s)", Float) = 0.75
        _Soft ("Soft Depth (m)", Float) = 3.0
        _NearFade ("Near Fade (m)", Float) = 1.5
        _InsideFade ("Inside Fade", Float) = 0
        _Age ("Age 0..1", Float) = 0
        _AgeSec ("Age Sec", Float) = 0
        _Seed ("Seed", Float) = 0
        _Lean ("Lean (m)", Vector) = (0,0,0,0)
        _WindOffset ("Wind Offset (m)", Vector) = (0,0,0,0)
        _BottomRadius ("Bottom Radius (m)", Float) = 0.25
        _TopRadius ("Top Radius (m)", Float) = 5.0
        _Grow ("Grow 0..1", Float) = 1
        _SunDir ("Sun Dir", Vector) = (0,1,0,0)
        _SunColor ("Sun Color", Color) = (1,1,1,1)
        _SunIntensity ("Sun Intensity", Float) = 0.85
        _Ambient ("Ambient", Float) = 0.50
        _Daylight ("Daylight", Float) = 1
        _SelfShadow ("Self Shadow", Float) = 0.30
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

            // v12 density field: torn, streaky signal smoke instead of round clouds.
            // sigma = vertical plume envelope x 3D noise clumps x cheap swirl displacement,
            // then eroded by a high-frequency crumb (nHigh) and an axis-stretched streak
            // noise (nStretch); the silhouette is the ragged noise iso-surface, never a
            // fixed radius. An extra along-axis jitter breaks horizontal banding, and the
            // density fades from the source (opaque) to the tail (thin/transparent).
            // Outputs normalized shape, height 0..1, horizontal offset from the leaned
            // axis, and a high-frequency detail in -1..1 for lighting.
            float densityAt(float3 p, out float shapeOut, out float hOut, out float2 d2Out,
                            out float detailOut)
            {
                float3 base = _BasePos.xyz;
                float3 up = normalize(_Up.xyz + 1e-6);
                float H = max(_BoxSize.y, 0.001);
                float3 rel = p - base;
                float h = saturate(dot(rel, up) / H);
                hOut = h;
                shapeOut = 0.0;
                detailOut = 0.0;

                // local horizontal basis (right/up/fwd), same as frag()
                float3 helper = abs(up.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 right = normalize(cross(up, helper));
                float3 fwd = cross(right, up);

                // vertical envelope: soft ground contact, dissolve begins at 72% height
                // and is wide enough to avoid a hard dome.
                float vert = smoothstep(-0.03, 0.02, h) * (1.0 - smoothstep(0.72, 1.0, h));

                // wind lean: rigid offset of the axis, grows toward the top.
                float2 d2 = float2(dot(rel, right), dot(rel, fwd));
                d2 -= _Lean.xy * pow(h, 1.35);
                d2Out = d2;

                // spread reference (NOT a hard cut): thin at the source, then opens up
                // slowly over the first 25-30% of the height and keeps widening.
                float spread = lerp(max(_BottomRadius, 0.18), max(_TopRadius, 0.5), pow(h, 0.55));
                spread *= 1.0 + 0.35 * h;
                float grow = saturate(_Grow);
                spread = max(spread * grow, 0.02);

                // cheap swirl amplitude in meters (the noise vector is -0.5..0.5, so
                // the actual offset range is about +-0.45 m at the root to +-3.2 m at
                // the top). v12: stronger than v7 (0.45 + 2.80h) so clumps shear and
                // slide sideways instead of stacking into a round cumulus.
                float turb = (0.45 + 2.80 * h) * grow;

                // cheap early-out: conservative envelope that also subtracts the swirl
                // and edge-erosion reach, so empty air never pays for the noise below.
                float rnPre = max(length(d2) - turb * 1.5, 0.0) / spread - 0.55;
                rnPre = max(rnPre, 0.0);
                float envPre = exp(-rnPre * rnPre * 1.5);
                if (envPre * vert * grow < 0.002)
                {
                    return 0.0;
                }

                float3 q = p - base;

                // buoyancy + slow age evolution (no accumulated world displacement)
                float3 tOff = float3(0.0, -_AgeSec * _FlowSpeed, 0.0) + _Seed;

                // v12 vertical jitter: push the sample along the plume axis with a
                // low-frequency noise. h was measured before this displacement, so the
                // envelope cannot feed back into itself. Costs 1 noise3 call.
                q += up * ((noise3(q * (_NoiseScale * 1.4) + 55.3) - 0.5)
                           * 1.4 * (0.4 + 0.6 * h));

                // cheap 3D swirl: three low-frequency noise3 calls build a vector
                // field (no real curl, no extra derivatives); evolves as the smoke ages.
                float3 nq = q * 0.30 + tOff;
                float3 nv = float3(
                    noise3(nq + 11.0),
                    noise3(nq + 37.0),
                    noise3(nq + 73.0)) - 0.5;

                // displace the sample sideways instead of clipping it at a radius
                float2 radial = d2 + nv.xy * (turb * 2.0);

                // domain-warped fBm body + high-frequency crumb + anisotropic streaks.
                // 11 noise3 calls per sample (vertical 1 + swirl 3 + fBm 5 + high 1 +
                // streak 1); the 48-step loop is unchanged.
                float3 warp = q + nv * _WarpMeters;
                float n = fbm(warp * (_NoiseScale * 1.2) + tOff, (int)_Octaves);

                // v12 crumb: 4.5x base frequency (~1 m cells) instead of 2.8x. It both
                // erodes the boundary and modulates local density, so edges break into
                // small shreds rather than one smooth billow.
                float nHigh = noise3(warp * (_NoiseScale * 4.5) + 31.7 + tOff);

                // v12 streaks: stretch the sample 1.8x along the axis before the noise
                // lookup, so the noise cells become long vertical filaments (the "拉丝"
                // look). Slow drift keeps the filaments alive as the smoke ages.
                float3 qS = q;
                qS += up * dot(qS, up) * 0.8;
                float nStretch = noise3(qS * (_NoiseScale * 1.1) + 91.7 + tOff * 0.25);

                // v12 erosion at three scales: body fBm, 1 m crumb and 4-8 m axial
                // streak chew the iso-surface, so the silhouette is torn instead of a
                // smooth rim. Deeper than v7 (0.32/0.26 -> 0.42/0.30/0.25).
                float rn = length(radial) / spread
                    + 0.42 * (n - 0.5)
                    + 0.30 * (nHigh - 0.5)
                    + 0.25 * (nStretch - 0.5);
                rn = max(rn, 0.0);
                float envelopeRaw = exp(-rn * rn * 1.5);

                // v12 ragged edge: the density threshold itself wanders +-0.13 in noise
                // space (0.26 swing, up from 0.18), and the transition is kept narrow so
                // the boundary reads as ripped wisps rather than a soft dome. The base
                // sits at 0.62 (v5 used 0.55) because the extra height fade below would
                // otherwise eat too much of the body.
                float edge = 0.62 + 0.26 * (nHigh - 0.5);
                float envelope = envelopeRaw * (1.0 - smoothstep(edge, edge + 0.30, rn));

                // clumps: big puffs, more contrast near the dissolving top. nHigh now
                // carries 0.28 (1 m cells) and nStretch 0.14 (axial filaments).
                float lo = 0.27 + 0.11 * smoothstep(0.45, 0.95, h);
                float clump = n * 0.50 + nHigh * 0.28 + nStretch * 0.14
                    + (nv.x + 0.5) * 0.08;
                float billow = smoothstep(lo, lo + 0.36, clump);

                // internal curl: a cheap helical sin/cos band around the axis (no extra
                // noise3) rolls the interior and leaves darker seams instead of one blob.
                float ang = atan2(radial.y, radial.x);
                float curlPhase = _Seed + _AgeSec * 0.55;
                float curl = sin(ang * 2.0 - h * 5.0 + curlPhase)
                    * cos(ang * 3.0 + h * 2.5 - curlPhase * 0.7);
                billow *= lerp(0.86, 1.10,
                               saturate(0.5 + 0.5 * curl) * (0.35 + 0.65 * h));

                // pow(billow, 1.0): no extra softening, so the noise threshold stays crisp.
                float shape = envelope * vert * billow;

                // +-12% high-frequency modulation (v7: +-8%): even the dense core gets
                // 1 m crumbs instead of reading as a flat orange block.
                shape *= 0.82 + 0.24 * nHigh;

                // v12 source-to-tail fade: the canister stays opaque, the tail thins out
                // and turns transparent (alpha follows sigma, so no extra alpha term).
                float tailFade = 1.0 - 0.55 * smoothstep(0.05, 0.95, h);
                shape *= tailFade;

                // small solid root right at the canister (h < 0.10); use the un-eroded
                // envelope so the jet at the canister stays dense (source = most opaque).
                float root = (1.0 - smoothstep(0.02, 0.10, h)) * 0.90;
                shape = max(shape, envelopeRaw * vert * root);

                // soft side fade only where density is already near zero; hides the
                // box boundary without shaping the plume.
                float3 halfBox = _BoxSize.xyz * 0.5;
                float3 pL = float3(dot(rel, right), dot(rel, up), dot(rel, fwd));
                float3 centerL = float3(0.0, halfBox.y, 0.0);
                float3 bd = (halfBox - abs(pL - centerL)) / max(halfBox, 0.001);
                shape *= smoothstep(0.0, 0.12, min(bd.x, bd.z));

                shape = saturate(shape);
                shapeOut = shape;
                detailOut = nHigh * 2.0 - 1.0;

                // source is denser but still thin: <=1.8x at the canister
                float sourceBoost = 1.0 + 0.80 * exp(-h * 10.0);
                return shape * _Density * sourceBoost;
            }

            float3 shade(float3 rd, float h, float2 d2, float shape, float detail)
            {
                float3 L = normalize(_SunDir.xyz);
                float cosT = dot(rd, L);
                float g = 0.38;
                float hg = (1.0 - g * g) / pow(max(1.0 + g * g - 2.0 * g * cosT, 1e-3), 1.5);
                float phase = lerp(1.0, hg, 0.60);

                // pseudo normal: outward at the sides, slightly up; clump detail tilts it
                float3 N = normalize(float3(
                    d2.x + detail * 0.35,
                    0.55 - 0.35 * h + detail * 0.22,
                    d2.y - detail * 0.35) + 1e-4);
                float ndl = saturate(dot(N, L) + detail * 0.35);

                // v7: gentle self-shadowing. Dense clump cores keep a warm mid tone
                // instead of going near-black (the v5 "mud block" problem).
                float sunVis = lerp(0.62, 1.05, ndl) * exp(-_SelfShadow * shape * 1.4);
                float edgeGlow = lerp(0.92, 1.08, saturate(1.0 - shape));
                float3 sun = _SunColor.rgb * _SunIntensity * phase * sunVis * edgeGlow;

                // cool sky ambient, slightly darker near the ground and inside clumps
                float sky = lerp(0.70, 1.0, smoothstep(0.0, 0.8, h));
                float3 ambient = _AmbientColor.rgb * _Ambient * sky * lerp(0.78, 1.0, shape);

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

                float forward = max(dot(rd, camForward), 1e-3);

                // whole volume sits behind opaque geometry: skip the raymarch entirely
                if (_DepthAvailable > 0.5 && t * forward > sceneZ + _Soft)
                    discard;

                float3 col = 0.0;
                float trans = 1.0;

                for (int s = 0; s < steps; s++)
                {
                    float3 p = ro + rd * t;
                    float shape;
                    float h;
                    float2 d2;
                    float detail;
                    float sigma = densityAt(p, shape, h, d2, detail);

                    if (shape < 0.002)
                    {
                        t += dt;
                        continue;
                    }

                    // soft depth using eye depth, not ray distance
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

                    // v7 ramp: warm rim -> signal orange body -> deep warm core.
                    // Wider dense interval (0.12..0.95) removes the v5 colour banding.
                    float dense = smoothstep(0.12, 0.95, shape);
                    float3 albedo = lerp(_RimColor.rgb, _BaseColor.rgb, smoothstep(0.0, 0.58, dense));
                    albedo = lerp(albedo, _DeepColor.rgb, smoothstep(0.58, 1.0, dense));

                    // dispersing top and thin edges lean warm; per-clump facets vary slightly
                    albedo = lerp(albedo, _RimColor.rgb, saturate((1.0 - dense) * 0.22 + h * 0.08));

                    // v12: the source keeps the saturated orange, the tail washes out
                    // toward the pale rim tint (40% by the dissolving top).
                    float tail = smoothstep(0.25, 1.0, h);
                    albedo = lerp(albedo, _RimColor.rgb, 0.40 * tail);
                    albedo *= 0.94 + 0.12 * saturate(detail * 0.5 + 0.5);

                    // slight warm self-emission keeps orange smoke readable in shade;
                    // it fades with height so the thin tail does not glow against the sky.
                    float3 emissive = _BaseColor.rgb * (0.10 + 0.08 * (1.0 - dense))
                        * (1.0 - 0.55 * tail);
                    float3 sampleCol = albedo * (shade(rd, h, d2, shape, detail) + emissive);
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
