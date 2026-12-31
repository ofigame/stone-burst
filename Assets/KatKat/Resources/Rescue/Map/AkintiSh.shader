Shader "KatKat/Map/Flow" {
 Properties {
 [PerRendererData] _MainTex("Su",2D)="white"{}
 _Akis("Yön",2D)="gray"{}
 _Maske("Akış alanı",2D)="white"{}
 }
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent"}
 Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 struct V {float a:TEXCOORD1;float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
 V vert(appdata_full v){V o;o.a=v.color.a;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;return o;}
 sampler2D _MainTex,_Akis,_Maske;
 float _Saat;
 fixed4 frag(V i):SV_Target{
 float2 uv=i.uv;
 float2 dir=tex2D(_Akis,uv).rg*2-1;
 float a=frac(_Saat*1.18), b=frac(a+.5);
 float2 u=uv-dir*(a-.5)*.076,v=uv-dir*(b-.5)*.076;
 float4 c=tex2D(_MainTex,uv);
 float4 f=lerp(tex2D(_MainTex,u),tex2D(_MainTex,v),abs(a*2-1));
 float m=tex2D(_Maske,uv).r;
 c.rgb=lerp(c.rgb,f.rgb,.68*m*f.a);
 c.rgb+=.105*m*pow(saturate(.5+.5*cos(dot(uv,dir)*113-_Saat*8+sin(uv.x*93))),5);
 c.a*=i.a;return c;
 }
 ENDCG
 }
 }
}
