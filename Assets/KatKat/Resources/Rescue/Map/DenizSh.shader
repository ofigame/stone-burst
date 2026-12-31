Shader "KatKat/Map/Sea" {
 Properties {
 [PerRendererData] _MainTex("Kıyı uzaklığı",2D)="white"{}
 _Ada("Ada kimliği",2D)="black"{}
 [NoScaleOffset] _Yuzey("Dalga eğimleri ve yükseklik",2D)="gray"{}
 [NoScaleOffset] _Resif("Dip ve renk değişimi",2D)="gray"{}
 [NoScaleOffset] _Kiyik("Kostik ve köpük",2D)="black"{}
 _Derin("Derin su",Color)=(0.018,0.387,0.671,1)
 _Deniz("Turkuaz",Color)=(0.005,0.739,0.788,1)
 _Sig("Kıyı",Color)=(0.235,0.925,0.843,1)
 _Kum("Kum",Color)=(0.918,0.890,0.622,1)
 _Hiz("Dalga hızı",Range(0,2))=1
 _Yansima("Gökyüzü",Range(0,2))=0.92
 _Parilti("Güneş",Range(0,2))=0.82
 _Kopuk("Köpük",Range(0,1))=0.87
 _Kalinlik("Köpük eni",Range(0.5,2))=1
 _Kostik("Kostik",Range(0,2))=0.84
 _Dip("Dip değişimi",Range(0,1.5))=1
 }
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Cull Off ZWrite Off ZTest Always Blend Off
 Pass {
 CGPROGRAM
 #pragma target 3.0
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0;};
 sampler2D _MainTex,_Ada,_Yuzey,_Resif,_Kiyik;
 float _Saat,_Uzak,_Acik[8],_Hiz;
 float4 _MaskeYeri; // maske uv = uv * xy + zw (kıyı maskesi şehirle birlikte uzar, dalga koordinatı değişmez)
 half4 _Derin,_Deniz,_Sig,_Kum;
 half _Yansima,_Parilti,_Kopuk,_Kalinlik,_Kostik,_Dip;
 V vert(appdata_base v){V o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;return o;}
 half4 frag(V i):SV_Target{
 float2 uv=i.uv;
 float2 p=uv*float2(1600.0,2560.0)-float2(800.0,400.0);
 float t=_Saat*_Hiz;
 half farMix=saturate(_Uzak);
 half dist=1.0,vis=0.0;
 float2 mu=uv*_MaskeYeri.xy+_MaskeYeri.zw;
 float2 edge=abs(mu-0.5);
 if(max(edge.x,edge.y)<0.5){
    dist=tex2Dlod(_MainTex,float4(mu,0,0)).r;
    #if !defined(UNITY_COLORSPACE_GAMMA)
    dist=LinearToGammaSpace(float3(dist,dist,dist)).r;
    #endif
    int id=(int)min(7.0,round(tex2Dlod(_Ada,float4(mu,0,0)).r*7.96875));
    vis=saturate(_Acik[id]);
 }
 // Haritaya bağlı dip. Kamera hareketi dalgaların fazını değiştirmez.
 float2 xy=p*.00030;
 float2 bend=xy+float2(xy.y*xy.y*.24+xy.y*.27,xy.x*xy.x*.34-xy.x*.29);
 half3 bed=tex2D(_Resif,bend*float2(1.05,1.27)+float2(.29,.32)).rgb;
 float2 q=p*float2(1.0,1.95)+(bed.gb-0.5)*17.0;
 half4 a=tex2D(_Yuzey,q*.000741+t*float2(.006,-.012));
 float2 bUV=float2(q.x*.792+q.y*.611,q.y*.792-q.x*.611);
 half4 b=tex2D(_Yuzey,bUV*.00193+t*float2(-.017,.014)+(a.rg-.5)*.019);
 float2 cUV=float2(.931*q.x-.365*q.y,.365*q.x+.931*q.y);
 half4 c=tex2D(_Yuzey,cUV*.00432+t*float2(.024,.031)+(b.gr-.5)*.021);
 half2 na=a.rg-.5, nb=b.rg-.5, nc=c.rg-.5;
 half2 n=na*.84+half2(.792*nb.x-.611*nb.y,.611*nb.x+.792*nb.y)*.62+
         half2(.931*nc.x+.365*nc.y,-.365*nc.x+.931*nc.y)*lerp(.48,.18,farMix);
 half3 shore=tex2D(_Kiyik,(q+float2(n.x,n.y)*9.0)*.00249+t*float2(.013,-.009)).rgb;
 half depth=saturate(.553+_Dip*((bed.r-.5)*.87+(bed.g-.5)*.47+(bed.b-.5)*.24));
 half3 col=lerp(_Derin.rgb,_Deniz.rgb,depth);
 half nearWater=1.0-smoothstep(.02,1.0,dist);
 half bank=nearWater*vis;
 half sand=vis*(1.0-smoothstep(.0,.51,dist))*(.18+.23*bed.b+.075*shore.b);
 col=lerp(col,_Sig.rgb,bank*(.78+.2*bed.g));
 col=lerp(col,_Kum.rgb,sand);
 col+=half3(.35,.94,.76)*bank*_Kostik*(.19*shore.r+.035*(shore.b-.5));
 half swell=(a.b-.5)*.089+(b.b-.5)*.054+(c.b-.5)*.026;
 col+=half3(.21,.82,.86)*(swell+.062*n.y)*(1.0-.52*farMix);
 half sky=smoothstep(-.14,.55,n.y-.45*n.x+.2*(a.a-.5));
 col+=half3(.52,.78,.87)*_Yansima*(sky*.10+.030*(b.a-.5))*(1.0-.46*bank)*(1.0-.53*farMix);
 half2 h=n-half2(-.265,.395);
 half sun=saturate(1.0-dot(h,h)*32.0);
 half shine=sun*sun;shine*=shine;
 half glintArea=smoothstep(.39,.81,bed.g*.56+b.a*.44);
 col+=half3(1.0,.99,.87)*_Parilti*shine*(.085+glintArea*.95)*(1.0-.67*farMix);
 // Çizgi yerine kesintili dalga tepeleri. Kıyı alanı dışına taşmaz.
 half surge=.50+.50*sin(t*1.86+(bed.b-.5)*10.0+(a.b-.5)*3.0);
 half front=.048+.099*surge+.109*(shore.g-.5)+.056*(b.b-.5);
 half width=_Kalinlik*(.023+.052*shore.b+.021*farMix);
 half rim=1.0-smoothstep(.0,width,abs(dist-front));
 half holes=smoothstep(.28,.68,shore.g*.70+shore.b*.18+a.a*.12);
 half lace=(1.0-smoothstep(.0,.24,dist))*smoothstep(.56,.91,shore.b*.48+shore.g*.52);
 half foam=saturate((rim*holes+lace*.58)*vis*_Kopuk);
 col=lerp(col,half3(.98,1.0,.97),foam);
 return half4(saturate(col),1.0);
 }
 ENDCG
 }
 }
}
