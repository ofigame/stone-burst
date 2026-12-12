// Akan sıvı şeridi (2026-12-12, kullanıcı: "su sadece resim olarak var, akış gözle görülmeli"). Dokusuz, prosedürel:
// yerel -y yönünde kayan lifler + köpük bantları; _TopW < 1 ise üstte dar, altta geniş şelale ve dipte köpük.
// _Grain > 0 kum taneleri, _Glow > 0 lav parıltısı. Resources.Load ile yüklenir (Shader.Find değil).
Shader "KatKat/UIFlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _ColA ("Body", Color) = (0.10, 0.55, 0.85, 1)
        _ColB ("Highlight", Color) = (0.80, 0.97, 1, 1)
        _Speed ("Speed", Float) = 1.6
        _Tile ("Tile (length/width)", Float) = 2
        _TopW ("Top width", Range(0.1,1)) = 1
        _Foam ("Bottom foam", Range(0,1)) = 0
        _Grain ("Grain", Range(0,1)) = 0
        _Glow ("Glow", Range(0,1)) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            fixed4 _ColA, _ColB;
            float _Speed, _Tile, _TopW, _Foam, _Grain, _Glow;

            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 uv = i.uv;
                // Şelale biçimi: üstte _TopW genişlik, aşağı doğru genişler; hafif dalgalı kenar.
                float w = lerp(1.0, _TopW, uv.y);
                float x = (uv.x - 0.5) / max(w, 0.01) + 0.5 + sin(uv.y * 9.0 + t * 4.0) * 0.015;
                float edge = smoothstep(0.0, 0.14, x) * smoothstep(1.0, 0.86, x);
                float y = uv.y * _Tile + t;
                // Lifler: dikey çizgiler, aşağı kayan kıvrımlarla.
                float s1 = sin(x * 29.0 + sin(y * 2.1 + x * 6.0) * 1.7) * 0.5 + 0.5;
                float s2 = sin(x * 53.0 - sin(y * 3.3) * 2.0 + 1.3) * 0.5 + 0.5;
                float streak = pow(s1, 5.0) * 0.7 + pow(s2, 9.0) * 0.5;
                // Köpük bantları: aşağı kayan kısa parlak çizgiler.
                float band = frac(y * 1.3 + sin(x * 11.0) * 0.2);
                float dash = smoothstep(0.82, 0.97, band) * (0.5 + 0.5 * sin(x * 21.0 + y));
                float side = 1.0 - edge;
                float hi = saturate(streak + dash * 0.9 + side * 0.45);
                fixed4 col = lerp(_ColA, _ColB, hi);
                // Kum: kayan taneler.
                float g = hash(floor(float2(x * 26.0, y * 22.0)));
                col.rgb = lerp(col.rgb, col.rgb * (0.65 + 0.7 * g), _Grain);
                // Lav: titreşen sıcak parıltı.
                col.rgb += _Glow * (0.25 + 0.25 * sin(t * 3.0 + x * 8.0)) * fixed3(1.0, 0.55, 0.1);
                // Dip köpüğü (şelale).
                float foam = _Foam * smoothstep(0.28, 0.0, uv.y) * (0.6 + 0.4 * sin(x * 37.0 + t * 7.0));
                col.rgb = lerp(col.rgb, _ColB.rgb, saturate(foam));
                float a = edge * (0.78 + 0.22 * hi) + foam * 0.3;
                // Uçlar yumuşak (şerit ekleri görünmesin).
                a *= smoothstep(0.0, 0.06, uv.y) * smoothstep(1.0, 0.94, uv.y) * (1.0 - _Foam) + _Foam * smoothstep(1.0, 0.9, uv.y);
                col.a = saturate(a) * i.color.a;
                return col;
            }
            ENDCG
        }
    }
}
