Shader "Hidden/RescueSmoke/V5DepthCopy"
{
    Properties
    {
        _MainTex ("Unused", 2D) = "white" {}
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

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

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

            float4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
                float eyeZ = LinearEyeDepth(raw);
                return float4(eyeZ, 0, 0, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
