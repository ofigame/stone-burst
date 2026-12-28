using UnityEngine;
using UnityEngine.UI;
namespace KatKat.UI {
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BossBursts : MaskableGraphic {
    // Tek UI mesh. Dünya kamerası, ParticleSystem eklentisi veya ekran görüntüsü gerekmez.
    float clock=-1;
    static readonly Color[] ink={new Color32(255,198,43,255),new Color32(255,90,140,255),
        new Color32(52,247,231,255),new Color32(193,120,255,255),new Color32(255,246,182,255)};
    public void Sample(float t) {
        if(t==clock)return;
        clock=t;
        SetVerticesDirty();
    }
    static float Noise(int i) {
        unchecked { uint x=(uint)(i*7919+7127); x^=x>>16; x*=0x7feb352d; x^=x>>15;
            x*=0x846ca68b; x^=x>>16; return (x&65535)/65535f; }
    }
    static void Quad(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c, float tail=1) {
        var d=b-a; Vector2 n=new Vector2(-d.y,d.x).normalized*(.5f*w);
        int j=vh.currentVertCount; Color ca=c;ca.a*=tail;
        vh.AddVert(a-n,ca,Vector2.zero); vh.AddVert(a+n,ca,Vector2.up);
        vh.AddVert(b+n,c,Vector2.one); vh.AddVert(b-n,c,Vector2.right);
        vh.AddTriangle(j,j+1,j+2);vh.AddTriangle(j,j+2,j+3);
    }
    static Vector2 Point(Vector2 o,Vector2 dir,float u) {
        return o+dir*(1-Mathf.Pow(1-u,2.3f))+Vector2.down*(105*u*u);
    }
    static void Fire(VertexHelper vh,Vector2 o,float age,int seed,Color tint) {
        if(age<0||age>1.25f)return;
        for(int i=0;i<27;i++){
            int k=i+seed;float u=age/(.8f+.4f*Noise(k+17));
            if(u>=1)continue;
            var a=(i+.55f*Noise(k))*Mathf.PI*2/27;
            var v=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(100+Noise(k+31)*105);
            Color c=tint; c.a=1-Mathf.SmoothStep(0,1,Mathf.Clamp01((u-.38f)/.62f));
            var p=Point(o,v,u);
            for(int j=0;j<6;j++){
                float t=u-j*.048f;if(t<=0)break;
                var q=Point(o,v,Mathf.Max(t-.048f,0));
                var glow=c;glow.a*=.17f*(1-j/6f);
                Quad(vh,q,p,11-j,glow,.55f);
                var hot=Color.Lerp(c,Color.white,.46f);hot.a=c.a*(1-j/6f);
                Quad(vh,q,p,4-j*.54f,hot,.68f);p=q;
            }
            p=Point(o,v,u);
            var core=Color.white;core.a=c.a*(.72f+.28f*Mathf.Sin(age*26+i));
            Quad(vh,p-Vector2.up*3,p+Vector2.up*3,5,core);
        }
    }
    protected override void OnPopulateMesh(VertexHelper vh) {
        vh.Clear();if(clock<0||clock>3.9f)return;
        Fire(vh,new Vector2(-317,813),clock-.15f,23,ink[0]);
        Fire(vh,new Vector2(339,797),clock-.28f,62,ink[2]);
        Fire(vh,new Vector2(-389,725),clock-1.05f,103,ink[2]);
        Fire(vh,new Vector2(385,715),clock-1.23f,158,ink[0]);
        Fire(vh,new Vector2(-226,858),clock-.44f,223,ink[3]);Fire(vh,new Vector2(226,881),clock-.52f,268,ink[1]);
        Fire(vh,new Vector2(-347,824),clock-2.28f,290,ink[0]);Fire(vh,new Vector2(355,803),clock-2.45f,300,ink[3]);
        for(int i=0;i<128;i++) {
            float t=clock-(i<84 ? .19f :1.22f)-Noise(i+27)*.28f;
            if(t<=0)continue;
            float life=1.4f+Noise(i+402)*.77f;
            if(t>=life)continue;
            float side=i%2==0?1:-1;
            float x=side*(58+(1-Mathf.Exp(-t*3.3f))*(190+Noise(i+33)*255))+20*Mathf.Sin(t*5+i);
            float y=32+(790+Noise(i+53)*800)*t-820*t*t;
            float a=t*(5+Noise(i)*10)+i;
            Vector2 p=new Vector2(x,y),axis=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            float h=6+8*Noise(i+192),w=2+12*Mathf.Abs(Mathf.Cos(t*11+i));
            var c=ink[i%ink.Length];c.a=Mathf.Clamp01((life-t)*3);
            Quad(vh,p-axis*h,p+axis*h,w,c);
            var gleam=c;gleam.r=Mathf.Lerp(c.r,1,.55f);gleam.g=Mathf.Lerp(c.g,1,.55f);gleam.b=Mathf.Lerp(c.b,1,.55f);
            Quad(vh,p-axis*h,p-axis*h*.55f,w,gleam);
        }
    }
}
}
