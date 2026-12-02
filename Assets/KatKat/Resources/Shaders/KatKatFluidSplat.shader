// 2026-12-01 tank prototipi: sıvı parçacıklarını yoğunluk dokusuna basar (toplamalı, yumuşak düşüş).
Shader "KatKat/FluidSplat"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2.0 - 1.0;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv);
                float f = saturate(1.0 - r2);
                f = f * f;
                return float4(f, 0, 0, 0); // yalnız yoğunluk (R)
            }
            ENDCG
        }
    }
}
