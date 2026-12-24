Shader "Hidden/RescueSmoke/V5VolumetricRaymarch"
{
    Properties
    {
        _MainTex ("Unused", 2D) = "black" {}
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            #define MAX_NODES 40

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            sampler3D _V5NoiseTex;
            sampler2D _V5BlueNoiseTex;
            float4 _V5BlueNoiseTex_TexelSize;

            float4 _CamWorldPos;
            float4 _CamForward;
            float4 _FrustumTL;
            float4 _FrustumTR;
            float4 _FrustumBL;
            float4 _FrustumBR;

            float4 _V5BoundsSphere;

            int _V5NodeCount;
            float4 _V5NodePosR[MAX_NODES]; // xyz = worldPos, w = plume radius (m)
            float4 _V5NodeMeta[MAX_NODES]; // x = ageFrac (0..1), y = densityWeight (0..1), z = arcDist (m), w = columnId

            float4 _SunDir;
            float4 _SunColor;
            float4 _AmbientColor;

            // Monotonically integrated 3D noise offsets (accumulated frame-by-frame in C# as offset += vel * dt,
            // plus FloatingOrigin jump compensation — NEVER vel * totalTime, so wind drops NEVER reverse flow!)
            float4 _V5FlowOffset;   // xyz = integrated wind+buoyancy world offset (m), w = detailScale
            float4 _V5NozzleJetVec; // xyz = nozzleAxis * integratedJetPhase (m), w = unused

            float4 _SmokeColorLit;
            float4 _SmokeColorCore;
            float4 _SmokeColorShadow;
            float4 _V5Params0; // x = maxSteps, y = densityMult, z = billowStrength, w = noiseScale
            float4 _V5Params1; // x = shadowStrength, y = powderStrength, z = forwardScatter, w = ambientFloor
            float4 _V5Params2; // x = animTime, y = frameIndex, z = volumeFadeStartM, w = volumeFadeEndM
            float4 _V5HelmetCutout; // xyz = world center of helmet/head, w = exact visual radius (0 = disabled)
            float4 _V5BeaconLight;  // xyz = beacon world position, w = strobe flash level (0..1)
            float4 _V5GroundPlane;  // xyz = local up normal, w = dot(groundPoint, up) for runway/terrain shadow fallback

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // Blitted with Texture2D.whiteTexture -> v.uv is guaranteed standard bottom-left (0,0) to top-right (1,1)
                o.uv = v.uv;
                return o;
            }

            float2 IntersectSphere(float3 ro, float3 rd, float3 center, float radius)
            {
                float3 oc = ro - center;
                float b = dot(oc, rd);
                float c = dot(oc, oc) - radius * radius;
                float h = b * b - c;
                if (h < 0.0) return float2(1e9, -1e9);
                h = sqrt(h);
                return float2(-b - h, -b + h);
            }

            float2 IntersectSegmentSphereBound(float3 ro, float3 rd, float3 a, float3 b, float rPad)
            {
                float3 mid = (a + b) * 0.5;
                float halfLen = length(b - a) * 0.5;
                return IntersectSphere(ro, rd, mid, halfLen + rPad);
            }

            float PhaseHG(float cosTheta, float g)
            {
                float g2 = g * g;
                float denom = max(1.0 + g2 - 2.0 * g * cosTheta, 0.05);
                return (1.0 - g2) / (denom * sqrt(denom));
            }

            float SmoothMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / max(k, 1e-4));
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            float EvalPlumeSpine(float3 p, out float outAge, out float outWeight, out float outArc, out float outR)
            {
                float bestQ = 10.0;
                float wSum = 0.0;
                float ageAcc = 0.0;
                float weightAcc = 0.0;
                float arcAcc = 0.0;
                float rAcc = 0.0;

                int n = min(_V5NodeCount, MAX_NODES);
                [loop]
                for (int i = 0; i < n - 1; i++)
                {
                    float4 mA = _V5NodeMeta[i];
                    float4 mB = _V5NodeMeta[i + 1];
                    if (abs(mA.w - mB.w) > 0.5) continue;

                    float4 pA = _V5NodePosR[i];
                    float4 pB = _V5NodePosR[i + 1];

                    float3 mid = (pA.xyz + pB.xyz) * 0.5;
                    float segHalf = length(pB.xyz - pA.xyz) * 0.5;
                    float maxR = max(pA.w, pB.w) * 1.95 + segHalf;
                    float3 toMid = p - mid;
                    if (dot(toMid, toMid) > maxR * maxR) continue;

                    float3 ab = pB.xyz - pA.xyz;
                    float ab2 = dot(ab, ab);
                    float h = ab2 > 1e-6 ? saturate(dot(p - pA.xyz, ab) / ab2) : 0.0;

                    float3 closest = pA.xyz + ab * h;
                    float r = max(lerp(pA.w, pB.w, h), 0.022);
                    float dist = length(p - closest);
                    float q = dist / r;

                    if (q < 1.95)
                    {
                        bestQ = SmoothMin(bestQ, q, 0.18);
                        float w = exp(-q * q * 2.8);
                        float age = lerp(mA.x, mB.x, h);
                        float dWeight = lerp(mA.y, mB.y, h);
                        float arc = lerp(mA.z, mB.z, h);

                        ageAcc += w * age;
                        weightAcc += w * dWeight;
                        arcAcc += w * arc;
                        rAcc += w * r;
                        wSum += w;
                    }
                }

                if (wSum > 1e-5)
                {
                    float inv = 1.0 / wSum;
                    outAge = ageAcc * inv;
                    outWeight = weightAcc * inv;
                    outArc = arcAcc * inv;
                    outR = rAcc * inv;
                }
                else
                {
                    outAge = 1.0;
                    outWeight = 0.0;
                    outArc = 0.0;
                    outR = 1.0;
                }

                return bestQ;
            }

            float SamplePlumeDensity(float3 p, float q, float ageFrac, float dWeight, float arcDist, float localR)
            {
                if (q >= 1.88 || dWeight <= 0.002) return 0.0;

                float baseScale = _V5Params0.w;
                float billowStr = _V5Params0.z;

                float billowGrow = smoothstep(0.05, 1.35, arcDist);
                float tailT = smoothstep(0.38, 1.0, ageFrac);

                // 主下游风场平流坐标（全程各向同性 1:1:1，绝不对坐标做 lerp，彻底杜绝相位剪切条纹）
                float3 pAdv = p - _V5FlowOffset.xyz;

                // Fixed isotropic 3D octave periods (1:1:1 round spheres everywhere, zero phase-compression bristles!)
                float sScale = max(baseScale, 0.25);
                float4 nCoarse = tex3Dlod(_V5NoiseTex, float4(pAdv * (sScale / 16.5), 0.0));
                float3 warp = (float3(nCoarse.a, nCoarse.r, nCoarse.g) - 0.5) * lerp(0.20, 0.85, billowGrow);

                float4 nMid  = tex3Dlod(_V5NoiseTex, float4((pAdv + warp * 0.9) * (sScale / 5.4), 0.0));
                float4 nFine = tex3Dlod(_V5NoiseTex, float4((pAdv - warp * 0.4) * (sScale / 1.85), 0.0));

                // 双相标量融合（Value Blending）：近源喷口区独立采样沿喷口高速冲腾的 3D 射流云团，
                // 仅混合采样后的标量值（不混合坐标），既呈现真实高速喷射翻滚感，又 100% 零拉丝/零材质断层！
                float jetMask = (1.0 - smoothstep(0.25, 1.35, arcDist)) * smoothstep(0.02, 0.14, arcDist);
                float domeJet = 0.5;
                float pinchJet = 0.0;
                if (jetMask > 0.01)
                {
                    float3 pJet = p - _V5NozzleJetVec.xyz;
                    float4 nJet = tex3Dlod(_V5NoiseTex, float4((pJet - warp * 0.15) * (sScale / 0.68), 0.0));
                    domeJet = pow(saturate(nJet.r * 0.46 + nJet.g * 0.54), 0.74);
                    pinchJet = pow(1.0 - nJet.g, 2.0) * 0.34 + pow(1.0 - nJet.r, 1.9) * 0.18;
                }

                float wFine   = 1.0 - smoothstep(0.12, 0.90, localR);
                float wCoarse = smoothstep(0.55, 2.20, localR);
                float wMid    = saturate(1.25 - wFine * 0.65 - wCoarse * 0.55);
                float wNorm   = 1.0 / max(wFine + wMid + wCoarse, 1e-4);
                wFine *= wNorm; wMid *= wNorm; wCoarse *= wNorm;

                float domeFine   = pow(saturate(nFine.r * 0.45 + nFine.g * 0.55), 0.76);
                float domeMid    = pow(saturate(nMid.r * 0.45 + nMid.g * 0.55), 0.72);
                float domeCoarse = pow(saturate(nCoarse.r * 0.48 + nCoarse.g * 0.52), 0.74);

                float cauliflowerAdv = domeFine * wFine + domeMid * wMid + domeCoarse * wCoarse;
                float cauliflower = lerp(cauliflowerAdv, domeJet, jetMask * 0.58);

                float pinchMid    = pow(1.0 - nMid.g, 2.2) * 0.36 + pow(1.0 - nMid.r, 2.0) * 0.20;
                float pinchCoarse = pow(1.0 - nCoarse.g, 2.2) * 0.38;
                float crevice = (pinchMid * (wMid + wFine * 0.5) + pinchCoarse * wCoarse) * lerp(0.35, 1.0, billowGrow)
                              + pinchJet * jetMask * 0.62;
                cauliflower = saturate(cauliflower - crevice);

                float dispAmp = billowStr * lerp(0.72, 1.28, billowGrow);
                float qEffective = q - (cauliflower - 0.44) * dispAmp;

                float edgeSoftness = lerp(0.15, 0.95, pow(tailT, 0.85));
                float radial = saturate((1.0 - qEffective) / edgeSoftness);
                radial = radial * radial * (3.0 - 2.0 * radial);

                float cloudSignal = nCoarse.r * 0.55 + nMid.r * 0.30 + nCoarse.g * 0.15;
                float wispThresholdLow  = lerp(-0.40, 0.52, pow(tailT, 1.25));
                float wispThresholdHigh = lerp( 0.25, 0.92, tailT);
                float wispMask = smoothstep(wispThresholdLow, wispThresholdHigh, cloudSignal);

                float invR = 1.0 / max(pow(max(localR, 0.024), 0.92), 0.022);
                float tailDilute = lerp(1.0, 0.16, pow(tailT, 1.05));

                float density = radial * wispMask * invR * tailDilute * dWeight * _V5Params0.y * 1.15;

                // Pixel-exact helmet/head SDF cutout with tight 3D turbulent feathering:
                // Keeps helmet interior strictly smoke-free while letting scaled-down smoke hug the visor closely
                if (_V5HelmetCutout.w > 0.01)
                {
                    float dHelmet = length(p - _V5HelmetCutout.xyz) - _V5HelmetCutout.w;
                    float edgeNoise = nFine.r * 0.65 + nMid.g * 0.35;
                    float hardInner = smoothstep(0.0, 0.008, dHelmet);
                    float wispyEdge = smoothstep(0.0, 0.032, dHelmet - edgeNoise * 0.022);
                    density *= hardInner * wispyEdge;
                }

                return max(density, 0.0);
            }

            float SmoothMax(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / max(k, 1e-4));
                return lerp(a, b, h) + k * h * (1.0 - h);
            }

            // KSP 原版风格浓烟地面投影（返回 0..1 阴影遮蔽强度，0=无影，1=满浓烟投影）：
            // 1) 严格屏蔽小绿人头盔球体内部，防止透明面罩穿透；
            // 2) 使用 SmoothMax 平滑包络 + 光滑加权交点 + 固定世界尺度低频噪声，彻底消除条纹与叠瓦；
            // 3) 紧凑干净的本影核心 + 柔和 PCF 风格边缘，对齐 KSP 小绿人原版影子质感。
            float EvalGroundShadowMask(float3 surfP, float3 sunDir, float sunIntensity, float distFade, float sceneDist)
            {
                float sunDayVis = smoothstep(0.42, 1.05, sunIntensity);
                float shadowDistFade = (1.0 - smoothstep(140.0, 260.0, sceneDist)) * distFade;
                if (sunDayVis <= 0.005 || shadowDistFade <= 0.005)
                {
                    return 0.0;
                }

                // 屏蔽小绿人头盔/头部区域（含透明面罩内部），杜绝阴影穿透头盔
                float helmetMask = 1.0;
                if (_V5HelmetCutout.w > 0.01)
                {
                    float dH = length(surfP - _V5HelmetCutout.xyz);
                    if (dH < _V5HelmetCutout.w + 0.08) return 0.0;
                    helmetMask = smoothstep(_V5HelmetCutout.w + 0.08, _V5HelmetCutout.w + 0.22, dH);
                }

                // 包围球快速剪枝：从地面点沿太阳方向发出的射线若不穿过大包围球直接跳过
                float3 ocB = _V5BoundsSphere.xyz - surfP;
                float bProj = dot(ocB, sunDir);
                float bRad = _V5BoundsSphere.w + 2.2;
                if (bProj < -bRad) return 0.0;
                float bPerp2 = dot(ocB, ocB) - bProj * bProj;
                if (bPerp2 > bRad * bRad) return 0.0;

                float envOcc = 0.0;
                float3 hitPtAcc = float3(0.0, 0.0, 0.0);
                float hitWAcc = 0.0;
                int n = min(_V5NodeCount, MAX_NODES);
                float densityMult = _V5Params0.y;

                [loop]
                for (int i = 0; i < n - 1; i++)
                {
                    float4 mA = _V5NodeMeta[i];
                    float4 mB = _V5NodeMeta[i + 1];
                    if (abs(mA.w - mB.w) > 0.5) continue;

                    float4 pA = _V5NodePosR[i];
                    float4 pB = _V5NodePosR[i + 1];

                    float3 ab = pB.xyz - pA.xyz;
                    float3 mid = (pA.xyz + pB.xyz) * 0.5;
                    float segHalf = length(ab) * 0.5;
                    float rBound = max(pA.w, pB.w) * 1.45 + segHalf + 1.0;

                    float3 oc = mid - surfP;
                    float tProj = dot(oc, sunDir);
                    if (tProj < -rBound) continue;
                    float perp2 = dot(oc, oc) - tProj * tProj;
                    if (perp2 > rBound * rBound) continue;

                    float3 w0 = surfP - pA.xyz;
                    float b = dot(sunDir, ab);
                    float c = dot(ab, ab);
                    float d = dot(sunDir, w0);
                    float e = dot(ab, w0);
                    float denom = max(c - b * b, 1e-5);
                    float h = saturate((e - b * d) / denom);

                    float tHit = max(0.0, dot((pA.xyz + ab * h) - surfP, sunDir));
                    if (tHit <= 0.12) continue;

                    h = saturate(dot((surfP + sunDir * tHit) - pA.xyz, ab) / max(c, 1e-5));
                    float3 segPt = pA.xyz + ab * h;
                    float3 rayPt = surfP + sunDir * tHit;
                    float dist = length(rayPt - segPt);

                    float r = max(lerp(pA.w, pB.w, h), 0.025);
                    // 细烟柱门控：喷口刚喷出那段细烟不投细针影，自然衔接小绿人原版影子
                    float thickFade = smoothstep(0.08, 0.24, r);
                    if (thickFade <= 0.01) continue;

                    // 紧凑干净的 KSP 风格半影边界（贴合烟柱真实轮廓，绝不糊成大片灰污渍）
                    float penumbraR = r * 1.08 + tHit * 0.018;
                    if (dist >= penumbraR) continue;

                    float qn = dist / penumbraR;
                    // KSP PCF 风格：内部平坦均匀、外缘 ~35% 柔和过渡，绝无硬边也绝不发虚
                    float radialProf = 1.0 - smoothstep(0.52, 1.0, qn);

                    float age = lerp(mA.x, mB.x, h);
                    float dWeight = lerp(mA.y, mB.y, h);
                    float tailT = smoothstep(0.35, 1.0, age);
                    float tailDilute = lerp(1.0, 0.12, pow(tailT, 1.10));
                    float nearSelfFade = smoothstep(0.12, 0.45, tHit);
                    float heightSoft = 1.0 / (1.0 + tHit * 0.018);

                    // 浓度因子：只有烟雾浓度足够高的段才会达到 1.0
                    float concFactor = smoothstep(0.28, 1.15, tailDilute * dWeight * densityMult * 0.62);
                    float segOcc = radialProf * concFactor * thickFade * nearSelfFade * heightSoft;

                    // SmoothMax 平滑包络：彻底杜绝多段胶囊叠加产生的条纹/叠瓦
                    envOcc = SmoothMax(envOcc, segOcc, 0.12);

                    float w = segOcc * segOcc;
                    hitPtAcc += rayPt * w;
                    hitWAcc += w;
                }

                if (envOcc <= 0.005) return 0.0;

                // 光滑加权交点 + 固定各向同性低频云团噪声：轻微柔化边缘轮廓，100% 零跳变零拉丝
                if (hitWAcc > 1e-5)
                {
                    float3 avgPt = hitPtAcc / hitWAcc;
                    float3 pAdv = avgPt - _V5FlowOffset.xyz;
                    float sScale = max(_V5Params0.w, 0.25);
                    float4 nCloud = tex3Dlod(_V5NoiseTex, float4(pAdv * (sScale / 6.5), 0.0));
                    float edgeWave = (nCloud.r * 0.6 + nCloud.g * 0.4 - 0.5) * 0.22;
                    envOcc = saturate(envOcc + edgeWave * envOcc * (1.0 - envOcc) * 2.5);
                }

                return saturate(envOcc) * sunDayVis * shadowDistFade * helmetMask;
            }

            half4 frag(v2f i) : SV_Target
            {
                if (_V5NodeCount < 2 || _V5BoundsSphere.w <= 0.01)
                {
                    return half4(0, 0, 0, 1);
                }

                float3 topDir = lerp(_FrustumTL.xyz, _FrustumTR.xyz, i.uv.x);
                float3 botDir = lerp(_FrustumBL.xyz, _FrustumBR.xyz, i.uv.x);
                float3 rayDir = normalize(lerp(botDir, topDir, i.uv.y));
                float3 rayOrigin = _CamWorldPos.xyz;

                float camToBounds = length(_V5BoundsSphere.xyz - rayOrigin);
                float distFade = 1.0 - smoothstep(_V5Params2.z, _V5Params2.w, camToBounds);
                if (distFade <= 0.003)
                {
                    return half4(0, 0, 0, 1);
                }

                float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
                float eyeZ = LinearEyeDepth(rawDepth);
                float cosView = max(dot(rayDir, _CamForward.xyz), 0.05);
                float sceneDist = eyeZ / cosView;

                // 深度图 + 精确地面平面双模重建阴影接收点（兼容 KSP 跑道/地形未写入 Camera00 深度图）
                float shadowDist = sceneDist;
                if (dot(_V5GroundPlane.xyz, _V5GroundPlane.xyz) > 0.5)
                {
                    float denomG = dot(rayDir, _V5GroundPlane.xyz);
                    if (denomG < -0.005)
                    {
                        float planeDist = (_V5GroundPlane.w - dot(rayOrigin, _V5GroundPlane.xyz)) / denomG;
                        if (planeDist > 0.1 && planeDist < shadowDist)
                        {
                            shadowDist = planeDist;
                        }
                    }
                }

                float3 sunDir = normalize(_SunDir.xyz);
                float groundShadowMask = 0.0;
                if (_V5NozzleJetVec.w > 0.5 && shadowDist < 260.0 && _SunColor.a > 0.42)
                {
                    float3 surfP = rayOrigin + rayDir * shadowDist;
                    groundShadowMask = EvalGroundShadowMask(surfP, sunDir, _SunColor.a, distFade, shadowDist);
                }
                // 对齐 KSP 原版影子的压暗比例与冷蓝天光色温（遮住暖白太阳光、保留天空环境散射光）
                float groundShadowT = 1.0 - groundShadowMask * 0.48;
                float3 groundShadowTint = _AmbientColor.rgb * (groundShadowMask * 0.042);

                float2 coarseHit = IntersectSphere(rayOrigin, rayDir, _V5BoundsSphere.xyz, _V5BoundsSphere.w);
                if (coarseHit.y <= 0.0 || coarseHit.x >= coarseHit.y || coarseHit.x >= sceneDist)
                {
                    return half4(groundShadowTint, groundShadowT);
                }

                float tightMin = 1e9;
                float tightMax = -1e9;
                int nNodes = min(_V5NodeCount, MAX_NODES);
                [loop]
                for (int k = 0; k < nNodes - 1; k++)
                {
                    if (abs(_V5NodeMeta[k].w - _V5NodeMeta[k + 1].w) > 0.5) continue;
                    float4 pA = _V5NodePosR[k];
                    float4 pB = _V5NodePosR[k + 1];
                    float rPad = max(pA.w, pB.w) * 1.92;
                    float2 sh = IntersectSegmentSphereBound(rayOrigin, rayDir, pA.xyz, pB.xyz, rPad);
                    if (sh.y > 0.0 && sh.x < sh.y)
                    {
                        tightMin = min(tightMin, sh.x);
                        tightMax = max(tightMax, sh.y);
                    }
                }

                if (tightMax <= 0.0 || tightMin >= tightMax)
                {
                    return half4(groundShadowTint, groundShadowT);
                }

                float tStart = max(tightMin, 0.02);
                float tEnd = min(tightMax, sceneDist);
                if (tEnd <= tStart + 0.004)
                {
                    return half4(groundShadowTint, groundShadowT);
                }

                float marchLen = tEnd - tStart;
                int maxSteps = (int)clamp(_V5Params0.x, 16.0, 56.0);
                // 近密远疏非线性步进：短跨距保持均匀，沿烟柱纵轴长跨距(>4m)时将高密度步长集中到近源细烟柱，
                // 彻底消除纵轴视角下跨过近源细烟柱导致的颗粒状断层，且总步数不变、零额外开销！
                float pExp = lerp(1.0, 1.85, smoothstep(4.0, 35.0, marchLen));
                float invSteps = 1.0 / (float)maxSteps;

                // Static spatial blue-noise jitter (no temporal frame cycling while moving camera!)
                float2 bnUv = i.pos.xy * _V5BlueNoiseTex_TexelSize.xy;
                float jitter = tex2Dlod(_V5BlueNoiseTex, float4(bnUv, 0.0, 0.0)).r;

                float cosTheta = dot(rayDir, sunDir);
                float phase = lerp(PhaseHG(cosTheta, -0.22), PhaseHG(cosTheta, _V5Params1.z), 0.72);
                phase = clamp(phase, 0.62, 2.45);

                float3 sunCol = _SunColor.rgb * _SunColor.a;
                float3 ambCol = _AmbientColor.rgb;
                float shadowStr = _V5Params1.x;
                float powderStr = _V5Params1.y;
                float ambFloor = _V5Params1.w;

                float3 scattered = float3(0.0, 0.0, 0.0);
                float transmittance = 1.0;

                [loop]
                for (int s = 0; s < maxSteps; s++)
                {
                    if (transmittance < 0.008) break;

                    float u0 = ((float)s + jitter) * invSteps;
                    if (u0 >= 1.0) break;
                    float u1 = min(((float)(s + 1) + jitter) * invSteps, 1.0);
                    float t0 = tStart + marchLen * pow(u0, pExp);
                    float t1 = tStart + marchLen * pow(u1, pExp);
                    float stepDt = max(t1 - t0, 0.002);
                    float t = 0.5 * (t0 + t1);
                    if (t >= tEnd) break;

                    float3 p = rayOrigin + rayDir * t;
                    float ageFrac, dWeight, arcDist, localR;
                    float q = EvalPlumeSpine(p, ageFrac, dWeight, arcDist, localR);

                    if (q < 1.88 && dWeight > 0.002)
                    {
                        float dens = SamplePlumeDensity(p, q, ageFrac, dWeight, arcDist, localR) * distFade;
                        if (dens > 0.002)
                        {
                            float sAge1, sW1, sArc1, sR1;
                            float step1 = max(localR * 0.35, 0.025);
                            float3 sp1 = p + sunDir * step1;
                            float sq1 = EvalPlumeSpine(sp1, sAge1, sW1, sArc1, sR1);
                            float sDens1 = sq1 < 1.82 ? SamplePlumeDensity(sp1, sq1, sAge1, sW1, sArc1, sR1) : 0.0;

                            float sAge2, sW2, sArc2, sR2;
                            float step2 = max(localR * 1.15, 0.08);
                            float3 sp2 = p + sunDir * step2;
                            float sq2 = EvalPlumeSpine(sp2, sAge2, sW2, sArc2, sR2);
                            float sDens2 = sq2 < 1.75 ? SamplePlumeDensity(sp2, sq2, sAge2, sW2, sArc2, sR2) : 0.0;

                            float shadowOD = (sDens1 * step1 * 1.05 + sDens2 * step2 * 0.72) * shadowStr;

                            float beer = exp(-shadowOD);
                            float powder = 1.0 - powderStr * exp(-shadowOD * 2.5);
                            float multiScatter = exp(-shadowOD * 0.18) * 0.42;
                            float sunEnergy = max(beer * (0.64 + 0.82 * powder), multiScatter);

                            float litT = saturate(sunEnergy * 0.90);
                            float3 pigment = litT < 0.45
                                ? lerp(_SmokeColorShadow.rgb, _SmokeColorCore.rgb, litT / 0.45)
                                : lerp(_SmokeColorCore.rgb, _SmokeColorLit.rgb, (litT - 0.45) / 0.55);

                            float tailMist = smoothstep(0.42, 1.0, ageFrac);
                            pigment = lerp(pigment, lerp(_SmokeColorCore.rgb, _SmokeColorLit.rgb, 0.78), tailMist * 0.38);

                            // Warm-tinted ambient scatter preserves high-chroma signal orange even on shadowed sides
                            float3 warmAmb = lerp(ambCol, _SmokeColorCore.rgb * 1.15, 0.35);
                            float rimAmb = ambFloor * lerp(0.60, 1.32, saturate(q * 0.75));
                            float3 lightIn = sunCol * (sunEnergy * phase) + warmAmb * rimAmb;

                            // Distress strobe internal volumetric scattering: illuminates nearby smoke from within on each double-flash!
                            if (_V5BeaconLight.w > 0.02)
                            {
                                float3 toBeacon = p - _V5BeaconLight.xyz;
                                float bDist2 = dot(toBeacon, toBeacon);
                                float bAtten = 1.0 / (1.0 + bDist2 * 1.35);
                                float bCutoff = 1.0 - smoothstep(1.4, 2.8, sqrt(bDist2));
                                float bGlow = _V5BeaconLight.w * bAtten * bCutoff * 1.75;
                                lightIn += float3(1.00, 0.58, 0.16) * bGlow;
                            }

                            float3 stepColor = pigment * lightIn;
                            // Hue-preserving highlight shoulder: prevents R channel clipping from washing orange out to peach/white
                            float maxC = max(stepColor.r, max(stepColor.g, stepColor.b));
                            if (maxC > 1.0)
                            {
                                float softMax = 1.0 + (maxC - 1.0) / (1.0 + 0.85 * (maxC - 1.0));
                                stepColor *= (softMax / maxC);
                            }

                            float stepT = exp(-dens * stepDt);
                            scattered += transmittance * stepColor * (1.0 - stepT);
                            transmittance *= stepT;
                        }
                    }
                }

                return half4(scattered + transmittance * groundShadowTint, transmittance * groundShadowT);
            }
            ENDCG
        }
    }
    Fallback Off
}
