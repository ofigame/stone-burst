// 2026-12-08 kayan tahta maskesi (kullanıcı: "normal tahtada en üst satırın hemen üst sınırına maske koy"): çizdiği yeri tamamen
// saydam yapar (renk ve alfa 0); tahta dokusunda o bölge arkadaki arayüz arka planını gösterir. Çerçeveden önce çizilir.
Shader "KatKat/Clear"
{
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend Zero Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
