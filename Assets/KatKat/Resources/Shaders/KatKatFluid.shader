// 2026-12-01 tank prototipi: premium stilize su yüzeyi. Girdi: yoğunluk dokusu (R yoğunluk, G/B hız; KatKatFluidGrid) ve
// sıvı ızgarası (A engel). Yüzey eşikten (yüzey gerilimi = kenar yumuşaklığı), normal yoğunluk eğiminden; derinlikle koyulaşan
// renk, kırılma, ince yüzey çizgisi, durgun suda hafif dalga, akış yönünde hareket eden parıltı çizgileri, hızlı akışta köpük,
// seyrek baloncuk. Engel hücrelerinde çizilmez. _DebugView 1: engel, 2: akış yönü.
Shader "KatKat/Fluid"
{
    Properties
    {
        _FluidTex ("Fluid", 2D) = "black" {}
        _GridTex ("Grid", 2D) = "black" {}
        _Shallow ("Shallow", Color) = (0.36, 0.82, 1.0, 1)
        _Deep ("Deep", Color) = (0.05, 0.36, 0.82, 1)
        _Transparency ("Transparency", Float) = 0.38
        _Threshold ("Threshold", Float) = 0.32
        _Tension ("Tension", Float) = 0.14
        _Highlight ("Highlight", Float) = 0.9
        _WaveAmp ("Wave Amp", Float) = 0.08
        _WaveFreq ("Wave Freq", Float) = 2.2
        _FlowSpeed ("Flow Speed", Float) = 1.4
        _Refract ("Refract", Float) = 0.025
        _Foam ("Foam Threshold", Float) = 0.28
        _Bubble ("Bubbles", Float) = 0.25
        _Kind ("Kind", Float) = 0
        _DebugView ("Debug", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        GrabPass { "_FluidGrab" }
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

            sampler2D _FluidTex, _GridTex, _FluidGrab;
            float4 _Shallow, _Deep, _Texel, _CamRect, _GridRect;
            float _Transparency, _Threshold, _Tension, _Highlight, _WaveAmp, _WaveFreq, _FlowSpeed, _Refract, _Foam, _Bubble, _Kind, _DebugView, _FlipY, _CellSize;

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

            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), u.x), lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), u.x), u.y);
            }

            float2 FUV(float2 wp)
            {
                float2 uv = (wp - _CamRect.xy) / _CamRect.zw;
                if (_FlipY > 0.5) uv.y = 1.0 - uv.y;
                return uv;
            }

            float4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 wp = i.wp;
                float2 g = (wp - _GridRect.xy) / _GridRect.zw;
                float solid = 0;
                if (g.x >= 0 && g.x <= 1 && g.y >= 0 && g.y <= 1) solid = tex2D(_GridTex, g).a;
                if (_DebugView > 0.5 && _DebugView < 1.5 && solid > 0.5) return float4(0.9, 0.15, 0.2, 0.45);
                if (solid > 0.5) discard;

                float2 uv = FUV(wp);
                float4 f = tex2D(_FluidTex, uv);
                float d = f.r;
                float2 vel = float2(f.g, -f.b); // dünya: y yukarı
                float spd = length(vel);
                float calm = 1.0 - saturate(spd * 5.0);
                float cs = max(_CellSize, 1e-4);
                float wave = (sin(wp.x / cs * 0.12 * _WaveFreq + t * 1.6) * 0.6 + sin(wp.x / cs * 0.29 * _WaveFreq - t * 2.3) * 0.4) * _WaveAmp * calm;
                float th = _Threshold + wave;
                float a = smoothstep(th - _Tension * 0.5, th + _Tension * 0.5, d);
                if (a <= 0.01) discard;

                if (_DebugView > 1.5)
                {
                    float2 dir = spd > 1e-4 ? vel / spd : float2(0, 0);
                    return float4(dir * 0.5 + 0.5, saturate(spd * 3.0), 0.85 * a);
                }

                float dx = tex2D(_FluidTex, uv + float2(_Texel.x, 0)).r - tex2D(_FluidTex, uv - float2(_Texel.x, 0)).r;
                float dy = tex2D(_FluidTex, uv + float2(0, _Texel.y)).r - tex2D(_FluidTex, uv - float2(0, _Texel.y)).r;
                if (_FlipY > 0.5) dy = -dy;
                float3 n = normalize(float3(-dx * 1.4, -dy * 1.4, 1.0));
                // Gerçek derinlik: yüzeye (yukarıdaki ilk boşluğa) olan uzaklık; yüzeyde açık, derinde doygun.
                float up = (_FlipY > 0.5 ? -1.0 : 1.0) * cs * 2.2 / _CamRect.w;
                float below = 0;
                [unroll] for (int k = 1; k <= 10; k++) below += smoothstep(th - 0.15, th + 0.15, tex2D(_FluidTex, uv + float2(0, up * k * 0.7)).r);
                float depth = smoothstep(0.0, 1.0, below / 10.0);
                float4 c = lerp(_Shallow, _Deep, sqrt(depth));
                float body = lerp(1.0 - _Transparency, 0.93, depth);
                float3 L = normalize(float3(-0.45, 0.65, 0.62));
                float diff = saturate(dot(n, L)) * 0.3 + 0.75;
                float spec = pow(saturate(dot(reflect(-L, n), float3(0, 0, 1))), 36.0);
                float edge = 1.0 - smoothstep(th, th + 0.2, d);

                float3 col;
                if (_Kind < 0.5)
                {
                    float4 gp = i.grab;
                    gp.xy += n.xy * _Refract * gp.w;
                    float3 bg = tex2Dproj(_FluidGrab, gp).rgb;
                    col = lerp(bg, c.rgb * diff, body);
                }
                else
                {
                    // Taneli malzeme: desen akışla birlikte kayar (akan kısımda akış yönünde), durgun yığında yerinde durur.
                    float2 drift = spd > 0.02 ? (vel / spd) * t * (1.5 + spd * 10.0) * _FlowSpeed : float2(0, 0);
                    if (_Kind < 1.5)
                    {
                        // Çakıl: yuvarlak, gölgeli taneler (Voronoi), aralarında koyu derz.
                        float2 q = wp / cs * 0.55 - drift * 0.55;
                        float2 ip = floor(q), fp = frac(q);
                        float d1 = 8.0, d2 = 8.0, id = 0.0; float2 rc = float2(0, 0);
                        [unroll] for (int gy = -1; gy <= 1; gy++)
                        [unroll] for (int gx = -1; gx <= 1; gx++)
                        {
                            float2 gcell = float2(gx, gy);
                            float2 o = float2(hash21(ip + gcell), hash21(ip + gcell + 19.7));
                            float2 r = gcell + 0.15 + o * 0.7 - fp;
                            float dd = dot(r, r);
                            if (dd < d1) { d2 = d1; d1 = dd; id = hash21(ip + gcell + 3.3); rc = r; }
                            else if (dd < d2) d2 = dd;
                        }
                        float gap = smoothstep(0.0, 0.12, sqrt(d2) - sqrt(d1));
                        float3 pebA = float3(0.62, 0.6, 0.56), pebB = float3(0.48, 0.44, 0.4), pebC = float3(0.72, 0.66, 0.58);
                        float3 pc = id < 0.33 ? pebA : id < 0.66 ? pebB : pebC;
                        float shade = saturate(0.55 + dot(normalize(float3(-rc, 0.6)), L) * 0.5);
                        col = pc * shade * lerp(0.35, 1.0, gap) * (0.85 + 0.2 * (1.0 - depth));
                        col += pow(saturate(1.0 - length(rc + float2(0.12, -0.12)) * 2.2), 6.0) * 0.25 * gap; // taş parlaması
                    }
                    else
                    {
                        // Kum: ince taneler, hafif dalgalı tonlar ve seyrek parıltı.
                        float2 q = wp / cs * 3.2 - drift * 3.2;
                        float g1 = hash21(floor(q)), g2 = vnoise(q * 0.12);
                        float3 sandA = float3(0.96, 0.83, 0.55), sandB = float3(0.84, 0.66, 0.38);
                        col = lerp(sandB, sandA, g2 * 0.6 + g1 * 0.4) * diff * (0.88 + 0.12 * (1.0 - depth));
                        col += step(0.985, g1) * 0.35; // parıltı
                    }
                }
                // Hafif hareketli ışık desenleri (kostik), derinde ve durgun suda daha belirgin.
                if (_Kind < 0.5)
                {
                    float2 q = wp / cs;
                    float ca = vnoise(q * 0.22 + float2(t * 0.35, t * 0.2)) * vnoise(q * 0.31 - float2(t * 0.25, -t * 0.3));
                    col += smoothstep(0.32, 0.6, ca) * 0.16 * (0.3 + depth) * float3(0.8, 0.95, 1.0);
                }
                if (_Kind < 0.5)
                {
                    col += spec * 0.55 * _Highlight;
                    col += edge * edge * _Highlight * 0.55 * float3(0.75, 0.97, 1.0);
                }
                if (spd > 0.01 && _Kind < 0.5)
                {
                    float2 dir = vel / spd;
                    float2 p = wp / (cs * 7.0);
                    float along = dot(p, dir), across = dot(p, float2(-dir.y, dir.x));
                    // İnce, kaygan akış çizgileri: akışa dik şeritler, akış yönünde kayan parıltı.
                    float lane = 0.5 + 0.5 * sin(across * 4.0 + sin(across * 1.3 + t * 0.3) * 2.0);
                    float moving = 0.5 + 0.5 * sin(along * 5.0 - t * _FlowSpeed * (2.0 + spd * 8.0) + across * 3.0);
                    float streak = pow(lane, 10.0) * moving;
                    col += streak * saturate(spd * 4.0) * 0.12 * float3(0.85, 0.97, 1.0);
                    // Köpük yalnız yüzey kenarında ve hızlı akışta (çarpma, daralma çıkışı, tahliye).
                    float foam = saturate((spd - _Foam * 0.6) * 6.0) * edge;
                    float fn = vnoise(wp / cs * 0.35 + float2(t * 0.5, -t * 1.2) * dir);
                    foam *= smoothstep(0.35, 0.75, fn);
                    col = lerp(col, float3(0.95, 0.99, 1.0), foam * 0.75);
                }
                // Seyrek baloncuk: akan suda biraz daha sık, durgun derin suda (tank) çok seyrek, yavaşça yükselir.
                if (_Kind < 0.5)
                {
                    float2 bc = floor(wp / (cs * 3.0) - float2(0, t * 0.8));
                    float bh = hash21(bc);
                    if (bh < _Bubble * (0.12 * saturate(spd * 4.0) + 0.04 * depth))
                    {
                        float2 bp = (bc + 0.5 + float2(0, t * 0.8)) * cs * 3.0;
                        float r = cs * (0.3 + 0.35 * hash21(bc + 7.0));
                        float bd = length(wp - bp);
                        col += (smoothstep(r, r * 0.7, bd) - smoothstep(r * 0.7, r * 0.3, bd) * 0.6) * 0.4 * (0.3 + depth);
                    }
                }
                return float4(col, a);
            }
            ENDCG
        }
    }
}
