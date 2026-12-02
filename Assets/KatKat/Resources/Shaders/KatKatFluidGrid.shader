// 2026-12-01 tank prototipi: alt-ızgara sıvı kütlesini (R), hızını (G,B) ve engelini (A) yoğunluk dokusuna aktarır.
// Yumuşatma yalnız açık hücreler üzerinden ağırlıklıdır (engel arkasındaki su birleşmez, taş kenarında su incelmez).
// Çıkış: R yoğunluk (kütle × kazanç), G/B hız (hücre/adım).
Shader "KatKat/FluidGrid"
{
    Properties
    {
        _GridTex ("Grid", 2D) = "black" {}
        _GridTexel ("Grid Texel", Vector) = (0.01, 0.01, 0, 0)
        _Smooth ("Smoothing", Float) = 1.2
        _Gain ("Density Gain", Float) = 2.4
    }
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

            sampler2D _GridTex;
            float4 _GridTexel;
            float _Smooth, _Gain;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }

            float4 frag (v2f i) : SV_Target
            {
                float4 c = tex2D(_GridTex, i.uv);
                float m = 0, vx = 0, vy = 0, wsum = 0;
                // 5×5 Gauss, yalnız açık örnekler (engel ağırlığı 0).
                [unroll] for (int y = -2; y <= 2; y++)
                [unroll] for (int x = -2; x <= 2; x++)
                {
                    float2 o = float2(x, y * 1.9) * _GridTexel.xy * _Smooth * 0.5; // dikeyde uzun: düşen sütundaki boğumlanma yumuşar
                    float4 s = tex2D(_GridTex, i.uv + o);
                    float g = exp(-(x * x + y * y) * 0.35) * (1.0 - s.a);
                    m += s.r * g; vx += s.g * g; vy += s.b * g; wsum += g;
                }
                if (wsum > 1e-4) { m /= wsum; vx /= wsum; vy /= wsum; }
                // İnce akıntı kaybolmasın: küçük kütle kazançla eşiğin üstüne taşınır; kendi hücresi doluysa en az o.
                float d = max(m, c.r * 0.45) * _Gain;
                return float4(d, vx, vy, 0);
            }
            ENDCG
        }
    }
}
