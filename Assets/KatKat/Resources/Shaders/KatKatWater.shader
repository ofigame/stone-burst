// 2026-12-05 blok indirme suyu (kullanıcı: "Suyun üst kısmı dalgalı olacak iç kısmı ise çok az tazyikli ve baloncuklu olacak duru bir su
// istiyorum"; "Taşlar 3d olduğu için suda ona göre olmalı"; "içerisinde şekil olmayacak. Su berrak olacak ve ufak ufak baloncuklar
// hareket edecek"; "su tankı tahtanın üst borusuna verecek suyu"). Tahta kamerasının dokusuna önceden çarpılmış alfa ile çizilir.
// uv (float4): x = yüzeyden derinlik (hücre) ya da akıntı enine konumu (0–1), y = akıntı boyu konumu, z = kip (0 gövde, 1 akıntı,
// 2 köpük, 3 boru, 4 su alanı: xy dokuda konum), w = yüzey dalga genliği (yalnız yüzey köşelerinde) ya da borudaki suyun erişimi. Renk: a = görünürlük.
Shader "KatKat/Water"
{
    Properties { _Cell ("Cell size", Float) = 1 _Fade ("Fade", Float) = 1 _Field ("Field", 2D) = "black" {} _Kind ("Kind", Float) = 0 _Grains ("Grains", 2D) = "clear" {} _GrainGrid ("Grain grid", Float) = 4 _GrainOn ("Grains on", Float) = 0 _WaterTex ("Water surface", 2D) = "gray" {} _WaterTexOn ("Water tex on", Float) = 0 }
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
            #pragma target 3.5
            #include "UnityCG.cginc"
            float _Cell, _Fade, _Kind, _GrainGrid, _GrainOn, _WaterTexOn;
            sampler2D _Field, _Grains, _WaterTex;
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

            float VNoise(float2 p);
            // 2026-12-05 (kullanıcı: "akış daha yoğun ve gür olsun incecik akmasın … ince çizgi gibi değil doğal olsun"): akıntının enine
            // konumu (0 orta, 1 kenar); kenar aşağı kayan gürültüyle dalgalanır, gövde hafifçe sağa sola salınır.
            float StreamW(float u, float v, float t)
            {
                float sway = (VNoise(float2(v * 1.6 - t * 5.0, 2.7)) - 0.5) * 0.12;
                float puls = 1.0 + (VNoise(float2(v * 3.2 - t * 9.0, 8.3)) - 0.5) * 0.3 + (VNoise(float2(v * 7.0 - t * 14.0, 1.1)) - 0.5) * 0.12;
                return abs(u - 0.5 - sway) * 2.0 / puls;
            }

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

            // 2026-12-06 (kullanıcının ürettiği tane görselleri, Resources/DropHud/Flow): kum, çakıl ve lav ayrı tanelerden çizilir.
            // _Grains: g x g ızgarada şeffaf zeminli parçalar (kum 4x4, çakıl ve lav 3x3). Dünya ızgarasının her noktasında bir tane:
            // rastgele kayma, dönüş, boy ve parça; komşu 3x3 tane üst üste bindirilir.
            float4 GrainTex(float idx, float2 l, float2 gx, float2 gy)
            {
                float g = _GrainGrid;
                float cx = fmod(idx, g), cy = floor(idx / g);
                float2 uv = float2((cx + 0.5 + l.x * 0.94) / g, 1.0 - (cy + 0.5 - l.y * 0.94) / g);
                float4 c = tex2Dgrad(_Grains, uv, gx * 0.94 / g, gy * 0.94 / g);
                c.rgb *= c.a;
                return c;
            }

            // p: tane ızgarasında konum; whole > 0.5 ise tane, merkezindeki alan doluysa bütün olarak çizilir.
            float4 GrainLayer(float2 p, float2 fuv, float N, float scale, float whole)
            {
                float2 ip = floor(p);
                float2 dpx = ddx(p), dpy = ddy(p);
                float2 texel = _Field_TexelSize.xy * 4.0;
                float4 acc = 0;
                float n = _GrainGrid * _GrainGrid;
                [unroll] for (int j = -1; j <= 1; j++)
                    [unroll] for (int k = -1; k <= 1; k++)
                    {
                        float2 cc = ip + float2(k, j);
                        float h1 = Hash(cc), h2 = Hash(cc + 7.7), h3 = Hash(cc + 3.3), h4 = Hash(cc + 11.1);
                        float2 c = cc + 0.5 + (float2(h1, h2) - 0.5) * 0.7;
                        if (whole > 0.5)
                        {
                            float fc = tex2Dlod(_Field, float4(fuv + (c - p) / N * texel, 0, 0)).r;
                            if (fc < 0.42) continue;
                        }
                        float s = scale * (0.8 + 0.4 * h4);
                        float ang = h3 * 6.2832, cs = cos(ang), sn = sin(ang);
                        float2 d = (p - c) / s;
                        float2 l = float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs);
                        if (abs(l.x) > 0.5 || abs(l.y) > 0.5) continue;
                        float2 gx = float2(dpx.x * cs - dpx.y * sn, dpx.x * sn + dpx.y * cs) / s;
                        float2 gy = float2(dpy.x * cs - dpy.y * sn, dpy.x * sn + dpy.y * cs) / s;
                        float idx = floor(Hash(cc + 19.3) * n * 0.999);
                        float4 g4 = GrainTex(idx, l, gx, gy);
                        acc += g4 * (1.0 - acc.a);
                    }
                return acc;
            }

            // 2026-12-05 kum (kullanıcı: "su gibi çakıl, kum ve lav yapacağız"): opak, taneli altın sarısı; yüzeyde açık sırt, derine
            // indikçe koyulaşır; akıntı dökülen tanelerden oluşur.
            float3 SandCol(float2 wp, float depth)
            {
                // Tek ton (kullanıcı, işaretli görsel: "kumlar arası bir ton farkı ve çizgi var"): derinlik sütun sütun ölçüldüğünden
                // derinliğe göre koyulaşma komşu sütunlar arasında çizgi yapıyordu; kum her yerde aynı renkte, yalnız yüzey sırtı açık.
                float3 col = float3(0.92, 0.74, 0.45);
                // Yumuşak benekler (iki ölçek) ve seyrek parlak / koyu taneler; ince rüzgâr katmanları.
                float mott = VNoise(wp * 5.0) * 0.6 + VNoise(wp * 13.0 + 3.1) * 0.4;
                col *= 0.93 + 0.12 * mott;
                float2 gc = floor(wp * 34.0);
                float h = Hash(gc);
                float2 gf = frac(wp * 34.0) - 0.5;
                float dot1 = smoothstep(0.32, 0.12, length(gf));
                col = lerp(col, float3(1.0, 0.95, 0.82), step(0.955, h) * dot1 * 0.7);
                col = lerp(col, float3(0.55, 0.37, 0.18), step(h, 0.035) * dot1 * 0.45);
                col *= 0.97 + 0.03 * sin(wp.y * 9.0 + sin(wp.x * 1.7) * 1.6);
                return col;
            }

            fixed4 SandFrag(v2f i, float mode, float vis, float t)
            {
                if (mode > 4.5)
                {
                    // 2026-12-07 yığından yuvarlanan kum tanesi: küçük yuvarlak, sol üstten ışık.
                    float2 p = i.uv.xy * 2.0 - 1.0;
                    float r = length(p);
                    float a = smoothstep(1.0, 0.75, r) * vis;
                    if (a <= 0.001) return 0;
                    float lit = saturate(0.55 + dot(p, float2(-0.6, 0.6)) * 0.5);
                    float3 col = SandCol(float2(i.uv.w * 31.0, i.uv.w * 17.0), 0.3) * lerp(0.75, 1.15, lit);
                    return fixed4(col * a, a);
                }
                if (mode < 1.5)
                {
                    // Gür kum akıntısı: dolu, opak gövde; kenarda dağılan taneler; aşağı akan açık-koyu dokular.
                    float u = i.uv.x, v = i.uv.y;
                    float wd = StreamW(u, v, t);
                    float core = smoothstep(0.95, 0.7, wd);
                    float2 g = floor(float2(u * 26.0, (v - t * 6.0) * 22.0));
                    float grains = step(0.55, Hash(g)) * smoothstep(1.35, 0.85, wd);
                    float a = saturate(core + grains * 0.9) * vis;
                    float3 col = SandCol(float2(u * 3.0, v * 2.0 - t * 6.0), 0.6);
                    col *= 0.88 + 0.22 * VNoise(float2(u * 5.0, v * 2.5 - t * 7.0));
                    if (_GrainOn > 0.5)
                    {
                        // Akıntı da aynı tanelerden: aşağı kayarak düşer.
                        float4 gr = GrainLayer(float2(u * 4.0, (v - t * 6.0) * 10.0), float2(0, 0), 10.0, 1.8, 0.0);
                        col = gr.rgb + col * float3(0.86, 0.6, 0.27) * (1.0 - gr.a);
                    }
                    return fixed4(col * a, a);
                }
                if (mode < 3.5) return 0;
                float2 uv = i.uv.xy;
                float ty = _Field_TexelSize.y;
                float v = tex2D(_Field, uv).r;
                float m = smoothstep(0.3, 0.5, v);
                if (m <= 0.001) return 0;
                float depth = 4.0, found = 0.0;
                [unroll] for (int n = 1; n <= 12; n++)
                {
                    float4 q = tex2D(_Field, uv + float2(0, ty * 1.3 * n));
                    if (found < 0.5)
                    {
                        if (q.g < 0.5) found = 1.0;
                        else if (q.r < 0.4) { depth = n * 0.33; found = 1.0; }
                    }
                }
                float3 col = SandCol(i.wp, depth);
                if (_GrainOn > 0.5)
                {
                    // İnce kum taneleri (hücre başına ~10x10), altta koyu kum zemini (taneler arası boşluk).
                    float4 gr = GrainLayer(i.wp * 12.0, uv, 12.0, 2.1, 0.0);
                    col = gr.rgb + col * float3(0.86, 0.6, 0.27) * (1.0 - gr.a);
                }
                // Yüzey sırtı: açık ince kenar ve hemen altında yumuşak gölge yok, ışıklı bant.
                float4 up1 = tex2D(_Field, uv + float2(0, ty * 0.5));
                float dry1 = (1.0 - smoothstep(0.3, 0.5, up1.r)) * step(0.5, up1.g);
                col = lerp(col, float3(1.0, 0.92, 0.70), dry1 * 0.7);
                // Yamaç gölgesi: sağdaki/soldaki alanın yüksekliğine göre (sol üstten ışık).
                float l = tex2D(_Field, uv + float2(-_Field_TexelSize.x, ty)).r, r = tex2D(_Field, uv + float2(_Field_TexelSize.x, ty)).r;
                col *= 1.0 + (l - r) * 0.12;
                float og = tex2D(_Field, uv).g;
                float shore = smoothstep(0.97, 0.55, og) * smoothstep(0.05, 0.3, og);
                col *= 1.0 - shore * 0.25;
                float a = 0.97 * m * vis;
                return fixed4(col * a, a);
            }

            // 2026-12-05 çakıl (kullanıcı: "Uygun, çakıla geç"): dünya ızgarasında yuvarlak gri-kahve taşlar (Voronoi; hücre başına ~3).
            // Bir taş, merkezindeki alan doluysa bütün olarak görünür (yarım kesik taş yok); taş araları koyu, sol üstten ışık.
            float3 PebbleCol(float h)
            {
                if (h < 0.35) return lerp(float3(0.62, 0.60, 0.58), float3(0.74, 0.72, 0.69), h / 0.35);
                if (h < 0.7) return lerp(float3(0.70, 0.60, 0.48), float3(0.80, 0.70, 0.56), (h - 0.35) / 0.35);
                return lerp(float3(0.46, 0.41, 0.37), float3(0.56, 0.50, 0.44), (h - 0.7) / 0.3);
            }

            // Voronoi: en yakın taş merkezi (c1), kimliği (id), ikinci uzaklıkla fark (gap).
            void Voro(float2 p, out float2 c1, out float id, out float gap)
            {
                float2 ip = floor(p);
                float f1 = 9.0, f2 = 9.0;
                c1 = 0; id = 0;
                [unroll] for (int j = -1; j <= 1; j++)
                    [unroll] for (int k = -1; k <= 1; k++)
                    {
                        float2 cc = ip + float2(k, j);
                        float2 q = cc + 0.2 + 0.6 * float2(Hash(cc), Hash(cc + 7.7));
                        float d = length(q - p);
                        if (d < f1) { f2 = f1; f1 = d; c1 = q; id = Hash(cc + 3.3); }
                        else if (d < f2) f2 = d;
                    }
                gap = f2 - f1;
            }

            fixed4 GravelFrag(v2f i, float mode, float vis, float t)
            {
                const float N = 3.2; // hücre başına taş
                if (mode > 4.5 && _GrainOn > 0.5)
                {
                    float2 l = i.uv.xy - 0.5;
                    float idx = floor(i.uv.w * _GrainGrid * _GrainGrid * 0.999);
                    float4 g4 = GrainTex(idx, l * 0.8, ddx(l) * 0.8, ddy(l) * 0.8);
                    return g4 * vis;
                }
                if (mode > 4.5)
                {
                    // Düşen tane: yuvarlak kubbe, sol üstten ışık, koyu kenar ve parlak benek.
                    // Düzensiz, hafif köşeli taş (yığındaki çakıllarla aynı aile): yarıçap açıya göre dalgalanır.
                    float2 p = i.uv.xy * 2.0 - 1.0;
                    float th = atan2(p.y, p.x), sd = i.uv.w * 40.0;
                    float r = length(p) * (1.0 + 0.13 * sin(th * 3.0 + sd) + 0.07 * sin(th * 5.0 + sd * 1.7) + 0.04 * sin(th * 7.0 + sd * 0.3)) * 1.08;
                    float a = smoothstep(1.0, 0.86, r) * vis;
                    if (a <= 0.001) return 0;
                    float hgt = sqrt(saturate(1.0 - r * r));
                    float lit = saturate(0.5 + dot(p, float2(-0.6, 0.6)) * 0.6 + hgt * 0.35);
                    float3 col = PebbleCol(i.uv.w) * lerp(0.6, 1.2, lit);
                    col = lerp(col, float3(1, 1, 1), saturate(1.0 - length(p - float2(-0.35, 0.35)) / 0.3) * 0.5);
                    col = lerp(col, float3(0.15, 0.12, 0.1), smoothstep(0.7, 1.0, r) * 0.7);
                    return fixed4(col * a, a);
                }
                if (mode < 1.5)
                {
                    // Akıntı: düşen ayrı taşlar.
                    float u = i.uv.x, v = i.uv.y;
                    float side = smoothstep(0.0, 0.2, u) * smoothstep(1.0, 0.8, u);
                    float2 p = float2(u * 2.2, v * 2.6 - t * 5.0);
                    float2 c1; float id, gap;
                    Voro(p, c1, id, gap);
                    float keep = step(0.35, id);
                    float inside = smoothstep(0.06, 0.14, gap) * keep * side;
                    float2 off = p - c1;
                    float3 col = PebbleCol(id) * lerp(0.78, 1.12, saturate(0.5 + (-off.x - off.y) * 0.9));
                    float a = inside * vis;
                    return fixed4(col * a, a);
                }
                if (mode < 3.5) return 0;
                if (_GrainOn > 0.5)
                {
                    // Çakıl taneleri (hücre başına ~5); taneler arası koyu gölge, alan doluysa opak.
                    float hereG = tex2D(_Field, i.uv.xy).r;
                    float4 gr = GrainLayer(i.wp * 5.0, i.uv.xy, 5.0, 1.5, 1.0); // 2026-12-07 (kullanıcı: "çakıl taneleri çok büyük"): hücre başına ~5 tane
                    float base = smoothstep(0.35, 0.55, hereG);
                    float at = max(gr.a, base * 0.94);
                    float3 gcol = gr.rgb + float3(0.13, 0.11, 0.10) * (at - gr.a);
                    return fixed4(gcol * vis, at * vis);
                }
                float2 q = i.wp * N;
                float2 c1; float id, gap;
                Voro(q, c1, id, gap);
                float2 texel = _Field_TexelSize.xy * 4.0; // bir hücrenin uv boyu
                float2 cuv = i.uv.xy + (c1 - q) / N * texel;
                float fc = tex2D(_Field, cuv).r;
                float here = tex2D(_Field, i.uv.xy).r;
                float show = smoothstep(0.35, 0.55, fc) * step(0.05, here + fc);
                if (show <= 0.001) return 0;
                // Yuvarlak çakıl (kaldırım taşı gibi yassı değil): kenara uzaklıkla kubbe yüksekliği, sol üstten ışık, parlak benek.
                float2 off = q - c1;
                float hgt = sqrt(saturate((gap - 0.2) / 0.4));
                float2 dir = off / max(1e-3, length(off));
                float lit = saturate(0.55 + dot(dir, float2(-0.7, 0.7)) * (1.0 - hgt) * 0.9);
                float3 col = PebbleCol(id) * (0.55 + 0.45 * hgt) * lerp(0.75, 1.2, lit);
                float hl = saturate(1.0 - length(off - float2(-0.12, 0.12)) / 0.12) * hgt;
                col = lerp(col, float3(1, 1, 1), hl * 0.45);
                // Taş arası: geniş ve yuvarlak köşeli; arada gölgede kalan küçük taşlar (alan dolu ise opak, boşluk görünmez).
                float inside = smoothstep(0.18, 0.28, gap);
                float2 c2; float id2, gap2;
                Voro(q * 2.3 + 5.1, c2, id2, gap2);
                float3 dark = lerp(float3(0.12, 0.10, 0.08), PebbleCol(id2) * 0.42, smoothstep(0.06, 0.16, gap2));
                col = lerp(dark, col, inside);
                float a = show * lerp(0.92 * smoothstep(0.35, 0.55, here), 1.0, inside) * vis;
                return fixed4(col * a, a);
            }

            // 2026-12-05 lav (kullanıcı: "Uygun, lava geç"): akkor sarı-turuncu damarlar, aralarda yavaş kayan koyu kızıl kabuk; yüzeyi
            // parlak. Durgun kaldıkça (doku a: 1 → 0) kabuk kalınlaşıp kararır; soğuyan hücre (doku b) kara taş: koyu bazalt, sönük kızıl
            // çatlaklar.
            float3 LavaCol(float heat)
            {
                // 2026-12-05 (kullanıcı: "pek lava benzemiyor daha kızıl ve yoğun olsun"): koyu kan kızılı kabuk, yoğun kızıl gövde, yalnız
                // ince damarlarda turuncu-sarı akkor.
                if (heat < 0.4) return lerp(float3(0.30, 0.02, 0.01), float3(0.78, 0.06, 0.01), heat / 0.4);
                if (heat < 0.75) return lerp(float3(0.78, 0.06, 0.01), float3(1.0, 0.28, 0.02), (heat - 0.4) / 0.35);
                return lerp(float3(1.0, 0.28, 0.02), float3(1.0, 0.72, 0.22), saturate((heat - 0.75) / 0.25));
            }

            float LavaHeat(float2 p, float t)
            {
                float n = VNoise(p * 3.0 + float2(t * 0.05, t * 0.11)) * 0.62 + VNoise(p * 7.0 + float2(-t * 0.08, t * 0.2) + 3.7) * 0.38;
                float vein = 1.0 - saturate(abs(n - 0.5) / 0.05);
                return saturate(0.56 + vein * 0.45 + (n - 0.5) * 0.4);
            }

            fixed4 LavaFrag(v2f i, float mode, float vis, float t)
            {
                if (mode > 4.5)
                {
                    // 2026-12-07 yığından yana akan lav damlası: kızgın çekirdek, koyulaşan kabuk.
                    float2 p = i.uv.xy * 2.0 - 1.0;
                    float r = length(p) * (1.0 + 0.08 * sin(atan2(p.y, p.x) * 3.0 + i.uv.w * 30.0));
                    float a = smoothstep(1.0, 0.7, r) * vis;
                    if (a <= 0.001) return 0;
                    float3 col = LavaCol(saturate(1.0 - r * 0.8 + 0.15 * sin(t * 6.0 + i.uv.w * 20.0)));
                    return fixed4(col * a, a);
                }
                if (mode < 1.5)
                {
                    float u = i.uv.x, v = i.uv.y;
                    float wd = StreamW(u, v, t * 0.6);
                    float side = smoothstep(1.0, 0.8, wd);
                    float heat = LavaHeat(float2(u * 1.2, v * 1.4 - t * 2.2), t) * 0.8 + 0.25 * (1.0 - wd);
                    float3 col = LavaCol(heat);
                    float a = side * vis;
                    return fixed4(col * a, a);
                }
                if (mode < 3.5) return 0;
                float2 uv = i.uv.xy;
                float ty = _Field_TexelSize.y;
                float4 fld = tex2D(_Field, uv);
                float rock = smoothstep(0.35, 0.65, fld.b);
                float m = smoothstep(0.3, 0.5, fld.r);
                if (m <= 0.001 && rock <= 0.001) return 0;
                float cool = 1.0 - fld.a;
                float heat = LavaHeat(i.wp, t) * (1.0 - cool * 0.45);
                float4 up1 = tex2D(_Field, uv + float2(0, ty * 0.5));
                float dry1 = (1.0 - smoothstep(0.3, 0.5, up1.r)) * step(0.5, up1.g);
                heat = saturate(heat + dry1 * 0.35 * (1.0 - cool));
                float3 col = LavaCol(heat);
                if (_GrainOn > 0.5)
                {
                    // Lav damlaları yavaşça akan akkor zeminin üstünde (hücre başına ~1,8), damarları nabız gibi parlar.
                    float2 drift = float2(sin(t * 0.35) * 0.15, -t * 0.12);
                    float4 gr = GrainLayer(i.wp * 1.8 + drift, uv, 1.8, 1.6, 0.0);
                    gr.rgb *= 0.9 + 0.2 * sin(t * 2.0 + i.wp.x * 1.3);
                    col = gr.rgb * 0.9 + col * (1.0 - gr.a * 0.9);
                }
                float a = m;
                // Kara taş: koyu bazalt yüzeyi, sönük kızıl çatlaklar.
                float bn = VNoise(i.wp * 6.0) * 0.6 + VNoise(i.wp * 15.0 + 2.0) * 0.4;
                float crack = 1.0 - saturate(abs(VNoise(i.wp * 3.2 + 9.0) - 0.5) / 0.04);
                float3 basalt = lerp(float3(0.06, 0.05, 0.05), float3(0.17, 0.15, 0.15), bn);
                basalt = lerp(basalt, float3(0.75, 0.12, 0.03), crack * (0.35 + 0.15 * sin(t * 2.0 + bn * 6.0)));
                col = lerp(col, basalt, rock);
                a = max(a, rock);
                a *= vis;
                return fixed4(col * a, a);
            }

            // 2026-12-05 kar (kullanıcı: "ağız kar püskürtecek … taşların üzerine düşecek kar. Alttan yukarı doğru dolacak. belli süre
            // geçince kar buz olmaya başlayacak"): yumuşak, kabarık beyaz kar; mavi gölgeli yamaç, kıpır kıpır ışıltı. Yaşlandıkça (doku a:
            // 1 → 0) sıkışıp buz mavisine döner, ince çatlaklar belirir; buza dönen hücre (doku b) saydam buz bloğu: açık camgöbeği gövde,
            // çapraz parıltılar, kırağı kenar, iç çatlaklar.
            float3 SnowCol(float2 wp, float t)
            {
                float n = VNoise(wp * 4.0) * 0.55 + VNoise(wp * 11.0 + 4.2) * 0.3 + VNoise(wp * 26.0 + 1.3) * 0.15;
                float3 col = lerp(float3(0.80, 0.87, 0.98), float3(1.0, 1.0, 1.0), smoothstep(0.25, 0.75, n));
                float2 gc = floor(wp * 30.0);
                float h = Hash(gc);
                float tw = 0.5 + 0.5 * sin(t * 4.0 + h * 40.0);
                float2 gf = frac(wp * 30.0) - 0.5;
                float sp = smoothstep(0.22, 0.0, length(gf)) * step(0.965, h) * tw;
                col += sp * 0.6;
                return col;
            }

            float3 IceCol(float2 wp, float t, out float a)
            {
                float n = VNoise(wp * 2.2) * 0.6 + VNoise(wp * 7.0 + 3.0) * 0.4;
                float3 col = lerp(float3(0.42, 0.72, 0.92), float3(0.70, 0.90, 1.0), n);
                // Yumuşak, dağınık parlaklık lekeleri (kullanıcı: "buzlar arasında kesintisiz olan çapraz beyaz çizgi olmasın").
                float band = smoothstep(0.62, 0.9, VNoise(wp * 1.6 + 9.0));
                col += band * 0.18;
                // İç çatlaklar.
                float cr = 1.0 - saturate(abs(VNoise(wp * 3.1 + 7.0) - 0.5) / 0.03);
                col = lerp(col, float3(0.95, 1.0, 1.0), cr * 0.55);
                a = 0.86 + band * 0.1;
                return col;
            }

            fixed4 SnowFrag(v2f i, float mode, float vis, float t)
            {
                if (mode > 6.5)
                {
                    // 2026-12-05 (kullanıcı: "altta beyaz boyadığım gibi yağacak kar"; "kapattığı kadarıyla buz olur"): tahtanın dibinden
                    // yükselen kar örtüsü. uv.y yüzeye göre hücre (+ yukarı), uv.w buz çizgisine göre hücre; color.r sıradaki katmanın
                    // donmaya yakınlığı, color.g yerel kar yüksekliği. Yüzey yumuşak dalgalı, kabarık parlak kenarlı; altında taneli beyaz
                    // kar (taşlar hafifçe seçilir); buz çizgisinin altı saydam buz mavisi (çatlaklı, parıltılı, kırağı sınırlı).
                    float2 w = i.wp;
                    float hgt = i.color.g;
                    if (hgt <= 0.004) return 0;
                    float nx = VNoise(float2(w.x * 5.0, 2.3)) * 0.6 + VNoise(float2(w.x * 13.0 + t * 0.15, 6.1)) * 0.4;
                    float surf = (nx - 0.5) * 0.12 * saturate(hgt * 3.0);
                    float y = i.uv.y - surf;
                    float a = smoothstep(0.015, -0.015, y) * smoothstep(-hgt - 0.02, -hgt + 0.03, i.uv.y);
                    if (a <= 0.001) return 0;
                    float d = -y; // yüzeyden derinlik (hücre)
                    float3 col = SnowCol(w, t);
                    // İnce tabakalar (yağış katları) ve derinlikle hafif mavi gölge.
                    float strata = VNoise(float2(w.x * 1.5, (w.y + surf) * 9.0)) ;
                    col *= 0.93 + 0.07 * strata;
                    col = lerp(col, col * float3(0.82, 0.89, 1.0), saturate(d / 2.5) * 0.6);
                    // Kabarık yüzey kenarı: parlak beyaz sırt, hemen altında yumuşak gölge.
                    col = lerp(col, float3(1, 1, 1), smoothstep(0.07, 0.0, d) * 0.85);
                    col *= 1.0 - smoothstep(0.06, 0.13, d) * smoothstep(0.3, 0.13, d) * 0.1;
                    float alpha = lerp(0.99, 0.9, smoothstep(0.08, 0.6, d));
                    // Donmaya yaklaşan kar (buz çizgisinin hemen üstü) buz mavisine döner ve nabız gibi parlar.
                    float iy = i.uv.w;
                    float warm = i.color.r;
                    float ia;
                    float3 ice = IceCol(w * 1.3, t, ia);
                    float nearIce = smoothstep(0.35, 0.0, iy) * smoothstep(0.25, 1.0, warm);
                    col = lerp(col, ice, nearIce * 0.65);
                    col += nearIce * smoothstep(0.8, 1.0, warm) * (0.5 + 0.5 * sin(t * 9.0)) * float3(0.06, 0.1, 0.16);
                    // Buz: saydam camgöbeği, çatlaklar, üst sınırda kırağı.
                    float iceK = smoothstep(0.02, -0.02, iy + (nx - 0.5) * 0.05);
                    float3 ib = ice;
                    float cr = 1.0 - saturate(abs(VNoise(w * 3.3 + 5.0) - 0.5) / 0.03);
                    ib = lerp(ib, float3(0.96, 1.0, 1.0), cr * 0.5);
                    ib = lerp(ib, float3(0.95, 0.99, 1.0), smoothstep(0.08, 0.0, -iy) * 0.7);
                    col = lerp(col, ib, iceK);
                    alpha = lerp(alpha, 0.72 + cr * 0.15, iceK);
                    a *= alpha * vis;
                    return fixed4(col * a, a);
                }
                if (mode > 5.5)
                {
                    // 2026-12-05 (kullanıcı: "kar … direkt taşların üst yüzeyine yağacak"; "kar en alta yağacak"): taşın üst kenarına
                    // yığılan kar. uv.x -1…1 taş genişliği, uv.y taşın üst kenarından hücre birimi (+ yukarı, - taşın yüzüne doğru).
                    // color.r kar miktarı: kenarın üstünde yuvarlak tümsek büyür, taşın yüzünden aşağı dalgalı bir örtü iner. color.g
                    // yaşlanma: buz mavisine döner, çatlak, donmaya yakın nabız.
                    float amt = i.color.r, age = i.color.g;
                    float x = i.uv.x, y = i.uv.y;
                    float2 w = i.wp;
                    float nx = VNoise(float2(w.x * 6.0, 1.7)) * 0.6 + VNoise(float2(w.x * 15.0, 4.3)) * 0.4;
                    // Yanlarda yuvarlanan tümsek ve yüze inen örtü.
                    float side = saturate(1.0 - pow(abs(x), 5.0));
                    float mound = amt * (0.09 + 0.12 * side) * (0.8 + 0.4 * nx) * smoothstep(1.02, 0.85, abs(x));
                    float drape = amt * (0.12 + 0.3 * amt) * (0.75 + 0.5 * nx) * smoothstep(1.0, 0.8, abs(x));
                    float top = mound, bot = -drape;
                    float a = smoothstep(top + 0.012, top - 0.012, y) * smoothstep(bot - 0.02, bot + 0.02, y) * smoothstep(1.04, 0.96, abs(x));
                    if (a <= 0.001 || amt <= 0.003) return 0;
                    // Işık: tümsek tepesi parlak beyaz, örtünün alt kenarı mavi gölge, ortası taneli beyaz.
                    float k = saturate((y - bot) / max(0.02, top - bot)); // 0 alt kenar … 1 tepe
                    float3 col = SnowCol(w, t);
                    col = lerp(col * float3(0.78, 0.86, 0.98), col, smoothstep(0.0, 0.35, k));
                    col = lerp(col, float3(1, 1, 1), smoothstep(0.75, 1.0, k) * 0.6);
                    col *= 0.92 + 0.1 * (1.0 - abs(x));
                    float ia;
                    float3 ice = IceCol(w, t, ia);
                    float aged = smoothstep(0.3, 1.0, age);
                    col = lerp(col, ice, aged * 0.7);
                    float cr = 1.0 - saturate(abs(VNoise(w * 5.0 + 2.0) - 0.5) / 0.035);
                    col = lerp(col, float3(0.3, 0.55, 0.85), cr * smoothstep(0.6, 1.0, age) * 0.45);
                    col += smoothstep(0.85, 1.0, age) * (0.5 + 0.5 * sin(t * 9.0)) * float3(0.08, 0.12, 0.18);
                    a *= 0.98 * vis;
                    return fixed4(col * a, a);
                }
                if (mode > 4.5)
                {
                    // Kar tanesi: yumuşak yuvarlak, parlak çekirdek, hafif altı kollu ışıltı.
                    float2 p = i.uv.xy * 2.0 - 1.0;
                    float r = length(p);
                    float th = atan2(p.y, p.x) + i.uv.w * 6.0 + t * (i.uv.w - 0.5) * 2.0;
                    float star = pow(abs(cos(th * 3.0)), 12.0) * smoothstep(1.0, 0.3, r) * 0.5;
                    float a = saturate(smoothstep(0.85, 0.2, r) + star) * vis;
                    float3 col = lerp(float3(0.86, 0.93, 1.0), float3(1, 1, 1), smoothstep(0.6, 0.0, r));
                    return fixed4(col * a, a);
                }
                if (mode < 3.5) return 0;
                float2 uv = i.uv.xy;
                float ty = _Field_TexelSize.y;
                float4 fld = tex2D(_Field, uv);
                float rock = smoothstep(0.35, 0.65, fld.b);
                float m = smoothstep(0.3, 0.5, fld.r);
                if (m <= 0.001 && rock <= 0.001) return 0;
                float age = 1.0 - fld.a;
                float3 col = SnowCol(i.wp, t);
                // Yüzey sırtı: parlak beyaz kenar; yamaç gölgesi (sol üstten ışık, sağ yamaç mavimsi).
                float4 up1 = tex2D(_Field, uv + float2(0, ty * 0.5));
                float dry1 = (1.0 - smoothstep(0.3, 0.5, up1.r)) * step(0.5, up1.g);
                float l = tex2D(_Field, uv + float2(-_Field_TexelSize.x, ty)).r, r = tex2D(_Field, uv + float2(_Field_TexelSize.x, ty)).r;
                col *= 1.0 + (l - r) * 0.1;
                col = lerp(col, float3(0.72, 0.82, 0.97), saturate((r - l) * 0.6));
                col = lerp(col, float3(1, 1, 1), dry1 * 0.8);
                // Yaşlanma: sıkışıp buz mavisine döner, çatlaklar belirir, sonunda nabız gibi parlar (donmak üzere).
                float aged = smoothstep(0.35, 1.0, age);
                float ia;
                float3 ice = IceCol(i.wp, t, ia);
                col = lerp(col, ice, aged * 0.75);
                float cr = 1.0 - saturate(abs(VNoise(i.wp * 4.0 + 2.0) - 0.5) / 0.035);
                col = lerp(col, float3(0.3, 0.55, 0.85), cr * smoothstep(0.6, 1.0, age) * 0.5);
                col += smoothstep(0.85, 1.0, age) * (0.5 + 0.5 * sin(t * 9.0)) * float3(0.1, 0.15, 0.2);
                float a = m * lerp(0.98, 0.9, aged);
                // Buz bloğu.
                float3 ib = IceCol(i.wp + 1.7, t, ia);
                float og = fld.g;
                float frost = smoothstep(0.97, 0.6, og) * 0.6;
                ib = lerp(ib, float3(0.95, 0.99, 1.0), frost);
                col = lerp(col, ib, rock);
                a = lerp(a, ia, rock);
                a = max(a * m, rock * ia);
                a *= vis;
                return fixed4(col * a, a);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float mode = i.uv.z;
                float vis = i.color.a * _Fade;
                if (_Kind > 3.5) return SnowFrag(i, mode, vis, t);
                if (_Kind > 2.5) return LavaFrag(i, mode, vis, t);
                if (_Kind > 1.5) return GravelFrag(i, mode, vis, t);
                if (_Kind > 0.5) return SandFrag(i, mode, vis, t);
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
                    // Gür akıntı: dolu gövde, dalgalı kenar, aşağı akan köpüklü dokular (ince çizgi yok).
                    float u = i.uv.x, v = i.uv.y;
                    float wd = StreamW(u, v, t);
                    float side = smoothstep(1.0, 0.8, wd);
                    float n1 = VNoise(float2(u * 6.0, v * 2.2 - t * 7.5));
                    float n2 = VNoise(float2(u * 13.0 + 4.0, v * 4.5 - t * 11.0));
                    float foam = smoothstep(0.55, 0.9, n1 * 0.6 + n2 * 0.4);
                    float rim = smoothstep(0.55, 0.95, wd) * side;
                    float3 col = lerp(float3(0.38, 0.80, 1.0), float3(0.70, 0.93, 1.0), n1);
                    col = lerp(col, float3(0.96, 1.0, 1.0), saturate(foam * 0.8 + rim * 0.6));
                    float a = side * (0.82 + foam * 0.15) * vis;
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
                    if (_WaterTexOn > 0.5)
                    {
                        // 2026-12-06 kullanıcının su yüzeyi görseli: iki katman yavaşça kayar (dalgalanan ışık desenleri), derinlik koyulaşması korunur.
                        float3 w1 = tex2D(_WaterTex, i.wp * 0.42 + float2(t * 0.025, t * 0.018)).rgb;
                        float3 w2 = tex2D(_WaterTex, i.wp * 0.31 + float2(-t * 0.018, t * 0.03) + 0.37).rgb;
                        float3 wt = (w1 + w2) * 0.5;
                        col = lerp(col, wt * lerp(1.0, 0.62, sqrt(k)), 0.7);
                        a = lerp(a, 0.86, 0.5);
                    }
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
