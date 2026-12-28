using System;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using TMPro;

namespace StoneBurst.Ocean {
[RequireComponent(typeof(RectTransform))]
public sealed class OceanDaily : MonoBehaviour {
 public TextAsset layout;
 public Sprite[] sprites;
 public TMP_FontAsset font;
 public bool reducedMotion;
 public UnityEvent onClaimRequested = new UnityEvent();
 public UnityEvent onRevealed = new UnityEvent();
 public int amount=10, day=1;
 public enum Phase { Closed, Opening, Ready, Saving, Done }
 public Phase State {get;private set;}
 class Item {
  public RectTransform r; public CanvasGroup g; public Vector2 home;
  public string mode; public TMP_Text text;
 }
 readonly Dictionary<string,Item> map=new Dictionary<string,Item>();
 RectTransform stage,bg;
 float time,clock;
 static float F(string v)=>float.Parse(v,CultureInfo.InvariantCulture);
 static RectTransform New(string name,Transform root) {
  var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
  r.SetParent(root,false); r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);return r;
 }
#if UNITY_EDITOR
 [ContextMenu("Okyanus / Dosyaları bağla")]
 void Bind(){
  UnityEditor.Undo.RecordObject(this,"Okyanus");
  string dir=System.IO.Path.GetDirectoryName(UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this))).Replace('\\','/');
  layout=UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(dir+"/yerlesim.csv");
  var list=new List<Sprite>();
  foreach(var path in System.IO.Directory.GetFiles(dir+"/PNG","*.png")){
   var p=path.Replace('\\','/');
   var imp=(UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(p);
   imp.textureType=UnityEditor.TextureImporterType.Sprite;
   imp.spriteImportMode=UnityEditor.SpriteImportMode.Single;
   imp.spritePixelsPerUnit=100; imp.mipmapEnabled=false;
   imp.maxTextureSize=4096; imp.alphaIsTransparency=true;
   imp.textureCompression=UnityEditor.TextureImporterCompression.Uncompressed;
   imp.npotScale=UnityEditor.TextureImporterNPOTScale.None;
   imp.filterMode=FilterMode.Bilinear; imp.wrapMode=TextureWrapMode.Clamp;
   var st=new UnityEditor.TextureImporterSettings();imp.ReadTextureSettings(st);
   st.spriteMeshType=SpriteMeshType.FullRect;imp.SetTextureSettings(st);imp.SaveAndReimport();
   list.Add(UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(p));
  }
  sprites=list.ToArray();UnityEditor.EditorUtility.SetDirty(this);
  UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
 }
#endif
 void Awake(){
  if(!layout||!font||sprites==null||sprites.Length<18){Debug.LogError("OceanDaily: Dosyaları bağla ve TMP fontunu ata.",this);enabled=false;return;}
  bg=New("Okyanus",transform);stage=New("Sahne",transform);stage.sizeDelta=new Vector2(1080,2160);
  foreach(var line in layout.text.Split('\n')){
   var a=line.TrimEnd('\r').Split(','); if(a.Length!=14||a[0]=="file")continue;
   string id=a[8];var r=id=="bg"?bg:New(id,stage);
   var v=new Item{r=r,mode=a[13],g=r.gameObject.AddComponent<CanvasGroup>()};map.Add(id,v);
   r.pivot=new Vector2(F(a[6]),F(a[7]));
   r.sizeDelta=new Vector2(F(a[3]),F(a[4]));
   r.anchoredPosition=v.home=new Vector2(F(a[1])+r.pivot.x*r.sizeDelta.x-540,1080-F(a[2])-(1-r.pivot.y)*r.sizeDelta.y);
   if(a[0]!=""){
    var img=r.gameObject.AddComponent<Image>();img.sprite=Array.Find(sprites,s=>s&&s.name+".png"==a[0]);
    if(!img.sprite)throw new InvalidOperationException(a[0]);
    img.raycastTarget=id=="bg"||id=="button"||id=="lid"||id=="body";
    if(img.raycastTarget&&id!="bg"){
     var button=r.gameObject.AddComponent<Button>();button.targetGraphic=img;
     button.transition=Selectable.Transition.None;
     button.onClick.AddListener(()=>Tap(id));
    }
   }else{
    var t=r.gameObject.AddComponent<TextMeshProUGUI>();v.text=t;
    t.font=font;t.text=a[9];t.raycastTarget=false;t.alignment=TextAlignmentOptions.Center;
    t.fontSizeMax=F(a[10]);t.fontSizeMin=t.fontSizeMax*.54f;t.fontSize=t.fontSizeMax;
    t.enableAutoSizing=true;t.textWrappingMode=TextWrappingModes.NoWrap;
    t.richText=false;
    if(ColorUtility.TryParseHtmlString(a[11],out var col))t.color=col;
    if(F(a[12])>0){t.outlineColor=new Color32(4,39,70,255);t.outlineWidth=Mathf.Clamp01(F(a[12])/F(a[10])*2.4f);}
    if(id=="title"||id=="congrats"){
     t.OnPreRenderText+=Arch;
     Depth(id+"_ink",v,new Color32(1,36,68,255),39);
     Depth(id+"_edge",v,new Color32(233,152,40,255),14);
    }
   }
  }
  SetLabel("day",day+". Gün");SetLabel("amount","+"+amount);
  Fit();Draw();
 }
 void Depth(string id,Item v,Color32 c,float down){
  var r=New(id,stage);r.SetSiblingIndex(v.r.GetSiblingIndex());
  r.sizeDelta=v.r.sizeDelta;r.anchoredPosition=v.home+Vector2.down*down;
  var t=r.gameObject.AddComponent<TextMeshProUGUI>();
  t.font=font;t.color=c;t.raycastTarget=false;t.alignment=TextAlignmentOptions.Center;
  t.fontSizeMax=v.text.fontSizeMax;t.fontSizeMin=v.text.fontSizeMin;t.fontSize=t.fontSizeMax;
  t.enableAutoSizing=true;t.textWrappingMode=TextWrappingModes.NoWrap;
  t.richText=false;t.text=v.text.text;t.outlineColor=c;t.outlineWidth=down>20 ? .20f : .10f;
  t.OnPreRenderText+=Arch;
  map.Add(id,new Item{r=r,g=r.gameObject.AddComponent<CanvasGroup>(),mode=v.mode,text=t,home=r.anchoredPosition});
 }
 static void Arch(TMP_TextInfo info){
  if(info.characterCount==0)return;
  float mid=(info.characterInfo[0].origin+info.characterInfo[info.characterCount-1].xAdvance)*.5f;
  for(int i=0;i<info.characterCount;i++){
   var ch=info.characterInfo[i];if(!ch.isVisible)continue;
   var pts=info.meshInfo[ch.materialReferenceIndex].vertices;
   float x=(ch.origin+ch.xAdvance)*.5f;float d=(x-mid)/480;
   Vector3 p=new Vector3(x,(ch.ascender+ch.descender)*.5f,0);
   var rot=Quaternion.Euler(0,0,-15*d);
   for(int j=ch.vertexIndex;j<ch.vertexIndex+4;j++)pts[j]=p+rot*(pts[j]-p)+Vector3.up*(34-102*d*d);
  }
 }
 public void SetLabel(string id,string value){map[id].text.text=value;
  if(id=="title"||id=="congrats"){map[id+"_ink"].text.text=value;map[id+"_edge"].text.text=value;}}
 public void Show(int n,int gold,bool alreadyRevealed=false){
  day=n;amount=gold;time=0;State=alreadyRevealed?Phase.Ready:Phase.Closed;
  SetLabel("day",n+". Gün");SetLabel("amount","+"+gold);Draw();
 }
 public void Tap(string id){
  if(State==Phase.Closed){time=0;State=Phase.Opening;}
  else if(State==Phase.Ready&&id=="button"){State=Phase.Saving;onClaimRequested.Invoke();}
 }
 public void Confirm(bool saved){
  if(State!=Phase.Saving)return;
  State=saved?Phase.Done:Phase.Ready;
  if(saved)gameObject.SetActive(false);
 }
 void Fit(){
  var size=((RectTransform)transform).rect.size;
  if(size.x<=0||size.y<=0||Screen.width==0||Screen.height==0)return;
  var safe=Screen.safeArea;
  var scale=new Vector2(size.x/Screen.width,size.y/Screen.height);
  stage.anchoredPosition=Vector2.Scale(safe.center,scale)-size*.5f;
  stage.localScale=Vector3.one*Mathf.Min(safe.width*scale.x/1080,safe.height*scale.y/2160);
  bg.sizeDelta=new Vector2(1080,2160)*Mathf.Max(size.x/1080,size.y/2160);
 }
 void Update(){
  Fit();clock+=Time.unscaledDeltaTime;
  if(State==Phase.Opening){
   time+=Time.unscaledDeltaTime;
   if(time>=(reducedMotion ? .18f : 1.18f)){State=Phase.Ready;onRevealed.Invoke();}
  }
  Draw();
 }
 static float E(float t,float start,float end)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));
 void Draw(){
  float t=State==Phase.Closed?0:State==Phase.Opening?time:2;
  float change=reducedMotion?E(t,0,.18f):E(t,.29f,.40f);
  foreach(var kv in map){
   var id=kv.Key;var v=kv.Value;if(id=="bg")continue;
   float alpha=v.mode=="both"?1:v.mode=="open"?change:1-change;
   float dx=0,dy=0,s=1,sy=1,angle=0;
   if(!reducedMotion){
    if(id=="lid"||id=="body"||id=="seam"||id=="base")dx=7*Mathf.Sin(t*63)*(1-E(t,.1f,.23f));
    if(id=="lid"){sy=1-.92f*E(t,.19f,.37f);dy=40*E(t,.19f,.37f);}
    if(id=="base")alpha=E(t,.13f,.19f);
    if(id=="inner")sy=.07f+.93f*E(t,.31f,.64f)+.04f*(E(t,.51f,.64f)-E(t,.64f,.74f));
    if(id=="seam")alpha*=.84f+.16f*Mathf.Cos(clock*3);
    if(id=="day"||id=="day_bg"||id.StartsWith("title"))alpha=1-E(t,.05f,.25f);
    if(id.StartsWith("congrats")||id=="claim_btn")alpha=E(t,.65f,1f);
    if(id=="gold"||id=="amount"||id=="currency"){
     float delay=id=="gold" ? .46f : id=="amount" ? .63f : .71f;
     float p=E(t,delay,delay+.35f);alpha=E(t,delay,delay+.14f);
     dy=-(1-p)*(id=="gold"?336:48);s=.38f+.62f*p+.10f*(E(t,delay,delay+.31f)-E(t,delay+.31f,delay+.45f));
    }
    if(id.StartsWith("conf")){
     float p=E(t,.43f,.95f);alpha=p;dx=-v.home.x*(1-p);dy=(-280-v.home.y)*(1-p);s=.18f+.82f*p;angle=(1-p)*85;
    }
    if(id.StartsWith("star"))s=.90f+.18f*Mathf.Sin(clock*4+v.home.x);
    if(id=="button"||id.EndsWith("_btn"))s=1-.055f*(E(t,0,.065f)-E(t,.065f,.16f));
   }
   v.g.alpha=alpha;v.g.blocksRaycasts=alpha>.9f;
   v.r.anchoredPosition=v.home+new Vector2(dx,dy);
   v.r.localScale=new Vector3(s,s*sy,1);v.r.localRotation=Quaternion.Euler(0,0,angle);
  }
 }
}
}
