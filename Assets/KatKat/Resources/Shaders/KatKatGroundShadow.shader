// 2026-12-04 gerçek 3D tahta (yalnız test). Kullanıcı: "tahtayı kaldırıp arkaplan görselinde zemine oturt taşları".
// Tepsi kapalıyken taşların altındaki görünmez zemin: kendisi çizilmez, yalnız üstüne düşen gerçek (yönlü ışık) gölgeyi
// koyu, yarı saydam basar. Tahta dokusu saydam temizlenir (Board3DBridge), gölge arka plan resmine düşer.
// Gölge alabilmesi için kuyruk saydamdan önce (AlphaTest) ve derinlik dokusuna girmesi için ShadowCaster geçişi var
// (oluşturucu gölge düşürmez: shadowCastingMode Off).
Shader "KatKat/GroundShadow"
{
    Properties
    {
        _Color ("Gölge rengi", Color) = (0, 0.04, 0.05, 1)
        _ShadowAmount ("Güç", Range(0, 1)) = 0.6
        _EdgeFade ("Kenar sönümü", Range(0.01, 0.5)) = 0.12
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest+40" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite Off
            // Saydam temizlenmiş dokuya: renk önceden çarpılmış, alfa birikir (birleştirme Blend One OneMinusSrcAlpha).
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            fixed4 _Color;
            half _ShadowAmount, _EdgeFade;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; SHADOW_COORDS(1) };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                half atten = SHADOW_ATTENUATION(i);
                // Dörtgenin kenarına doğru söner (gölge zeminin bittiği yerde kesik görünmez).
                float2 e = min(i.uv, 1.0 - i.uv);
                half edge = saturate(min(e.x, e.y) / _EdgeFade);
                return fixed4(_Color.rgb, (1.0 - atten) * _ShadowAmount * edge);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vert (appdata_base v) { v2f o; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) return o; }
            float4 frag (v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
