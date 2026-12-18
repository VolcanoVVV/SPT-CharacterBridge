using System;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed class WheelArt:IDisposable {
 public readonly Texture2D wedge,arc,disk,ring,soft,card,dance,idle,dot,aqua,azure,panel,heart,search,up,down;
 static Texture2D Map(int n,Func<float,float,float> sample){
  var tex=new Texture2D(n,n,TextureFormat.RGBA32,true,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,hideFlags=HideFlags.HideAndDontSave};
  var px=new Color32[n*n];
  for(int j=0;j<n;j++)for(int i=0;i<n;i++){
   float v=sample((i+.5f)*2/n-1,1-(j+.5f)*2/n);
   px[j*n+i]=new Color32(255,255,255,(byte)(Mathf.Clamp01(.5f-v*n*.42f)*255));
  }
  tex.SetPixels32(px);tex.Apply(true,true);return tex;
 }
 static float Stroke(float x,float y,float ax,float ay,float bx,float by,float ra,float rb){
  float dx=bx-ax,dy=by-ay;
  float t=Mathf.Clamp01(((x-ax)*dx+(y-ay)*dy)/Mathf.Max(.000001f,dx*dx+dy*dy));
  return L(x-ax-dx*t,y-ay-dy*t)-Mathf.Lerp(ra,rb,t);
 }
 static float L(float x,float y)=>Mathf.Sqrt(x*x+y*y);
 static float Person(float x,float y,bool move){
  float d=2;
  void Limb(float a,float b,float c,float e,float r,float s){d=Mathf.Min(d,Stroke(x,y,a,b,c,e,r,s));}
  if(move){
   Limb(.11f,-.69f,.13f,-.64f,.153f,.146f);
   Limb(.08f,-.4f,-.04f,.09f,.177f,.137f);
   Limb(-.13f,-.41f,-.43f,-.51f,.086f,.069f);Limb(-.43f,-.51f,-.67f,-.84f,.07f,.061f);
   Limb(.21f,-.4f,.49f,-.14f,.088f,.07f);Limb(.49f,-.14f,.73f,-.36f,.07f,.06f);
   Limb(-.105f,.09f,-.42f,.4f,.113f,.082f);Limb(-.42f,.4f,-.59f,.81f,.082f,.062f);
   Limb(-.59f,.81f,-.72f,.85f,.065f,.052f);
   Limb(.04f,.1f,.35f,.36f,.11f,.08f);Limb(.35f,.36f,.22f,.73f,.08f,.06f);
   Limb(.22f,.73f,.34f,.8f,.065f,.053f);
  }else{
   Limb(-.09f,-.72f,-.1f,-.66f,.16f,.144f);
   Limb(-.055f,-.39f,.048f,.115f,.183f,.143f);
   Limb(-.19f,-.41f,-.37f,-.14f,.087f,.068f);Limb(-.37f,-.14f,-.54f,-.39f,.069f,.054f);
   Limb(-.54f,-.39f,-.55f,-.49f,.055f,.052f);
   Limb(.12f,-.4f,.365f,-.15f,.08f,.075f);Limb(.365f,-.15f,.15f,.092f,.07f,.062f);
   Limb(-.022f,.1f,-.22f,.44f,.11f,.079f);Limb(-.22f,.44f,-.115f,.825f,.079f,.054f);
   Limb(-.115f,.825f,-.23f,.857f,.06f,.048f);
   Limb(.12f,.1f,.21f,.49f,.106f,.074f);Limb(.21f,.49f,.26f,.838f,.074f,.053f);
   Limb(.26f,.838f,.38f,.85f,.064f,.05f);
  }
  return d;
 }
 static Texture2D Background(int kind){
  const int n=256;
  var tex=new Texture2D(n,n,TextureFormat.RGBA32,true,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};
  Color32[] pixels=new Color32[n*n];
  for(int y=0;y<n;y++)for(int x=0;x<n;x++){
   float u=(x+.5f)/n,v=(y+.5f)/n;
   float r=kind==0?.032f:.09f;
   float dst=L(Mathf.Max(0,Mathf.Abs(u-.5f)-.5f+r),Mathf.Max(0,Mathf.Abs(v-.5f)-.5f+r))-r;
   var c=kind==0?Color.Lerp(new Color(.018f,.18f,.40f),new Color(.015f,.51f,.83f),Mathf.Sin(v*Mathf.PI)*.94f):
    Color.Lerp(kind==1?new Color(.03f,.51f,.69f):new Color(.1f,.32f,.75f),kind==1?new Color(.02f,.21f,.41f):new Color(.18f,.23f,.65f),v);
   if(kind!=0){
    float ray=Mathf.Repeat(u-.68f*v+.17f,1);
    c+=new Color(.16f,.28f,.28f)*Mathf.Clamp01(1-1.6f*L(u-.5f,v-.5f));
    c+=new Color(.05f,.12f,.13f)*(ray<.09f||ray>.78f?.72f:.03f);
    c*=.63f+.37f*Mathf.Clamp01(v*4.2f);
   }
   c.a=Mathf.Clamp01(.5f-dst*n);pixels[y*n+x]=c;
  }
  tex.SetPixels32(pixels);tex.Apply(true,true);return tex;
 }

 public WheelArt(){
  aqua=Background(1);azure=Background(2);panel=Background(0);
  heart=Map(144,(x,y)=>{
   float u=Mathf.Abs(x),v=y+.29f;
   return Mathf.Min(L(u-.37f,v)-.44f,Mathf.Max((u+y*.91f-.765f)*.72f,-.02f-y));
  });
  up=Map(96,(x,y)=>Stroke(Mathf.Abs(x),y,0,-.35f,.60f,.24f,.17f,.17f));
  down=Map(96,(x,y)=>Stroke(Mathf.Abs(x),-y,0,-.35f,.60f,.24f,.17f,.17f));
  search=Map(96,(x,y)=>Mathf.Min(Mathf.Abs(L(x+.18f,y+.18f)-.5f)-.116f,Stroke(x,y,.21f,.21f,.78f,.78f,.114f,.13f)));
  // Local wedge is centered at the top of the ring, covering radii 117..303.
  float Slice(float x,float y,bool trim){
   float px=x*119,py=y*106-209,r=L(px,py);
   float side=Mathf.Abs(px)*.9238795f+py*.3826834f+3;
   float edge=Mathf.Max(r-302,(trim?296:118)-r);
   float a=Mathf.Max(side+6,0),b=Mathf.Max(edge+6,0);
   return (Mathf.Min(Mathf.Max(side,edge)+6,0)+L(a,b)-6)/110f;
  }
  wedge=Map(384,(x,y)=>Slice(x,y,false));arc=Map(384,(x,y)=>Slice(x,y,true));
  disk=Map(256,(x,y)=>L(x,y)-.993f);ring=Map(512,(x,y)=>Mathf.Abs(L(x,y)-.99f)-.003f);
  soft=Map(128,(x,y)=>Mathf.Clamp01(L(x,y))*.019f-.007f);
  card=Map(96,(x,y)=>L(Mathf.Max(0,Mathf.Abs(x)-.87f),Mathf.Max(0,Mathf.Abs(y)-.87f))-.12f);
  dance=Map(192,(x,y)=>Person(x,y,true));idle=Map(192,(x,y)=>Person(x,y,false));
  dot=Map(96,(x,y)=>Mathf.Min(Mathf.Max(Mathf.Abs(x)-.09f,Mathf.Abs(y)-.6f),Mathf.Max(Mathf.Abs(y)-.09f,Mathf.Abs(x)-.6f)));
 }
 public void Dispose(){
  foreach(var t in new[]{wedge,arc,disk,ring,soft,card,dance,idle,dot,aqua,azure,panel,heart,search,up,down})if(t){if(Application.isPlaying)UnityEngine.Object.Destroy(t);else UnityEngine.Object.DestroyImmediate(t);}
 }
}
}