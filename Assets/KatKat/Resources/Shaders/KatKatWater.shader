// 2026-12-05 blok indirme suyu (kullanıcı: "Suyun üst kısmı dalgalı olacak iç kısmı ise çok az tazyikli ve baloncuklu olacak duru bir su
// istiyorum"; "Taşlar 3d olduğu için suda ona göre olmalı"; "içerisinde şekil olmayacak. Su berrak olacak ve ufak ufak baloncuklar
// hareket edecek"; "su tankı tahtanın üst borusuna verecek suyu"). Tahta kamerasının dokusuna önceden çarpılmış alfa ile çizilir.
// uv (float4): x = yüzeyden derinlik (hücre) ya da akıntı enine konumu (0–1), y = akıntı boyu konumu, z = kip (0 gövde, 1 akıntı,
// 2 köpük, 3 boru, 4 su alanı: xy dokuda konum), w = yüzey dalga genliği (yalnız yüzey köşelerinde) ya da borudaki suyun erişimi. Renk: a = görünürlük.
Shader "KatKat/Water"
{
    Properties { _Cell ("Cell size", Float) = 1 _Fade ("Fade", Float) = 1 _Field ("Field", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Cell, _Fade;
            sampler2D _Field;
            float4 _Field_TexelSize;
            struct appdata { float4 vertex : POSITION; float4 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; float2 wp : TEXCOORD1; float4 color : COLOR; };

            float Wave(float x, float t)
            {
                return sin(x * 5.3 + t * 2.1) * 0.55 + sin(x * 9.7 - t * 3.3) * 0.3 + sin(x * 2.3 + t * 1.2) * 0.35;
            }

            v2f vert (appdata v)
            {
                v2f o;
                float4 p = v.vertex;
                float t = _Time.y;
                // Yüzey köşesi: dünya x'e bağlı dalga (yan yana hücrelerin yüzeyi kesintisiz).
                float3 wpos = mul(unity_ObjectToWorld, p).xyz;
                if (v.uv.z < 0.5) p.z += v.uv.w * Wave(wpos.x / _Cell, t);
                o.pos = UnityObjectToClipPos(p);
                o.uv = v.uv;
                o.wp = mul(unity_ObjectToWorld, p).xz / _Cell;
                o.color = v.color;
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            // Ufak yükselen baloncuklar: dünya ızgarasında sütun sütun, yavaşça sallanarak (üç boy).
            float Bubbles(float2 p, float t, out float spec)
            {
                spec = 0;
                float s = 0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float sz = k == 0 ? 0.2 : (k == 1 ? 0.14 : 0.095);
                    float2 q = p / sz + float2(k * 3.7, 0);
                    float col = floor(q.x);
                    float h = Hash(float2(col, 7.0 + k));
                    float y = q.y - t * (0.35 + 0.45 * h) / sz * 0.2 + h * 13.0;
                    float cell = floor(y);
                    float h2 = Hash(float2(col, cell + k * 31.0));
                    if (h2 > 0.022) continue;
                    float2 f = float2(frac(q.x), frac(y));
                    float2 c = float2(0.5 + 0.25 * sin(t * 2.3 + h2 * 40.0 + cell), 0.5);
                    float r = 0.2 + 0.12 * Hash(float2(cell, col + 3.0));
                    float d = length(f - c);
                    float ring = smoothstep(r + 0.06, r, d) * smoothstep(r - 0.14, r - 0.03, d);
                    float fill = smoothstep(r, r - 0.05, d) * 0.25;
                    float hl = smoothstep(r * 0.45, 0.0, length(f - c - float2(-r * 0.35, r * 0.35)));
                    s = max(s, ring * 0.8 + fill);
                    spec = max(spec, hl);
                }
                return s;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float mode = i.uv.z;
                float vis = i.color.a * _Fade;
                if (mode < 0.5)
                {
                    // Gövde: berrak, desensiz; derine indikçe çok hafif koyulaşan mavi, içinde ufak baloncuklar.
                    float depth = max(0.0, i.uv.x);
                    float k = saturate(depth / 5.0);
                    float3 col = lerp(float3(0.58, 0.92, 1.0), float3(0.34, 0.74, 1.0), k);
                    float a = lerp(0.66, 0.76, k);
                    float spec;
                    float b = Bubbles(i.wp, t, spec) * smoothstep(0.04, 0.3, depth);
                    col = lerp(col, float3(0.9, 0.98, 1.0), b * 0.8);
                    col += spec * b * 0.5;
                    a = max(a, b * 0.7);
                    // Yüzey: parlak ince çizgi ve altında yumuşak ışık bandı.
                    float edge = smoothstep(0.075, 0.0, depth);
                    float band = smoothstep(0.32, 0.0, depth) * 0.35;
                    col = lerp(col, float3(0.92, 0.99, 1.0), saturate(edge * 0.95 + band * 0.4));
                    a = max(a, edge * 0.92);
                    a *= vis;
                    return fixed4(col * a, a);
                }
                if (mode < 1.5)
                {
                    // Akıntı (şelale / tahliye): kenarları yumuşak, aşağı kayan çizgiler.
                    float u = i.uv.x, v = i.uv.y;
                    float side = smoothstep(0.0, 0.28, u) * smoothstep(1.0, 0.72, u);
                    // Boyuna ince çizgiler (yavaş kıvrılır) ve aşağı kayan yumuşak parlaklık dalgaları.
                    float streak = sin(u * 21.0 + sin(v * 1.3 - t * 1.1) * 0.9) * 0.5 + 0.5;
                    streak = pow(streak, 3.0);
                    float band = sin((v - t * 3.2) * 5.0 + u * 2.0) * 0.5 + 0.5;
                    float lines = streak * 0.45 + band * band * 0.25;
                    float3 col = lerp(float3(0.50, 0.86, 1.0), float3(0.94, 1.0, 1.0), saturate(lines + (1.0 - side) * 0.25));
                    float a = side * (0.62 + lines * 0.3) * vis;
                    return fixed4(col * a, a);
                }
                if (mode < 2.5)
                {
                    // Dalış: akıntı birikmiş suya hücum eder. Üstte düzensiz çalkantı, altında aşağı itilen, derine indikçe genişleyip
                    // sönen köpüklü kaynama (yumuşak gürültü; halka ya da daire yok).
                    float u = i.uv.x * 2.0 - 1.0, d = 1.0 - i.uv.y;
                    float spread = lerp(0.32, 0.95, sqrt(saturate(d)));
                    float side = smoothstep(spread, spread * 0.25, abs(u));
                    float2 q = i.wp;
                    float turb = VNoise(q * float2(6.0, 4.0) + float2(sin(t * 1.7) * 0.4, t * 5.5)) * 0.6
                               + VNoise(q * float2(13.0, 9.0) + float2(t * 1.1, t * 9.0)) * 0.4;
                    float fade = pow(saturate(1.0 - d), 1.4);
                    float plume = side * smoothstep(0.22, 0.7, turb + 0.35 * fade) * fade;
                    float churn = smoothstep(0.16, 0.0, abs(d - 0.07)) * smoothstep(1.0, 0.45, abs(u))
                                * (0.45 + 0.55 * VNoise(q * 16.0 + float2(t * 7.0, -t * 4.0)));
                    float fizz = step(0.86, VNoise(q * 26.0 + float2(0.0, t * 12.0))) * side * fade;
                    float a = saturate(plume * 1.05 + churn + fizz * 0.7) * vis;
                    float3 col = lerp(float3(0.72, 0.92, 1.0), float3(1.0, 1.0, 1.0), saturate(turb * 0.6 + churn));
                    return fixed4(col * a, a);
                }
                if (mode < 3.5)
                {
                    // Cam boru: enine yuvarlak gölge, üstte parlak çizgi, uçları yuvarlak; içinde ortadan iki yana akan su.
                    float u = i.uv.x, xs = i.uv.y, reach = i.uv.w;
                    float halfLen = i.color.g * 16.0;
                    float r = abs(u - 0.5) * 2.0;
                    float endD = halfLen - abs(xs);
                    float cap = endD < 0.16 ? length(float2((0.16 - endD) / 0.16, r)) : r;
                    float inside = smoothstep(1.0, 0.94, cap);
                    if (inside <= 0.0) return 0;
                    float rim = smoothstep(0.78, 0.96, cap);
                    // Boş cam: hafif mor-beyaz, kenarı koyu çizgi.
                    float3 col = lerp(float3(0.82, 0.86, 1.0), float3(0.22, 0.12, 0.38), rim);
                    float a = lerp(0.16, 0.85, rim);
                    // Su: erişim içinde, iç bölümde; dışa doğru kayan açık bantlar ve ufak baloncuklar.
                    float wet = smoothstep(reach, reach - 0.35, abs(xs)) * smoothstep(0.84, 0.72, cap);
                    float flow = sin((abs(xs) - t * 2.6) * 4.0 + u * 2.0) * 0.5 + 0.5;
                    float3 wc = lerp(float3(0.30, 0.72, 1.0), float3(0.70, 0.95, 1.0), flow * flow * 0.6 + (1.0 - u) * 0.3);
                    float spec;
                    float bb = Bubbles(float2(xs - sign(xs) * t * 1.2, u * 0.3), t, spec);
                    wc = lerp(wc, float3(0.92, 0.99, 1.0), bb * 0.7 * wet);
                    col = lerp(col, wc, wet);
                    a = lerp(a, 0.88, wet);
                    // Cam parlaması (üstte) ve altta ince ışık.
                    float hl = smoothstep(0.1, 0.0, abs(u - 0.24)) * 0.7 + smoothstep(0.06, 0.0, abs(u - 0.8)) * 0.25;
                    col = lerp(col, float3(1, 1, 1), hl * (1.0 - rim));
                    a = max(a, hl * 0.8 * (1.0 - rim));
                    a *= inside * vis;
                    return fixed4(col * a, a);
                }
                {
                    // Su alanı: ince ağ dokusu yumuşak süzülür, eşikten geçen yer sudur (hücre sınırı yok). Yüzey dünya x'ine bağlı hafif
                    // dalgalanır; yüzeyde ince parlak çizgi (üstü açık ve kuru ise), derine indikçe çok hafif koyulaşır; içinde ufak baloncuklar.
                    float2 uv = i.uv.xy;
                    float ty = _Field_TexelSize.y;
                    float wave = Wave(i.wp.x, t) * 0.03 * 4.0 * ty;
                    float2 q = uv - float2(0, wave);
                    float v = tex2D(_Field, q).r;
                    float m = smoothstep(0.3, 0.5, v);
                    if (m <= 0.001) return 0;
                    float4 up1 = tex2D(_Field, q + float2(0, ty * 0.45));
                    float4 up2 = tex2D(_Field, q + float2(0, ty * 1.2));
                    float dry1 = (1.0 - smoothstep(0.3, 0.5, up1.r)) * step(0.5, up1.g);
                    float dry2 = (1.0 - smoothstep(0.3, 0.5, up2.r)) * step(0.5, up2.g);
                    // Yüzeyden derinlik (hücre): yukarı doğru ilk kuru ve açık parçaya kadar (en çok 5 hücre). Taşın altındaki su yüzeysiz
                    // sayılır (ışık hüzmesi almaz).
                    float depth = 5.0, lit = 0.0, found = 0.0;
                    [unroll] for (int n = 1; n <= 14; n++)
                    {
                        float4 u = tex2D(_Field, q + float2(0, ty * 1.5 * n));
                        if (found < 0.5)
                        {
                            if (u.g < 0.5) found = 1.0;
                            else if (u.r < 0.4) { depth = n * 0.375; lit = 1.0; found = 1.0; }
                        }
                    }
                    float k = saturate(depth / 5.0);
                    // Referans: yüzeyde açık turkuaz, derinde koyu deniz mavisi; berrak (zemin çizgileri seçilir).
                    float3 col = lerp(float3(0.30, 0.90, 0.95), float3(0.05, 0.50, 0.76), sqrt(k));
                    float a = lerp(0.62, 0.84, k);
                    // Işık hüzmeleri: yüzeyden aşağı, hafif eğik, yavaşça salınan; derine indikçe söner.
                    float rx = i.wp.x * 1.15 + depth * 0.22;
                    float ray = pow(saturate(0.5 + 0.5 * sin(rx * 2.3 + sin(rx * 0.61 + t * 0.25) * 2.2)), 5.0);
                    ray *= 0.55 + 0.45 * sin(rx * 0.9 - t * 0.4);
                    ray *= lit * exp(-depth * 0.32) * smoothstep(0.0, 0.35, depth);
                    col += float3(0.45, 0.85, 1.0) * ray * 0.5;
                    a = max(a, a + ray * 0.12);
                    float spec;
                    float b = Bubbles(i.wp, t, spec) * (1.0 - dry2);
                    col = lerp(col, float3(0.9, 0.98, 1.0), b * 0.8);
                    col += spec * b * 0.5;
                    a = max(a, b * 0.7);
                    // Taş sınırı: açık/kapalı geçişinde (taşın yuvarlak kenarını saran) hafif, kıpırdayan köpük ışıltısı.
                    float og = tex2D(_Field, uv).g;
                    float shore = smoothstep(0.97, 0.55, og) * smoothstep(0.05, 0.3, og);
                    shore *= 0.65 + 0.35 * sin(i.wp.x * 9.0 + i.wp.y * 7.0 + t * 2.2);
                    col = lerp(col, float3(0.94, 1.0, 1.0), shore * 0.45);
                    a = max(a, shore * 0.5);
                    // Yüzey: parlak beyaz-turkuaz çizgi, altında ışıklı bant ve kıpır kıpır ışıltılar.
                    float glint = step(0.93, Hash(floor(i.wp * float2(9.0, 5.0)) + floor(t * 6.0))) * dry2;
                    col = lerp(col, float3(0.88, 1.0, 1.0), saturate(dry1 * 0.95 + dry2 * 0.35 + glint));
                    a = max(a, max(dry1 * 0.92, glint * 0.9));
                    a *= m * vis;
                    return fixed4(col * a, a);
                }
            }
            ENDCG
        }
    }
}
