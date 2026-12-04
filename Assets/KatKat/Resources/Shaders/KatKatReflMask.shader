// 2026-12-04 gerçek 3D tahta (yalnız test). Kullanıcı: "Gölge su yansıması gibi olsun ama taş renginde değil gölge renginde olsun"
// (tahtaya düşen gölge). FloorReflection3D yansıma kamerasının koyma gölgelendiricisi (RenderWithShader, "RenderType"): taşların
// aynalı görüntüsü renk yerine yalnız koyuluk maskesi olarak çizilir. Zemine değen kısım tam, yukarı doğru _KatKatReflFade boyunda
// söner (suda yansıma gibi). Dünya konumu aynalanmadan önceki gerçek konumdur (yansıma kamera matrisinde).
Shader "KatKat/ReflMask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _KatKatReflFloorY, _KatKatReflFade;
            struct v2f { float4 pos : SV_POSITION; float wy : TEXCOORD0; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wy = mul(unity_ObjectToWorld, v.vertex).y;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float a = saturate(1.0 - (i.wy - _KatKatReflFloorY) / max(0.01, _KatKatReflFade));
                return fixed4(0, 0, 0, a);
            }
            ENDCG
        }
    }
}
