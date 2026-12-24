Shader "Hidden/RescueSmoke/V5BilateralUpsample"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "white" {}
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

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            sampler2D _V5SmokeTex;
            float4 _V5SmokeTex_TexelSize;

            sampler2D _V5HalfDepthTex;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uvScene : TEXCOORD0;
                float2 uvSmoke : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // IMPORTANT UNITY D3D11 MSAA RULE:
                // Graphics.Blit(src, dst, mat) ALREADY flips v.uv to match _MainTex (src)!
                // Therefore uvScene MUST always be v.uv unmodified, whereas our non-flipped auxiliary RTs
                // (_V5SmokeTex, _V5HalfDepthTex, _CameraDepthTexture) must un-flip Y when _MainTex_TexelSize.y < 0!
                o.uvScene = v.uv;
                o.uvSmoke = v.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0)
                    o.uvSmoke.y = 1.0 - o.uvSmoke.y;
                #endif
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half4 scene = tex2D(_MainTex, i.uvScene);

                float fullDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uvSmoke));

                float2 halfTexel = _V5SmokeTex_TexelSize.xy;
                float2 uv0 = i.uvSmoke + float2(-0.5, -0.5) * halfTexel;
                float2 uv1 = i.uvSmoke + float2( 0.5, -0.5) * halfTexel;
                float2 uv2 = i.uvSmoke + float2(-0.5,  0.5) * halfTexel;
                float2 uv3 = i.uvSmoke + float2( 0.5,  0.5) * halfTexel;

                half4 s0 = tex2D(_V5SmokeTex, uv0);
                half4 s1 = tex2D(_V5SmokeTex, uv1);
                half4 s2 = tex2D(_V5SmokeTex, uv2);
                half4 s3 = tex2D(_V5SmokeTex, uv3);

                if (s0.a > 0.999 && s1.a > 0.999 && s2.a > 0.999 && s3.a > 0.999)
                {
                    return scene;
                }

                float d0 = tex2D(_V5HalfDepthTex, uv0).r;
                float d1 = tex2D(_V5HalfDepthTex, uv1).r;
                float d2 = tex2D(_V5HalfDepthTex, uv2).r;
                float d3 = tex2D(_V5HalfDepthTex, uv3).r;

                float invRef = 1.0 / max(fullDepth, 0.35);
                float w0 = 1.0 / (0.001 + abs(fullDepth - d0) * invRef * 16.0);
                float w1 = 1.0 / (0.001 + abs(fullDepth - d1) * invRef * 16.0);
                float w2 = 1.0 / (0.001 + abs(fullDepth - d2) * invRef * 16.0);
                float w3 = 1.0 / (0.001 + abs(fullDepth - d3) * invRef * 16.0);

                float wSum = w0 + w1 + w2 + w3;
                half4 smoke = (s0 * w0 + s1 * w1 + s2 * w2 + s3 * w3) / max(wSum, 1e-4);

                half3 finalRgb = scene.rgb * smoke.a + smoke.rgb;
                return half4(finalRgb, scene.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
