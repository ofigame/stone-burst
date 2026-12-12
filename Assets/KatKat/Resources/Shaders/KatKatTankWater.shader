// Modüler W01 depo suyu (2026-12-12, paket 01b_v2 + 01d). Image sprite'ı = depo açıklık maskesi (alfa). Su seviyesi
// _Level (0..1) maskenin alt-üst sınırı (_FillMin.._FillMax, UV v) arasında; yüzey dalgası, kayan normal/caustics,
// kabarcık yok (parçacık ayrı). Renkler parametre (sprite'a gömülü değil). Resources.Load ile yüklenir (Shader.Find değil).
Shader "KatKat/UITankWater"
{
    Properties
    {
        [PerRendererData] _MainTex ("Mask", 2D) = "white" {}
        _NormalTex ("Normal", 2D) = "bump" {}
        _CausticsTex ("Caustics", 2D) = "black" {}
        _Level ("Level", Range(0,1)) = 1
        _FillMin ("Fill min v", Float) = 0.23
        _FillMax ("Fill max v", Float) = 0.685
        _Deep ("Deep", Color) = (0.031, 0.490, 0.722, 1)
        _Mid ("Mid", Color) = (0.098, 0.741, 0.878, 1)
        _Surface ("Surface", Color) = (0.475, 0.914, 0.961, 1)
        _Foam ("Foam", Color) = (0.941, 0.988, 1, 1)
        _CausticCol ("Caustics", Color) = (0.714, 0.973, 1, 1)
        _Aspect ("Width/Height", Float) = 2.4
        _Flow ("Flow (drain)", Range(0,1)) = 0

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

            sampler2D _MainTex, _NormalTex, _CausticsTex;
            float _Level, _FillMin, _FillMax, _Aspect, _Flow;
            fixed4 _Deep, _Mid, _Surface, _Foam, _CausticCol;

            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }

            fixed4 frag (v2f i) : SV_Target
            {
                float mask = tex2D(_MainTex, i.uv).a;
                float t = _Time.y;
                // Yüzey: iki sinüs + hafif çalkantı (boşalırken artar).
                float amp = 0.006 + 0.008 * _Flow;
                float wave = sin(i.uv.x * 18.0 + t * 2.1) * amp + sin(i.uv.x * 7.0 - t * 1.3) * amp * 0.8;
                float top = lerp(_FillMin, _FillMax, saturate(_Level)) + wave * step(0.001, _Level);
                if (_Level <= 0.001) top = _FillMin - 0.05;
                float below = top - i.uv.y;
                float inside = step(0.0, below);
                // Derinlik: yüzeyden aşağı koyulaşır.
                float depth = saturate(below / max(0.05, (_FillMax - _FillMin)));
                fixed4 col = lerp(_Mid, _Deep, depth);
                // Normal ve caustics kaydırma (iki eksende kesintisiz dokular; frac ile tekrar).
                float2 suv = float2(i.uv.x * _Aspect, i.uv.y) * 1.6;
                float3 n = tex2D(_NormalTex, frac(suv + float2(t * 0.03, t * 0.017))).rgb * 2 - 1;
                float c1 = tex2D(_CausticsTex, frac(suv * 0.9 + n.xy * 0.03 + float2(t * 0.02, -t * 0.015))).r;
                float c2 = tex2D(_CausticsTex, frac(suv * 1.3 - float2(t * 0.025, t * 0.01))).r;
                col.rgb += _CausticCol.rgb * min(c1, c2) * 0.55 * (1 - depth * 0.6);
                col.rgb += n.x * 0.04;
                // Yüzey bandı ve köpük çizgisi.
                float band = 1 - saturate(below / 0.035);
                col.rgb = lerp(col.rgb, _Surface.rgb, band * 0.75);
                float foamLine = 1 - saturate(abs(below) / 0.008);
                col.rgb = lerp(col.rgb, _Foam.rgb, foamLine * 0.9);
                col.a = mask * inside * 0.92 * i.color.a;
                return col;
            }
            ENDCG
        }
    }
}
