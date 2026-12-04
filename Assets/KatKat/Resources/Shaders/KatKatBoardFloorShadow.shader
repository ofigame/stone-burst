// 2026-12-04 gerçek 3D tahta (yalnız test). Kullanıcı: "Gölge su yansıması gibi olsun ama taş renginde değil gölge renginde olsun"
// (tahtaya düşen gölge). Tepsi iç zemininin hemen üstünde saydam dörtgen: FloorReflection3D'nin maske dokusu (KatKat/ReflMask; taşların
// aynalı, zeminden yukarı sönen görüntüsü) geniş bulanıklıkla örneklenir, gölge renginde ve _ReflStrength gücünde basılır.
// Tepsinin kendi ışığı (kenar ışığı, duvar dibi gölgesi) altta kalır; zemin düz.
Shader "KatKat/Board3DFloorShadow"
{
    Properties
    {
        _Color ("Gölge rengi", Color) = (0, 0.1, 0.12, 1)
        _ReflTex ("Maske", 2D) = "black" {}
        _ReflStrength ("Güç", Range(0, 1)) = 0.55
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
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
                // Yumuşak kenar: iki halkada 13 örnek.
                float2 d = _ReflTex_TexelSize.xy * 2.0;
                float a = tex2D(_ReflTex, uv).a * 0.2;
                a += (tex2D(_ReflTex, uv + float2(d.x, 0)).a + tex2D(_ReflTex, uv - float2(d.x, 0)).a
                    + tex2D(_ReflTex, uv + float2(0, d.y)).a + tex2D(_ReflTex, uv - float2(0, d.y)).a) * 0.1;
                float2 e = d * 2.2;
                a += (tex2D(_ReflTex, uv + float2(e.x, e.y)).a + tex2D(_ReflTex, uv + float2(-e.x, e.y)).a
                    + tex2D(_ReflTex, uv + float2(e.x, -e.y)).a + tex2D(_ReflTex, uv + float2(-e.x, -e.y)).a) * 0.06;
                float2 g = d * 3.5;
                a += (tex2D(_ReflTex, uv + float2(g.x, 0)).a + tex2D(_ReflTex, uv - float2(g.x, 0)).a
                    + tex2D(_ReflTex, uv + float2(0, g.y)).a + tex2D(_ReflTex, uv - float2(0, g.y)).a) * 0.04;
                return fixed4(_Color.rgb, saturate(a) * _ReflStrength);
            }
            ENDCG
        }
    }
}
