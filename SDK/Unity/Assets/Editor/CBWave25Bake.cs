using UnityEngine;
using UnityEditor;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Object=UnityEngine.Object;

// Wave 2.5. Offline atlas authoring; neither the mesh nor source textures are changed.
public static class CBWave25Bake {
 public const int Face=1,Skin=2,Hair=3,Cloth=4,Metal=5;
 public static Texture2D Save(string kind,Color32[] pix,int w,int h,bool mip){
  var image=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
  byte[] bytes;
  try{image.SetPixels32(pix);image.Apply();bytes=image.EncodeToPNG();}
  finally{Object.DestroyImmediate(image);}
  const string folder="Assets/CBGenerated/Wave25/";
  Directory.CreateDirectory(folder);
  string path=folder+kind+"-"+Hash128.Compute(bytes)+".png";
  if(!File.Exists(path))File.WriteAllBytes(path,bytes);
  else if(!File.ReadAllBytes(path).SequenceEqual(bytes))throw new InvalidDataException("缓存已被修改 "+path);
  if(!AssetDatabase.LoadAssetAtPath<Texture2D>(path))
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
  var imp=(TextureImporter)AssetImporter.GetAtPath(path);
  if(imp.sRGBTexture||imp.mipmapEnabled!=mip||imp.textureCompression!=TextureImporterCompression.Uncompressed||
     imp.alphaIsTransparency||imp.wrapMode!=TextureWrapMode.Clamp||imp.filterMode!=FilterMode.Bilinear||imp.npotScale!=TextureImporterNPOTScale.None){
   imp.sRGBTexture=false;imp.mipmapEnabled=mip;imp.npotScale=TextureImporterNPOTScale.None;
   imp.textureCompression=TextureImporterCompression.Uncompressed;imp.alphaIsTransparency=false;
   imp.wrapMode=TextureWrapMode.Clamp;imp.filterMode=FilterMode.Bilinear;imp.SaveAndReimport();
  }
  return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
 }
 static float Smooth(float x,float a,float b){return Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));}
 static float Blob(float x,float y,float width=.22f){return 1-Smooth(Mathf.Sqrt(x*x+y*y),1-width,1+width);}
 public static Vector4 Anchor(SkinnedMeshRenderer sm,Vector4 manual){
  if(manual.w>.0001f)return manual;
  var bones=sm.bones;var bind=sm.sharedMesh.bindposes;
  foreach(var pair in new[]{"eye_l|eye_r","L_eye|R_eye","LeftEye|RightEye","Eye.L|Eye.R","左目|右目"}){
   var names=pair.Split('|');
   int a=Array.FindIndex(bones,b=>b&&b.name==names[0]),b1=Array.FindIndex(bones,b=>b&&b.name==names[1]);
   if(a<0||b1<0||a>=bind.Length||b1>=bind.Length)continue;
   var l=bind[a].inverse.MultiplyPoint3x4(Vector3.zero);var r=bind[b1].inverse.MultiplyPoint3x4(Vector3.zero);
   Vector4 v=(l+r)*.5f;v.w=Vector3.Distance(l,r)*.5f;
   if(v.w>.0001f)return v;
  }
  throw new InvalidDataException("请先填写面部光影的双眼中点和半眼距，未改动原图。");
 }
 // Generic barycentric rasterizer also used for the projected hair depth.
 internal delegate void Pixel(int index,int a,int b,int c,float u,float v,float w);
 internal static void Raster(Vector2[] uv,int[] idx,int size,Pixel write){
  for(int k=0;k<idx.Length;k+=3){
   int a=idx[k],b=idx[k+1],c=idx[k+2];
   var p=uv[a]*size;var s=uv[b]*size-p;var t=uv[c]*size-p;
   float area=s.x*t.y-s.y*t.x;
   if(Mathf.Abs(area)<1e-7f)continue;
   var low=Vector2.Min(p,Vector2.Min(p+s,p+t));var high=Vector2.Max(p,Vector2.Max(p+s,p+t));
   for(int y=Mathf.Max(0,(int)low.y);y<size&&y<=high.y;y++)
   for(int x=Mathf.Max(0,(int)low.x);x<size&&x<=high.x;x++){
    float dx=x+.5f-p.x,dy=y+.5f-p.y;
    float v=(dx*t.y-dy*t.x)/area,w=(dy*s.x-dx*s.y)/area,u=1-v-w;
    if(Mathf.Min(u,Mathf.Min(v,w))>=-.00001f)write(y*size+x,a,b,c,u,v,w);
   }
  }
 }
 sealed class Shadow {
  const int N=384;
  readonly float[] depth=new float[N*N];
  readonly Vector3 l,x,y;
  Vector2 UV(Vector3 p)=>new Vector2(.5f+Vector3.Dot(p,x)/7,.5f+Vector3.Dot(p,y)/7);
  public Shadow(Vector3[] pos,int[] hair,Vector3 key){
   l=key.normalized;x=Vector3.Cross(Vector3.up,l).normalized;y=Vector3.Cross(l,x);
   for(int j=0;j<depth.Length;j++)depth[j]=-100;
   var uv=new Vector2[pos.Length];var z=new float[pos.Length];
   foreach(int j in hair){uv[j]=UV(pos[j]);z[j]=Vector3.Dot(pos[j],l);}
   Raster(uv,hair,N,(i,a,b,c,u,v,w)=>depth[i]=Mathf.Max(depth[i],z[a]*u+z[b]*v+z[c]*w));
  }
  public float Query(Vector3 p,bool contact){
   var q=UV(p)*N;float z=Vector3.Dot(p,l),sum=0;
   for(int j=-2;j<=2;j++)for(int k=-2;k<=2;k++){
    int a=(int)q.x+j,b=(int)q.y+k;
    if(a<0||b<0||a>=N||b>=N)continue;
    float d=depth[b*N+a]-z;
    sum+=Smooth(d,.008f,.055f)*(1-Smooth(d,contact?.09f:.64f,contact?.36f:1.32f));
   }
   return sum*.04f;
  }
 }
 public sealed class Maps {public Texture2D field,fringe,control;}
 public static Maps Make(Mesh mesh,int slot,int zone,Vector4 anchor,float nose,int[] bangs,int size=512,bool projected=false){
  if(!mesh||!mesh.isReadable||slot<0||slot>=mesh.subMeshCount||zone<1||zone>5||size<64||size>1024)
   throw new InvalidDataException("请检查网格可读性、材质分区和烘焙尺寸");
  var pos=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var ids=mesh.GetTriangles(slot);
  if(ids.Length<3||uv.Length!=pos.Length||normals.Length!=pos.Length)throw new InvalidDataException("缺少 UV0、法线或三角形");
  bool face=zone==Face;
  if(face&&anchor.w<.0001f)throw new InvalidDataException("无有效眼距");
  float min=float.PositiveInfinity,max=float.NegativeInfinity;
  foreach(int v in ids){
   if(uv[v].x<-.001f||uv[v].y<-.001f||uv[v].x>1.001f||uv[v].y>1.001f)
    throw new InvalidDataException("跨象限 UV，请手动提供控制图。槽位 "+slot);
   min=Mathf.Min(min,pos[v].y);max=Mathf.Max(max,pos[v].y);
  }
  Shadow[] shadow=null;
  if(face){
   for(int v=0;v<pos.Length;v++)pos[v]=(pos[v]-(Vector3)anchor)/anchor.w;
   if(bangs!=null&&bangs.Length>0){
    if(bangs.Any(j=>j<0||j==slot||j>=mesh.subMeshCount))throw new InvalidDataException("刘海投影源槽位无效");
    var indices=bangs.Distinct().SelectMany(j=>mesh.GetTriangles(j)).ToArray();
    shadow=new[]{new Vector3(-.94f,.75f,.63f),new Vector3(.94f,.75f,.63f),new Vector3(0,.7f,1),new Vector3(0,.36f,1)}
     .Select(l=>new Shadow(pos,indices,l)).ToArray();
   }
  }
  // Projected face charts can contain mouth and eyelid geometry at the same xy.
  // Resolve the forward surface before threshold validation; authored UVs still use the strict overlap guard.
  float[] nearest=null;
  if(face&&projected){
   nearest=Enumerable.Repeat(float.NegativeInfinity,size*size).ToArray();
   Raster(uv,ids,size,(q,i,j,k,u,v,w)=>nearest[q]=Mathf.Max(nearest[q],pos[i].z*u+pos[j].z*v+pos[k].z*w));
  }
  int count=0,overlap=0,nosePixels=0,cheekPixels=0;
  var valid=new bool[size*size];var map=new Color32[valid.Length];var hair=new Color32[valid.Length];
  var hits=new int[valid.Length];var sum=new Color[valid.Length];
  Raster(uv,ids,size,(i,a,b,c,u,v,w)=>{
   Vector3 n=(normals[a]*u+normals[b]*v+normals[c]*w).normalized;
   Vector3 p=pos[a]*u+pos[b]*v+pos[c]*w;
   if(face){
    if(nearest!=null&&p.z<nearest[i]-.00001f)return;
    float threshold=Mathf.Clamp(.5f+.32f*Mathf.Atan2(n.x,Mathf.Max(.18f,n.z))/Mathf.PI+.24f*p.x/2.65f,.07f,.93f);
    if(valid[i]){if(Mathf.Abs(map[i].r/255f-threshold)>.105f)overlap++;return;}
    float x=Mathf.Abs(p.x),dy=(p.y-nose-.066f)/.197f;
    float front=Smooth(p.z,.14f,.58f);
    float width=Mathf.Lerp(.164f,.074f,Mathf.InverseLerp(-.42f,1,dy));
    float tip=front*Blob(x/width,dy);
    float h=(p.y+.64f)/.108f,r=(x-1.41f)/.077f+.17f*h;
    float cheek=front*Blob(r,h,.33f)*(1-Blob(r-.39f,h+.14f,.31f));
    if(tip>.25f)nosePixels++;if(cheek>.12f)cheekPixels++;
    map[i]=new Color(threshold,1-threshold,tip,cheek);
    if(shadow!=null&&p.y>-.19f&&p.z>0&&x<2.48f)
     hair[i]=new Color(shadow[0].Query(p,false),shadow[1].Query(p,false),shadow[2].Query(p,false),shadow[3].Query(p,true));
   }else{
    float t=Mathf.InverseLerp(min,max,p.y);
    float smooth=Mathf.Clamp01((normals[a]*u+normals[b]*v+normals[c]*w).magnitude);
    float vis=Mathf.Clamp01(.76f+.20f*n.y+.24f*smooth);
    float spec=zone==Hair?.72f+.28f*Mathf.Sin(t*Mathf.PI):zone==Metal?1:zone==Skin?.72f:.58f+.29f*smooth;
    sum[i]+=new Color(t,vis,spec,.67f+.33f*smooth);hits[i]++;
   }
   if(!valid[i]){count++;valid[i]=true;}
  });
  if(count<16||overlap>.025f*count)throw new InvalidDataException("UV 覆盖不足或左右区域重叠，保留旧图。槽位 "+slot);
  if(face&&(nosePixels<4||cheekPixels<4))throw new InvalidDataException("请检查眼距、鼻高或网格朝向，未找到有效鼻尖和脸颊。");
  for(int i=0;i<hits.Length;i++)if(hits[i]>0)map[i]=sum[i]/hits[i];
  for(int step=0;step<4;step++){
   var next=(bool[])valid.Clone();
   for(int i=0;i<valid.Length;i++)if(!valid[i]){
    int j=i%size>0&&valid[i-1]?i-1:i%size<size-1&&valid[i+1]?i+1:i>=size&&valid[i-size]?i-size:i+size<valid.Length&&valid[i+size]?i+size:-1;
    if(j>=0){map[i]=map[j];hair[i]=hair[j];next[i]=true;}
   }
   valid=next;
  }
  for(int i=0;i<map.Length;i++)if(!valid[i])map[i]=face?new Color32(128,128,0,0):new Color32(128,255,255,255);
  var result=new Maps();
  if(face){
   result.field=Save("Face",map,size,size,true);
   if(shadow!=null){
    if(!hair.Any(q=>q.r+q.g+q.b+q.a>0))throw new InvalidDataException("所选刘海没有覆盖脸部，请检查投影源");
    result.fringe=Save("Bangs",hair,size,size,true);
   }
  }else result.control=Save("Region",map,size,size,true);
  Debug.Log($"WAVE25 bake slot={slot} zone={zone} pixels={count} overlap={overlap} nose={nosePixels} cheek={cheekPixels}");
  return result;
 }
 // Values are linear data encoded at half gain. Day/night rows are separated.
 public static Color[] Warm()=>new[]{new Color(1,.87f,.83f),new Color(1,.89f,.84f),new Color(.85f,.79f,.98f),new Color(.79f,.86f,.985f),new Color(.75f,.79f,.92f)};
 public static Color[] Cool()=>new[]{new Color(.92f,.85f,.94f),new Color(.91f,.86f,.98f),new Color(.76f,.80f,1f),new Color(.77f,.83f,1),new Color(.71f,.78f,1)};
 public static Texture2D Ramp(Color[] day=null,Color[] night=null){
  var warm=day??Warm();
  var cool=night??Cool();
  if(warm.Length!=5||cool.Length!=5)throw new InvalidDataException("需要五个明暗分区");
  var data=new Color32[256*10];
  for(int j=0;j<10;j++)for(int i=0;i<256;i++){
   float x=i/255f;int row=j%5;bool sun=j>=5;
   float t=.32f*x+.48f*Smooth(x,.22f,.56f)+.20f*Smooth(x,.54f,.88f);
   var light=sun?new Color(1.033f,1.008f,.99f):new Color(.962f,.99f,1.04f);
   if(row==4)t=.72f*t+.28f*Smooth(x,.6f,.68f);
   Color c=Color.Lerp((sun?warm:cool)[row],light,t)*.5f;
   c.a=1;data[j*256+i]=c;
  }
  return Save("Ramp",data,256,10,false);
 }
 public static Texture2D Lut(float contrast=1.04f,float warmth=.035f,float saturation=1.035f){
  var data=new Color32[4096];
  for(int b=0;b<16;b++)for(int g=0;g<16;g++)for(int r=0;r<16;r++){
   var v=new Vector3(r,g,b)/15f;
   float y=Vector3.Dot(v,new Vector3(.24f,.67f,.09f));
   var rgb=Vector3.one*y+(v-Vector3.one*y)*saturation;
   rgb+=(Vector3.one*((y-.5f)*(contrast-1))+new Vector3(.92f,.14f,-.53f)*warmth*(y-.32f))*4*y*(1-y);
   data[g*256+b*16+r]=new Color(rgb.x,rgb.y,rgb.z,1);
  }
  return Save("Color",data,256,16,false);
 }
 public static void Assign(Material m,int zone,Texture2D control,Texture2D fringe,Texture2D ramp,Texture2D lut,bool faceData,Vector4 mix,Vector4 art){
  if(!m.HasProperty("_CB25Layout"))throw new InvalidDataException("请重新编译鸣潮 2.5 材质 "+m.name);
  void Validate(Texture2D t,int h){
   if(!t)return;
   if(t.isDataSRGB || (h>0&&(t.width!=256||t.height!=h||t.mipmapCount!=1||t.filterMode!=FilterMode.Bilinear)))
    throw new InvalidDataException("请使用线性控制图。色带 256×10、调色 256×16，关闭 mip 且双线性采样。"+t.name);
  }
  Validate(control,0);Validate(fringe,0);Validate(ramp,10);Validate(lut,16);
  if(!ramp)mix.x=0;if(!lut)mix.y=0;
  if(zone!=Face||!fringe){mix.z=0;mix.w=0;}
  m.SetVector("_CB25Layout",new Vector4(1,zone==Face?(fringe?2:faceData?1:0):0,control?1:0,zone));
  m.SetVector("_CB25Mix",mix);m.SetVector("_CB25Art",art);
  m.SetTexture("_CB25Control",control);m.SetTexture("_CB25Shadow",fringe);
  m.SetTexture("_CB25Ramp",ramp);m.SetTexture("_CB25LUT",lut);
 }
}
