// 2026-12-03 koşu feneri camı: yarı saydam, kenarlarda (Fresnel) daha opak ve parlak, içteki ışığı geçirir. Built-in, tek geçiş.
Shader "KatKat/RunGlass"
{
    Properties
    {
        _Color ("Renk", Color) = (1, 0.95, 0.8, 0.35)
        _Rim ("Kenar", Color) = (1, 1, 1, 0.8)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            fixed4 _Color, _Rim;
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.v = WorldSpaceViewDir(v.vertex);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float f = pow(1 - saturate(dot(normalize(i.n), normalize(i.v))), 2.5);
                fixed4 c = lerp(_Color, _Rim, f);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
