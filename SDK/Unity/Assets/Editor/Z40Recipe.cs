using System;
using System.IO;
using UnityEngine;

[Serializable]
internal sealed class Z40Recipe {
 public int version=4;
 public string role;
 public float feather=.028f, shade=.94f,pitch=.085f,exposure=1.035f;
 public float cheek=1, nose=.78f, fringe=.53f, rim=.9f;
 public float cheekX=1.02f,cheekY=-.36f,width=.64f,depth=.84f,temple=1.65f;
 [Serializable] public struct Stroke {
  public Vector2 center;
  public float radius,amount;
  public int channel;
 }
 public Stroke[] strokes=Array.Empty<Stroke>();
 public Vector4 Shape=>new Vector4(feather,shade,pitch,exposure);
 public Vector4 Detail=>new Vector4(cheek,nose,fringe,rim);
 public void Validate(string id){
  void In(float f,float lo,float hi){if(!(lo<=f&&f<=hi))throw new InvalidDataException("Zenless40 invalid parameter "+id+" "+f);}
  if(version!=4||role!=id||string.IsNullOrEmpty(id)||strokes==null||strokes.Length>512)throw new InvalidDataException("Zenless40 version / role / strokes "+id);
  In(feather,.008f,.14f);In(shade,0,1);In(pitch,0,.18f);In(exposure,.75f,1.3f);
  for(int k=0;k<4;k++)In(Detail[k],0,1);
  In(cheekX,.4f,1.6f);In(cheekY,-.9f,.1f);In(width,.18f,.95f);In(depth,.15f,1.3f);In(temple,1,2.6f);
  foreach(var s in strokes){In(s.radius,.025f,.8f);In(s.center.x,-3.5f,3.5f);In(s.center.y,-3.5f,3.5f);In(s.channel,0,3);In(s.amount,-1,1);}
 }
 public static Z40Recipe Load(string id){
  var cfg=new Z40Recipe{version=0};
  JsonUtility.FromJsonOverwrite(File.ReadAllText(Z30Compiler.FaceRecipe(id)),cfg);
  cfg.Validate(id);return cfg;
 }
 // Head-space thresholds, never mesh UV islands. Preserve the depth-tested
 // hair silhouette supplied by the PMX rasterizer. Brush paths are replayable.
 public void Bake(Color[] map,int size){
  if(map.Length!=size*size)throw new InvalidDataException("Face chart size");
  for(int i=0;i<map.Length;i++){
   float x=((i%size+.5f)/size-.5f)*7,y=((i/size+.5f)/size-.5f)*7;
   float ax=Mathf.Abs(x);
   float jaw=Mathf.Max(0,-y-.72f);
   float radius=Mathf.Max(.75f,temple-.17f*jaw-.095f*jaw*jaw);
   float plane=x/radius;
   float ridge=.052f*Mathf.Exp(-12*x*x-3*(y+.87f)*(y+.87f));
   float bias=.48f+ridge+.023f*jaw+.038f*Mathf.Sin(3.5f*(y+.13f))*Mathf.Exp(-3*x*x);
   float slope=.377f*plane+.087f*plane*plane*plane;
   float t=(cheekY-y)/depth;
   float line=Mathf.Abs(ax-cheekX-.26f*t)/width+t;
   float sd=Mathf.Min(Mathf.Min(t,1-t),1-line);
   float island=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.082f,.065f,sd));
   map[i]=new Color(Mathf.Clamp01(bias+slope),Mathf.Clamp01(bias-slope),map[i].b,island);
  }
  foreach(var s in strokes){
   float r=s.radius*size/7;
   Vector2 c=(s.center/7+Vector2.one*.5f)*size-Vector2.one*.5f;
   for(int y=Mathf.Max(0,Mathf.FloorToInt(c.y-r));y<=Mathf.Min(size-1,c.y+r);y++)
    for(int x=Mathf.Max(0,Mathf.FloorToInt(c.x-r));x<=Mathf.Min(size-1,c.x+r);x++){
     float d=(new Vector2(x,y)-c).magnitude/r;
     int k=y*size+x;
     map[k][s.channel]=Mathf.Clamp01(map[k][s.channel]+s.amount*Mathf.SmoothStep(1,0,d));
    }
  }
 }
}
