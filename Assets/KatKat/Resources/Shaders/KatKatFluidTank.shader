// 2026-12-01 tank prototipi (kullanıcı: "havuzdan aşağıya akan su görsel olarak iki ayrı bir şeymiş gibi duruyor"): tanktaki
// su, akan suyla aynı yoğunluk dokusuna basılır; tek yüzey (KatKatFluid) ikisini kesintisiz çizer. Yüzey yavaş dalgalanır,
// gider akarken delik üstünde hafifçe çöker. Çıkış: R yoğunluk (yüzeyin altında dolu, yumuşak kenar).
Shader "KatKat/FluidTank"
{
    Properties
    {
        _Surface ("Surface Y", Float) = 0
        _HoleX ("Hole X", Float) = 0
        _HoleW ("Hole W", Float) = 0.5
        _Flow ("Flow", Float) = 0
        _Amp ("Wave Amp", Float) = 0.05
        _Gain ("Gain", Float) = 2.4
        _Soft ("Edge", Float) = 0.02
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

            float _Surface, _HoleX, _HoleW, _Flow, _Amp, _Gain, _Soft;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 wp : TEXCOORD0; };

            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.wp = mul(unity_ObjectToWorld, v.vertex).xy; return o; }

            float4 frag (v2f i) : SV_Target
            {
                float t = _Time.y, x = i.wp.x;
                float k = 1.0 / max(_HoleW, 1e-4);
                float w = sin(x * 1.3 * k + t * 1.1) * 0.55 + sin(x * 2.3 * k - t * 1.6) * 0.3 + sin(x * 4.1 * k + t * 2.3) * 0.15;
                float dx = (x - _HoleX) / (_HoleW * 1.6);
                float s = _Surface + _Amp * (w - _Flow * exp(-dx * dx) * 2.2);
                float d = saturate((s - i.wp.y) / max(_Soft, 1e-4)) * _Gain;
                return float4(d, 0, 0, 0);
            }
            ENDCG
        }
    }
}
