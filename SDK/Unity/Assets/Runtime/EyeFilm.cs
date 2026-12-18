using System;
using UnityEngine;
using Object=UnityEngine.Object;
namespace com.volcano.characterbridge {
// Filter only a dedicated material instance, never an atlas shared by the face.
// UV windows come from the actual indexed iris geometry, independently per side.
internal sealed class EyeFilm : IDisposable {
 static int allocated;
 const int MaxPixels=12*1024*1024;
 readonly Texture source;
 readonly Vector4 left,right;
 Material filter;
 RenderTexture buffer;
 Vector4 spec,tone,light,depth;
 float remaining;
 public bool Focused=>left.z>0||right.z>0;
 // A single material can contain both the iris and much smaller pupil/glint
 // islands on an unrelated part of the atlas. Use the dominant connected
 // front-facing area of each eye, never the rectangle spanning its accessories.
 static int[] PrimaryIslands(int[] tris,Vector3[] pos){
  if(tris.Length<6||tris.Length>90000||tris.Length%3!=0)return tris;
  var parent=new System.Collections.Generic.Dictionary<int,int>();
  int Root(int i){
   if(!parent.ContainsKey(i)){parent.Add(i,i);return i;}
   while(i!=parent[i]){parent[i]=parent[parent[i]];i=parent[i];}
   return i;
  }
  for(int i=0;i<tris.Length;i+=3){
   int a=Root(tris[i]);
   parent[Root(tris[i+1])]=a;parent[Root(tris[i+2])]=a;
  }
  var areas=new System.Collections.Generic.Dictionary<int,float>();
  float leftSum=0,rightSum=0,maxA=0,maxB=0;
  int left=-1,right=-1;
  for(int i=0;i<tris.Length;i+=3){
   var a=pos[tris[i]];var b=pos[tris[i+1]];var c=pos[tris[i+2]];
   float area=Mathf.Abs(Vector3.Cross(b-a,c-a).z);
   int key=Root(tris[i]);
   areas.TryGetValue(key,out float sum);areas[key]=sum+area;
   if(a.x+b.x+c.x<0)leftSum+=area;else rightSum+=area;
  }
  foreach(var row in areas){
   if(pos[row.Key].x<0){if(row.Value>maxA){maxA=row.Value;left=row.Key;}}
   else if(row.Value>maxB){maxB=row.Value;right=row.Key;}
  }
  if(areas.Count<=2||left<0||right<0||maxA<.53f*leftSum||maxB<.53f*rightSum)return tris;
  return Array.FindAll(tris,i=>Root(i)==left||Root(i)==right);
 }
 public EyeFilm(Texture texture,Mesh mesh,int slot,bool iris){
  source=texture;
  if(!iris||!mesh.isReadable||!texture)return;
  var uv=mesh.uv;if(uv.Length!=mesh.vertexCount)return;
  var positions=mesh.vertices;
  Vector2 a=Vector2.one,b=Vector2.zero,c=a,d=b;
  foreach(int i in PrimaryIslands(mesh.GetIndices(slot),positions)){
   var v=uv[i];
   if(!(v.x>=-.002f&&v.x<=1.002f&&v.y>=-.002f&&v.y<=1.002f))return;
   if(positions[i].x<0){a=Vector2.Min(a,v);b=Vector2.Max(b,v);}
   else{c=Vector2.Min(c,v);d=Vector2.Max(d,v);}
  }
  Vector4 Window(Vector2 min,Vector2 max){
   var mid=(min+max)*.5f;var width=max-min;
   if(width.x*texture.width<18||width.y*texture.height<18)return Vector4.zero;
   return new Vector4(mid.x,mid.y,2/width.x,2/width.y);
  }
  left=Window(a,b);right=Window(c,d);
  if(left.z>0&&right.z>0){
   // Mirrored UVs may occupy the very same island. Reject ambiguous overlap.
   var overlap=Vector2.Min(b,d)-Vector2.Max(a,c);
   if(overlap.x>0&&overlap.y>0){
    var union=Vector2.Max(b,d)-Vector2.Min(a,c);
    float fraction=(overlap.x*overlap.y)/(union.x*union.y);
    if(fraction>.9f){left=Window(Vector2.Min(a,c),Vector2.Max(b,d));right=Vector4.zero;}
    else if(fraction>.45f&&Mathf.Abs(b.y-d.y)<.005f&&Mathf.Abs(a.y-c.y)<.005f){
     // Some shared outlines contain duplicate vertices in one half. Keep
     // only the common island if the two rectangles have the same edge.
     if(Mathf.Min(Mathf.Abs(b.x-d.x),Mathf.Abs(a.x-c.x))<.005f){
      left=Window(Vector2.Max(a,c),Vector2.Min(b,d));right=Vector4.zero;
     }else left=right=Vector4.zero;
    }else left=right=Vector4.zero;
   }
  }
 }
 public Texture Update(float dt,Vector4 shine,Vector4 color,Vector4 lamp,Vector4 optics){
  var shader=EyeDriver.Filter;
  if(!shader||!source||source.width>2048||source.height>2048)return source;
  if(!Focused){color.y=0;shine=Vector4.zero;optics=Vector4.zero;}
  if(color.x==1&&color.y==0&&shine.z==0&&shine.w==0&&optics==Vector4.zero){Dispose();return source;}
  remaining-=dt;
  bool valid=buffer&&buffer.IsCreated();
  if(valid&&tone.x==color.x&&depth==optics){
   if(remaining>0||((tone-color).sqrMagnitude<.000025f&&(spec-shine).sqrMagnitude<.00015f&&(light-lamp).sqrMagnitude<.0002f))return buffer;
  }
  if(!buffer){
   int pixels=source.width*source.height;
   if(allocated+pixels>MaxPixels)return source;
   buffer=new RenderTexture(source.width,source.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default){
    name="CB.EyeFilm",hideFlags=HideFlags.HideAndDontSave,useMipMap=source.mipmapCount>1,
    autoGenerateMips=true,filterMode=source.filterMode,wrapMode=source.wrapMode,anisoLevel=source.anisoLevel};
   allocated+=pixels;
   filter=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
   filter.SetVector("_EyeRectA",left);filter.SetVector("_EyeRectB",right);
  }
  var previous=RenderTexture.active;bool gamma=GL.sRGBWrite;
  try{
   if(!buffer.IsCreated()&&!buffer.Create()){Dispose();return source;}
   GL.sRGBWrite=buffer.sRGB;
   filter.SetVector("_EyeDepth",optics);depth=optics;
   filter.SetVector("_EyeTone",color);filter.SetVector("_EyeSpec",shine);filter.SetVector("_EyeLight",lamp);
   Graphics.Blit(source,buffer,filter,0);
   tone=color;spec=shine;light=lamp;remaining=.055f;
   return buffer;
  }finally{RenderTexture.active=previous;GL.sRGBWrite=gamma;}
 }
 public void Dispose(){
  if(buffer){allocated-=buffer.width*buffer.height;buffer.Release();EyeDriver.Free(buffer);buffer=null;}
  if(filter){EyeDriver.Free(filter);filter=null;}
 }
}
}
