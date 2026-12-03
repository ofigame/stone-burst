// 2026-12-03 koşu suyu (teknik belge §11): iki farklı yönde kayan normal katmanı, derinliğe göre renk (mesh uv.x: kıyı 0/1,
// orta 0,5), Fresnel ile gök rengi, güneş parıltısı, kıyı köpüğü, hafif dalga. _Fall=1: şelale — doku aşağı akar, beyaz
// köpük çizgileri. Built-in Render Pipeline, sis destekli, mobil için tek geçiş. Resources içinde: derlemeye girer.
Shader "KatKat/RunWater"
{
    Properties
    {
        _Shallow ("Sığ", Color) = (0.35, 0.75, 0.8, 1)
        _Deep ("Derin", Color) = (0.08, 0.32, 0.45, 1)
        _Sky ("Gök yansıması", Color) = (0.75, 0.88, 0.98, 1)
        _Foam ("Köpük", Color) = (1, 1, 1, 1)
        _NormalTex ("Normal", 2D) = "bump" {}
        _Flow ("Akış (xy 1. katman, zw 2. katman)", Vector) = (0.03, 0.015, -0.02, 0.025)
        _Tile ("Tekrar (1/m)", Float) = 0.12
        _FoamW ("Köpük genişliği", Float) = 0.06
        _Wave ("Dalga (m)", Float) = 0.06
        _Alpha ("Saydamlık", Float) = 0.9
        _Fall ("Şelale", Float) = 0
        _SunDir ("Güneş yönü", Vector) = (0.35, 0.75, -0.55, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        LOD 200
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            fixed4 _Shallow, _Deep, _Sky, _Foam;
            sampler2D _NormalTex;
            float4 _Flow, _SunDir;
            float _Tile, _FoamW, _Wave, _Alpha, _Fall;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wp : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float t = _Time.y;
                wp.y += (sin(wp.x * 0.35 + t * 1.3) + cos(wp.z * 0.27 + t * 1.1)) * _Wave * (1 - _Fall);
                o.wp = wp;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 base = lerp(i.wp.xz * _Tile, float2(i.uv.x * 2.0, i.uv.y * 0.6), _Fall);
                float2 f1 = lerp(_Flow.xy, float2(0, 1.4), _Fall);
                float2 f2 = lerp(_Flow.zw, float2(0.05, 1.9), _Fall);
                float3 n1 = UnpackNormal(tex2D(_NormalTex, base + f1 * t));
                float3 n2 = UnpackNormal(tex2D(_NormalTex, base * 1.7 + f2 * t));
                float3 tn = normalize(float3(n1.xy + n2.xy, n1.z * n2.z));
                float3 n = normalize(float3(tn.x, tn.z * 2.2, tn.y));
                float3 V = normalize(_WorldSpaceCameraPos - i.wp);
                float fres = pow(1 - saturate(dot(n, V)), 4);
                float depthK = lerp(saturate(sin(saturate(i.uv.x) * 3.14159)), 0.35, _Fall);
                fixed3 col = lerp(_Shallow.rgb, _Deep.rgb, depthK);
                col = lerp(col, _Sky.rgb, fres * 0.6);
                float3 L = normalize(_SunDir.xyz);
                float spec = pow(saturate(dot(reflect(-L, n), V)), 90) * 0.7;
                col += spec;
                // Kıyı köpüğü (nehir kenarları) ve şelalede aşağı akan köpük çizgileri.
                float edge = min(i.uv.x, 1 - i.uv.x);
                float wob = (n1.x + n2.y) * 0.02;
                float foam = (1 - smoothstep(0, _FoamW, edge + wob)) * (1 - _Fall);
                float streak = saturate((n1.x * 0.5 + 0.5) * 1.6 - 0.75) + saturate(1 - i.uv.y * 3.0) * 0.6;
                foam = max(foam, streak * _Fall);
                col = lerp(col, _Foam.rgb, saturate(foam) * 0.9);
                fixed4 c = fixed4(col, lerp(_Alpha, 1, saturate(foam)));
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
