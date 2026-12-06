// 2026-12-04 gerçek 3D tahta: tahta kamerasının çizdiği doku (şeffaf zemin, çoklu örnekli kenarlar) 2B sahneye önceden çarpılmış
// alfa ile basılır (kenarlarda koyu hale olmaz). Board3D/Board3DBridge. Aynı gölgelendirici tepsi zemin gölgesinde (ZTest LEqual).
Shader "KatKat/Board3DComposite"
{
    Properties { _MainTex ("Texture", 2D) = "black" {} [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8 _Fade ("Fade", Float) = 1 _Premul ("Premultiplied", Float) = 1 }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Cull Off ZWrite Off ZTest [_ZTest]
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _Fade; float _Premul;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target { fixed4 c = tex2D(_MainTex, i.uv); c.rgb *= lerp(c.a, 1, _Premul); return fixed4(c.rgb, saturate(c.a)) * _Fade; }
            ENDCG
        }
    }
}
