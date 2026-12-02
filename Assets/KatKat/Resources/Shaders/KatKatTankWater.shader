// 2026-12-01 tank prototipi: tanktaki su tek parça kütle (kullanıcı: "suyun içi hafif tazyikli olur baloncuk olur üst kısmı
// dalgalanır"). Yüzey birkaç sinüsle yavaş dalgalanır, gider akarken delik üstünde hafif çöker; içte yükselen baloncuklar;
// derinlikle koyulaşan renk, arka planı hafifçe kıran cam etkisi.
Shader "KatKat/TankWater"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.42, 0.76, 1.0, 0.55)
        _Deep ("Deep", Color) = (0.04, 0.27, 0.62, 0.9)
        _Surface ("Surface Y", Float) = 0
        _Bottom ("Bottom Y", Float) = -1
        _HoleX ("Hole X", Float) = 0
        _HoleW ("Hole W", Float) = 0.5
        _Flow ("Flow", Float) = 0
        _Amp ("Wave Amp", Float) = 0.05
        _Kind ("Kind", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        GrabPass { "_TankGrab" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _TankGrab;
            float4 _Shallow, _Deep;
            float _Surface, _Bottom, _HoleX, _HoleW, _Flow, _Amp, _Kind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 wp : TEXCOORD0; float4 grab : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xy;
                o.grab = ComputeGrabScreenPos(o.pos);
                return o;
            }

            float hash11(float p) { p = frac(p * 0.1031); p *= p + 33.33; p *= p + p; return frac(p); }

            float SurfaceAt(float x, float t)
            {
                float k = 1.0 / max(_HoleW, 1e-4);
                float w = sin(x * 1.3 * k + t * 1.1) * 0.55 + sin(x * 2.3 * k - t * 1.6) * 0.3 + sin(x * 4.1 * k + t * 2.3) * 0.15;
                float dx = (x - _HoleX) / (_HoleW * 1.6);
                float dip = _Flow * exp(-dx * dx) * 2.2;
                return _Surface + _Amp * (w - dip);
            }

            float4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float x = i.wp.x, y = i.wp.y;
                float s = SurfaceAt(x, t);
                float aa = _HoleW * 0.03;
                float a = saturate((s - y) / aa);
                if (a <= 0.001) discard;
                float depth = saturate((s - y) / max(1e-4, s - _Bottom));
                float4 c = lerp(_Shallow, _Deep, sqrt(depth));
                // Yüzey eğimi (ışık): türev yaklaşık.
                float slope = (SurfaceAt(x + aa, t) - SurfaceAt(x - aa, t)) / (2.0 * aa);
                float band = saturate(1.0 - (s - y) / (_Amp * 1.6));
                float3 col;
                if (_Kind < 0.5)
                {
                    float4 gp = i.grab;
                    gp.x += sin(y * 9.0 / _HoleW + t * 1.7) * 0.004 * gp.w;
                    float3 bg = tex2Dproj(_TankGrab, gp).rgb;
                    col = lerp(bg, c.rgb, c.a);
                }
                else col = c.rgb;
                col += band * (0.28 + 0.25 * saturate(-slope * 3.0)) * float3(0.85, 0.95, 1.0);
                // Hafif tazyikli yükselen baloncuklar (sütun başına bir baloncuk, %40'ı görünür).
                if (_Kind < 0.5)
                {
                    float B = _HoleW * 0.45;
                    float id = floor(x / B);
                    float h = hash11(id + 17.0);
                    if (h < 0.4)
                    {
                        float sp = 0.18 + 0.25 * hash11(id * 3.1);
                        float ph = frac(t * sp + h * 7.0);
                        float by = lerp(_Bottom, s, ph);
                        float bx = (id + 0.5 + 0.25 * sin(t * 2.0 + h * 40.0)) * B;
                        float r = B * (0.07 + 0.08 * hash11(id * 7.7)) * (0.7 + 0.5 * ph);
                        float d = length(float2(x - bx, y - by));
                        float ring = smoothstep(r, r * 0.75, d) * (1.0 - smoothstep(r * 0.75, r * 0.35, d) * 0.7);
                        col += ring * 0.45 * (1.0 - ph * 0.5);
                    }
                }
                return float4(col, a);
            }
            ENDCG
        }
    }
}
