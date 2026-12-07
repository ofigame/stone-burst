// 2026-12-07 doğal kesimli taşlar (kullanıcı: "Kare taşlar yerine doğal kesimli taşlar"; "akıllı ağda yaptığım zaman renksiz
// yapıyor. sen doğru şekilde renklendirebilecek misin"): dokusuz 3D model için saydam taş görünümü. Doku gerekmez.
// Sonra (kullanıcı: "daha saydam ve parlak olmalı sanki"): iki geçiş. 1) Taşın içi: arka yüzler parlak bal renginde, kendi
// damarlarıyla (ön yüzden farklı derinlikte, içine bakılıyormuş gibi). 2) Ön yüz: ortası yarı saydam (içerisi görünür), kenarlara
// doğru koyulaşıp örtüleşir (Fresnel), üstüne keskin parlamalar, pencere yansıması ve kenar ışığı tam güçte eklenir.
Shader "KatKat/Gem"
{
    Properties
    {
        _EdgeColor ("Kenar rengi", Color) = (0.46, 0.08, 0.0, 1)
        _MidColor ("Ara renk", Color) = (0.95, 0.45, 0.02, 1)
        _CoreColor ("Öz rengi", Color) = (1.0, 0.80, 0.16, 1)
        _GlowColor ("İç ışıma", Color) = (1.0, 0.92, 0.35, 1)
        _InnerColor ("İç (arka yüz) rengi", Color) = (1.0, 0.58, 0.03, 1)
        _VeinColor ("Damar rengi", Color) = (0.55, 0.18, 0.02, 1)
        _CoreBias ("Öz genişliği", Range(0.2, 3)) = 1.3
        _Clear ("Saydamlık (orta)", Range(0, 1)) = 0.5
        _Glow ("İç ışıma gücü", Range(0, 2)) = 1.2
        _Veins ("Damar gücü", Range(0, 1)) = 0.75
        _VeinScale ("Damar ölçeği", Float) = 1.6
        _Bubbles ("Kabarcık gücü", Range(0, 1)) = 0.8
        _BubbleScale ("Kabarcık ölçeği", Float) = 7
        _Depth ("Derinlik kayması", Range(0, 0.6)) = 0.22
        _Spec ("Parlama", Range(0, 4)) = 2.2
        _Gloss ("Parlama keskinliği", Range(8, 1024)) = 260
        _Sheen ("Ortam yansıması", Range(0, 1.5)) = 0.6
        _Window ("Pencere yansıması", Range(0, 2)) = 1.0
        _Rim ("Kenar ışığı", Range(0, 1.5)) = 0.3
        _LightDir ("Işık yönü (dünya)", Vector) = (-0.45, 0.75, -0.5, 0)
        _Seed ("Desen tohumu", Float) = 0
        // HD model (Tripo dokulu): renk dokusunun parlaklık dalgası taş renklerine katılır, normal harita yüzey ayrıntısı verir.
        _MainTex ("Renk dokusu (isteğe bağlı)", 2D) = "white" {}
        _TexMix ("Doku etkisi", Range(0, 1.5)) = 0
        _TexLum ("Doku ort. parlaklığı", Float) = 1
        [Normal] _BumpMap ("Normal harita (isteğe bağlı)", 2D) = "bump" {}
        _BumpScale ("Normal gücü", Range(0, 2)) = 0
        // Kristal yüzeyler: yüzey yönü küre üzerindeki sabit yönlerin en yakınına yuvarlanır (yumuşak modelde köşeli kristal ışığı).
        _Facets ("Kristal yüzey", Range(0, 1)) = 0
        _FacetCount ("Yüzey sayısı", Range(8, 64)) = 26
        // 2026-12-07 (kullanıcı: "taşın içine biraz daha koyu geçişler ... iç kısmı yer yer koyu olacak"): içte koyu bulutlar ve
        // kırık düzlemleri (yüzey parlak kalır; koyuluk yalnız taşın gövde rengine uygulanır, parlamalara değil).
        _InnerDark ("İç koyuluk", Range(0, 1)) = 0
        _InnerDarkColor ("İç koyu renk", Color) = (0.12, 0.0, 0.02, 1)
        _InnerDarkScale ("İç koyuluk ölçeği", Float) = 2.2
        // Dokunun rengi doğrudan (çok renkli taşlar: ametist, lapis, malahit); 0 iken yalnız parlaklık dalgası (yakut).
        _TexColor ("Doku rengi", Range(0, 1)) = 0
        _TexGain ("Doku parlaklığı", Range(0.3, 2)) = 1
        // Lapis: altın pirit benekleri ve beyaz kalsit damarları (dokuda zayıf kaldığı için kodla).
        _Flecks ("Altın benek", Range(0, 1)) = 0
        _FleckColor ("Benek rengi", Color) = (1.0, 0.78, 0.25, 1)
        _FleckScale ("Benek ölçeği", Float) = 6
        _WhiteVein ("Beyaz damar", Range(0, 1)) = 0
        _Bright ("Parlaklık", Range(0.5, 2)) = 1.18
        _Lift ("Koyuları açma", Range(0, 1)) = 0.4
        _Vivid ("Canlılık (doygunluk)", Range(0, 1)) = 0.3
    }
    CGINCLUDE
    #include "UnityCG.cginc"

    float4 _EdgeColor, _MidColor, _CoreColor, _GlowColor, _InnerColor, _VeinColor, _LightDir;
    sampler2D _MainTex, _BumpMap; float _TexColor, _TexGain, _Flecks, _FleckScale, _WhiteVein; float4 _FleckColor;
    float _TexMix, _TexLum, _BumpScale, _Facets, _FacetCount, _InnerDark, _InnerDarkScale; float4 _InnerDarkColor;
    float _CoreBias, _Clear, _Glow, _Veins, _VeinScale, _Bubbles, _BubbleScale, _Depth, _Spec, _Gloss, _Sheen, _Window, _Rim, _Seed;

    struct v2f
    {
        float4 pos : SV_POSITION;
        float3 wn : TEXCOORD0;
        float3 wp : TEXCOORD1;
        float3 op : TEXCOORD2;
        float3 ov : TEXCOORD3;
        float2 uv : TEXCOORD4;
        float3 wt : TEXCOORD5;
        float3 wb : TEXCOORD6;
    };

    v2f vert (appdata_tan v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.wn = UnityObjectToWorldNormal(v.normal);
        o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
        o.op = v.vertex.xyz;
        o.ov = normalize(ObjSpaceViewDir(v.vertex));
        o.uv = v.texcoord.xy;
        o.wt = UnityObjectToWorldDir(v.tangent.xyz);
        o.wb = cross(o.wn, o.wt) * v.tangent.w * unity_WorldTransformParams.w;
        return o;
    }

    float hash31 (float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
    float3 hash33 (float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxy + p.yxx) * p.zyx); }

    float vnoise (float3 p)
    {
        float3 i = floor(p), f = frac(p);
        f = f * f * (3 - 2 * f);
        float a = hash31(i), b = hash31(i + float3(1,0,0)), c = hash31(i + float3(0,1,0)), d = hash31(i + float3(1,1,0));
        float e = hash31(i + float3(0,0,1)), g = hash31(i + float3(1,0,1)), h = hash31(i + float3(0,1,1)), k = hash31(i + float3(1,1,1));
        return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
    }

    float fbm (float3 p) { return vnoise(p) * 0.55 + vnoise(p * 2.03 + 7.1) * 0.3 + vnoise(p * 4.1 + 3.3) * 0.15; }

    // En yakın hücre noktasına uzaklık (kabarcıklar seyrek: hücrelerin yalnız bir kısmında).
    float bubble (float3 p)
    {
        float3 i = floor(p), f = frac(p);
        float best = 9;
        for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
        {
            float3 c = float3(x, y, z);
            float3 r = hash33(i + c);
            if (r.z > 0.45) continue;
            float rad = lerp(0.07, 0.2, r.x);
            float d = length(c + r * 0.8 + 0.1 - f) / rad;
            best = min(best, d);
        }
        return best; // < 1: kabarcığın içi
    }

    // Normal harita: yüzey ayrıntısı (kırık yüzler, ince çatlaklar); _BumpScale 0 iken düz model normali.
    // fshade: kristal yüzeyin kendi koyuluğu (0 koyu – 1 parlak; yüzey yoksa 1).
    float3 SurfN (v2f i, out float fshade)
    {
        float3 n = normalize(i.wn);
        fshade = 1;
        if (_Facets > 0)
        {
            // Nesne uzayında Fibonacci küresi yönleri (taş döndükçe yüzeyler de döner); en yakın yön düz yüzün normali.
            float3 on = normalize(mul((float3x3)unity_WorldToObject, n));
            float best = -2; float3 bd = on; float bk = 0;
            int cnt = (int)_FacetCount;
            for (int k = 0; k < 64; k++)
            {
                if (k >= cnt) break;
                float y = 1 - (k + 0.5) / cnt * 2, r = sqrt(1 - y * y), ph = k * 2.39996 + _Seed * 0.0;
                float3 d = float3(cos(ph) * r, y, sin(ph) * r);
                float dd = dot(on, d);
                if (dd > best) { best = dd; bd = d; bk = k; }
            }
            float3 fw = normalize(mul(bd, (float3x3)unity_WorldToObject));
            n = normalize(lerp(n, fw, _Facets));
            fshade = hash31(float3(bk, _Seed * 0.13, 7.0));
        }
        if (_BumpScale <= 0) return n;
        float3 t = UnpackNormal(tex2D(_BumpMap, i.uv)); t.xy *= _BumpScale;
        return normalize(t.x * normalize(i.wt) + t.y * normalize(i.wb) + t.z * n);
    }

    // Doku dalgası: renk dokusunun parlaklığı ortalamaya göre (1 civarı); _TexMix 0 iken etkisiz.
    // Çok parlak noktalar (dokuya pişmiş beyaz yansımalar) bastırılır: parlamayı malzeme verir, çift parlama olmaz.
    float TexVar (v2f i) { float l = dot(tex2D(_MainTex, i.uv).rgb, float3(0.3, 0.59, 0.11)); float k = l / max(_TexLum, 0.01); k = k > 1.3 ? 1.3 + (k - 1.3) * 0.25 : k; return lerp(1, k, _TexMix); }

    // İç koyuluk: büyük koyu bulutlar ve ince koyu kırık düzlemleri (0: yok, 1: tam koyu renk).
    float DarkMask (float3 p)
    {
        float3 q = p * _InnerDarkScale;
        // Küçük, parça parça lekeler; kenarları yumuşak.
        float blob = smoothstep(0.46, 0.64, fbm(q * 2.1 + 4.2)) * smoothstep(0.35, 0.6, fbm(q * 0.7 + 1.7));
        float plane = 1 - saturate(abs(fbm(q * 1.3 + 17.0) - 0.5) * 10);
        plane *= smoothstep(0.4, 0.7, fbm(q * 0.6 + 23.0));
        return saturate(blob * 1.0 + plane * 0.5);
    }

    // Dokunun kendi rengi (pişmiş beyaz yansımalar bastırılır).
    float3 TexCol (v2f i)
    {
        float3 c = tex2D(_MainTex, i.uv).rgb * _TexGain;
        float l = max(c.r, max(c.g, c.b));
        return l > 0.9 ? c * (0.9 + (l - 0.9) * 0.3) / l : c;
    }

    // 2026-12-07 (kullanıcı: "taşlara parlaklık ve canlılık verelim"): koyu tonlar açılır (üs), genel parlaklık ve doygunluk artar.
    float _Bright, _Lift, _Vivid;
    float3 Vivid (float3 c)
    {
        c = pow(saturate(c), 1 / (1 + _Lift)) * _Bright;
        float l = dot(c, float3(0.3, 0.59, 0.11));
        return max(0, lerp(l, c, 1 + _Vivid));
    }

    // Lapis benekleri (0–1) ve beyaz damarlar (0–1).
    float Fleck (float3 p) { return smoothstep(0.66, 0.74, fbm(p * _FleckScale * 2.6 + 3.1)) * smoothstep(0.45, 0.65, fbm(p * _FleckScale * 0.7 + 8.0)); }
    float WhiteVein (float3 p) { float3 q = p * 1.7 + 31.0; q.y += fbm(q * 1.3) * 0.8; return (1 - saturate(abs(fbm(q) - 0.5) * 26)) * smoothstep(0.35, 0.6, fbm(q * 0.5 + 2.0)); }

    // Akış damarları: bir eksende gerilmiş gürültü (reçine akışı gibi uzun, ince, yer yer kopuk çizgiler).
    float Vein (float3 p)
    {
        float3 q = p * _VeinScale * float3(1.0, 2.6, 1.0);
        q.x += fbm(q * 0.7 + 2.0) * 1.4;
        float v = 1 - saturate(abs(fbm(q) - 0.5) * 11);
        return v * smoothstep(0.35, 0.7, fbm(q * 0.5 + 9.0));
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }

        // 1) Taşın içi: arka yüzler (ön yüzün ortası saydam olduğundan görünür).
        Pass
        {
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragInner
            fixed4 fragInner (v2f i) : SV_Target
            {
                float fsh; float3 N = -SurfN(i, fsh);
                float3 V = normalize(_WorldSpaceCameraPos - i.wp);
                float nv = saturate(dot(N, V));
                // İçeride ışık toplanır: kalın orta çok parlak sarı, iç kenarlar koyu turuncu (zıtlık kehribarın canlılığı).
                float3 col = lerp(_EdgeColor.rgb * 1.4, _MidColor.rgb, saturate(nv * 2));
                col = lerp(col, _CoreColor.rgb * 1.2, pow(nv, 1.6));
                float3 p = i.op + _Seed + 3.7;
                // Işık lekeleri (kostik): içte yer yer parlayan sarı alanlar.
                float caus = smoothstep(0.56, 0.78, fbm(p * _VeinScale * 1.4 + 2.0));
                col += _GlowColor.rgb * caus * 0.45 * (0.4 + 0.6 * nv);
                // Yer yer koyu iç bölgeler.
                col = lerp(col, _InnerDarkColor.rgb, DarkMask(p) * _InnerDark);
                // İnce koyu akış çizgileri.
                col = lerp(col, _VeinColor.rgb, Vein(p) * _Veins * 0.75);
                float b = bubble((i.op + _Seed * 0.37 + 1.3) * _BubbleScale * 0.8);
                col += _GlowColor.rgb * saturate(1 - abs(b - 0.85) * 6) * step(b, 1.2) * _Bubbles * 0.5;
                col *= TexVar(i);
                col = lerp(col, TexCol(i) * lerp(0.55, 0.95, nv), _TexColor);
                return fixed4(Vivid(col), 1);
            }
            ENDCG
        }

        // 2) Ön yüz: ortası yarı saydam, kenarı örtük; parlamalar tam güçte (önceden çarpılmış alfa).
        Pass
        {
            Cull Back
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag (v2f i) : SV_Target
            {
                float fsh; float3 N = SurfN(i, fsh);
                float3 V = normalize(_WorldSpaceCameraPos - i.wp);
                float3 L = normalize(_LightDir.xyz);
                float nv = saturate(dot(N, V));

                // Öz: bakışa dik yüzler parlak, kenarlar koyu.
                float core = pow(nv, _CoreBias);
                float3 col = core < 0.5 ? lerp(_EdgeColor.rgb, _MidColor.rgb, core * 2) : lerp(_MidColor.rgb, _CoreColor.rgb, core * 2 - 1);
                float back = saturate(dot(N, -L) * 0.6 + 0.4);
                col += _GlowColor.rgb * _Glow * back * back * core * 0.5;

                // Ön yüzdeki damar ve bulut (içtekinden daha sığ derinlikte).
                float3 p = i.op + _Seed - i.ov * _Depth;
                col = lerp(col, _VeinColor.rgb, Vein(p) * _Veins * (0.3 + 0.7 * core));
                float cloud = fbm(p * _VeinScale * 0.5 + 5.0);
                col *= lerp(0.9, 1.12, cloud);
                // Her kristal yüzü kendi tonunda: bazıları koyu (içi gölgede), bazıları parlak (referanstaki gibi).
                col = lerp(col, _InnerDarkColor.rgb, saturate(0.4 - fsh) * 1.1 * _InnerDark);
                // İçteki koyu bölgeler ön yüzden de (biraz daha derinden) görünür.
                col = lerp(col, _InnerDarkColor.rgb, DarkMask(i.op + _Seed + 3.7 - i.ov * _Depth * 1.5) * _InnerDark * 0.9);

                // Kabarcıklar: ince parlak halka, ortası hafif koyu.
                float b = bubble((i.op + _Seed * 0.37 - i.ov * _Depth * 1.6) * _BubbleScale);
                float ring = saturate(1 - abs(b - 0.85) * 6) * step(b, 1.2);
                col = lerp(col, col * 0.82, step(b, 0.8) * _Bubbles * 0.6);
                col += _GlowColor.rgb * ring * _Bubbles * 0.6;

                col *= TexVar(i);
                col = lerp(col, TexCol(i) * lerp(0.62, 1.05, core), _TexColor);
                float fl = _Flecks > 0 ? Fleck(i.op + _Seed) * _Flecks : 0;
                col = lerp(col, _FleckColor.rgb, fl);
                if (_WhiteVein > 0) col = lerp(col, float3(0.86, 0.9, 0.98), WhiteVein(i.op + _Seed) * _WhiteVein);
                float wrap = saturate(dot(N, L) * 0.5 + 0.5);
                col *= lerp(0.75, 1.1, wrap);

                // Saydamlık: ortada _Clear kadar içerisi görünür, kenara doğru yüzey örtük (cam kenarı gibi).
                col = Vivid(col);
                float fres = pow(1 - nv, 3);
                float alpha = lerp(1 - _Clear, 1, saturate(fres * 2.2));
                // Kenarda yüzey koyu ve doygun kalır (kalın cam kenarı): renk kenara doğru kenar rengine çekilir.
                col = lerp(col, _EdgeColor.rgb, saturate(fres * 1.8) * 0.85);

                // Parlamalar: keskin nokta, geniş yumuşak leke, stüdyo tavanı, pencere ve kenar ışığı (alfadan bağımsız, tam güç).
                float3 H = normalize(L + V);
                float nh = saturate(dot(N, H));
                float spec = pow(nh, _Gloss) * _Spec + pow(nh, _Gloss * 0.06) * _Spec * 0.12;
                float3 R = reflect(-V, N);
                float sky = smoothstep(0.35, 0.95, R.y) * (1 - nv * 0.5);
                // Kamera uzayında: tahta hangi açıdan görünürse görünsün yansıma taşın sol üstünde.
                float3 Rv = mul((float3x3)UNITY_MATRIX_V, R);
                float win = smoothstep(0.93, 0.965, dot(Rv, normalize(float3(-0.5, 0.55, 0.67))));
                                float3 shine = spec * (1 + fl * 2.5) + _FleckColor.rgb * fl * pow(nh, 12) * 1.2 + sky * _Sheen * 0.5 + win * _Window + fres * _Rim * lerp(_GlowColor.rgb, 1, 0.5);

                return fixed4(col * alpha + shine, alpha);
            }
            ENDCG
        }
    }
}
