// 2026-12-04 gerçek 3D tahta (yalnız test). Kullanıcı: "tepsinin çevresindeki üst kısımlara ışık verelim. tepsinin içine gölge ve
// ışık ver ama düzlüğünü bozma iç düzlüğünü". Standard ışık + gerçek gölge (fullforwardshadows) üstüne yalnız renk: geometri değişmez.
//  - Kenar üstü: yüksekliği iç zeminden belirgin yukarıda ve yüzü yukarı bakan yüzeyler açılır, parlaklığı artar (ışık çizgisi).
//  - İç zemin: iç duvar diplerinde yumuşak koyuluk (ortam kapanması gibi), sol-arka açık / sağ-ön koyu hafif ışık geçişi.
// Ölçüler nesne uzayında (TrayView3D.Fit bükülmüş ağın yerel koordinatı): _Inner = (minX, minZ, maxX, maxZ), _FloorY, _TopY.
Shader "KatKat/Board3DTray"
{
    Properties
    {
        _Color ("Renk", Color) = (0.03, 0.31, 0.34, 1)
        _Glossiness ("Pürüzsüzlük", Range(0, 1)) = 0.45
        _Metallic ("Metalik", Range(0, 1)) = 0.05
        _Inner ("İç sınır (minX, minZ, maxX, maxZ)", Vector) = (-1, -1, 1, 1)
        _FloorY ("Zemin Y", Float) = 0
        _TopY ("Kenar üstü Y", Float) = 0.3
        _RimLight ("Kenar ışığı", Range(0, 1)) = 0.55
        _RimGloss ("Kenar parlaklığı", Range(0, 1)) = 0.85
        _EdgeShade ("Duvar dibi koyuluğu", Range(0, 1)) = 0.42
        _EdgeWidth ("Duvar dibi genişliği", Float) = 0.9
        _FloorLight ("Zemin ışık geçişi", Range(0, 0.5)) = 0.2
        _ShadowAmount ("Gerçek gölge payı", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Tray fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "UnityPBSLighting.cginc"

        fixed4 _Color;
        half _Glossiness, _Metallic, _RimLight, _RimGloss, _EdgeShade, _FloorLight, _ShadowAmount;
        float4 _Inner;
        float _FloorY, _TopY, _EdgeWidth;

        struct Input { float3 lp; float3 ln; };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.lp = v.vertex.xyz;
            o.ln = v.normal;
        }

        // Ortam yansıması kapalı (eski Standard malzemedeki _GLOSSYREFLECTIONS_OFF): güçlü yansıma taşları bastırmasın.
        inline half4 LightingTray (SurfaceOutputStandard s, float3 viewDir, UnityGI gi)
        {
            gi.indirect.specular = 0;
            return LightingStandard(s, viewDir, gi);
        }

        // 2026-12-04 (kullanıcı: "Bu yansıma kalsın gerçek gölgede az olarak düşsün tahtaya"): taşların gerçek gölgesi tepside yalnız
        // _ShadowAmount kadar (taşlar birbirine tam gölge almaya devam eder; ışığın gölge gücü ortak).
        inline void LightingTray_GI (SurfaceOutputStandard s, UnityGIInput data, inout UnityGI gi)
        {
            data.atten = lerp(1.0, data.atten, _ShadowAmount);
            LightingStandard_GI(s, data, gi);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = IN.lp;
            float3 n = normalize(IN.ln);
            float h = max(1e-4, _TopY - _FloorY);
            // Kenar üstü: üst %35'lik yükseklikte, yüzü yukarı bakan.
            float rim = smoothstep(_FloorY + h * 0.55, _FloorY + h * 0.9, p.y) * smoothstep(0.55, 0.9, n.y);
            // İç zemin: zemin yüksekliğinde ve iç sınırın içinde.
            float floorMask = 1.0 - smoothstep(_FloorY + h * 0.02, _FloorY + h * 0.12, p.y);
            float dx = min(p.x - _Inner.x, _Inner.z - p.x), dz = min(p.z - _Inner.y, _Inner.w - p.z);
            float d = max(0.0, min(dx, dz));
            float wallBase = 1.0 - smoothstep(0.0, h * 0.72, p.y - _FloorY);
            float2 uv = saturate(float2((p.x - _Inner.x) / max(1e-4, _Inner.z - _Inner.x), (p.z - _Inner.y) / max(1e-4, _Inner.w - _Inner.y)));
            // Sol-arka (x küçük, z büyük) açık, sağ-ön koyu.
            float grad = 1.0 + _FloorLight * ((uv.y - uv.x));
            float contact = wallBase * (1.0 - smoothstep(0.0, _EdgeWidth, d));
            o.Albedo = _Color.rgb * (1.0 - _EdgeShade * contact) * lerp(1.0, grad, floorMask);
            o.Emission = lerp(_Color.rgb, float3(0.75, 1.0, 1.0), 0.45) * _RimLight * rim; // açık turkuaz ışık çizgisi
            o.Smoothness = lerp(lerp(_Glossiness, 0.05, floorMask), _RimGloss, rim);
            o.Metallic = _Metallic;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
