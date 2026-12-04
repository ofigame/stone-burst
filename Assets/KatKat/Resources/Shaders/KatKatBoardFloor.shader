// 2026-12-04 gerçek 3D tahta (yalnız test): tepsi iç zemini. Kullanıcı: "taşların tepsiye olan gölgeleri su yansıması gibi ... taşın
// şeklinde" ve "düz olmalı zemini": düz tek renk zemin, üstüne zemin düzleminde aynalanmış taşların yumuşak yansıması (Board3D/
// FloorReflection3D'nin yansıma kamerası dokusu, ekran koordinatıyla örneklenir). Işıksız: zemin her yerde aynı tonda.
Shader "KatKat/Board3DFloor"
{
    Properties
    {
        _Color ("Zemin", Color) = (0.16, 0.42, 0.45, 1)
        _ReflTex ("Yansıma", 2D) = "black" {}
        _ReflStrength ("Yansıma gücü", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+1" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Cull Off ZWrite On ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            sampler2D _ReflTex;
            float4 _ReflTex_TexelSize;
            half _ReflStrength;
            struct v2f { float4 pos : SV_POSITION; float4 scr : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.scr = ComputeScreenPos(o.pos); return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 uv = i.scr.xy / i.scr.w;
                // Yumuşak (bulanık) yansıma: 5 örnek.
                float2 d = _ReflTex_TexelSize.xy * 1.5;
                fixed4 r = tex2D(_ReflTex, uv) * 0.4
                    + (tex2D(_ReflTex, uv + float2(d.x, d.y)) + tex2D(_ReflTex, uv + float2(-d.x, d.y))
                     + tex2D(_ReflTex, uv + float2(d.x, -d.y)) + tex2D(_ReflTex, uv + float2(-d.x, -d.y))) * 0.15;
                fixed3 c = lerp(_Color.rgb, r.rgb, saturate(r.a) * _ReflStrength);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
