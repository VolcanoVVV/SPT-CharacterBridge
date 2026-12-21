using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Look=CBStyleProfile.Look;
using Slot=CBStyleProfile.Slot;
using Region=CBEndfield.Region;
using com.volcano.characterbridge;

// Authoring adapter. Data maps are linear and independent from the painted maps.
public static class EF25Studio {
 public enum Finish { [InspectorName("自动 / 原材质图")] Atlas, [InspectorName("织物")] Cloth, [InspectorName("皮革")] Leather,
  [InspectorName("金属")] Metal,[InspectorName("塑料")] Polymer,[InspectorName("丝袜")] Hosiery,[InspectorName("丝绸")] Satin,
  [InspectorName("橡胶")] Rubber,[InspectorName("绒毛")] Fur,[InspectorName("透明 / 保留原通道")] Transparent,[InspectorName("自发光")] Emission }
 public const string Props=@"
  [HideInInspector] _EF25Layout (""区域、材质、控制图、刘海"",Vector)=(0,0,0,0)
  _EF25Tune (""总混合、皮肤、头发、表面"",Vector)=(1,.87,.84,.82)
  _EF25Look (""虹膜、调色、透光、发影"",Vector)=(.82,.56,.9,.86)
  _EF25ChartST (""控制图 UV 缩放偏移"",Vector)=(1,1,0,0)
  _EF25Anchor (""眼线与半眼距"",Vector)=(0,0,0,0)
  [NoScaleOffset] _EF25Chart (""表面控制图"",2D)=""gray""{}
  [NoScaleOffset] _EF25Cast (""方向接触图"",2D)=""black""{}
  [NoScaleOffset] _EF25Silk (""双层发丝反光"",2D)=""black""{}
  [NoScaleOffset] _EF25Color (""终末地调色表"",2D)=""gray""{}
";
 public static bool Active(Look v)=>v!=null&&v.ef25&&CBGameShader.Key(v)=="Endfield";
 public static Finish Suggest(Slot s){
  if(s.efFinish!=Finish.Atlas)return s.efFinish;
  var r=CBEndfield.Classify(s);
  if(r==Region.Metal)return Finish.Metal;
  if(r==Region.Fur)return Finish.Fur;
  if(r!=Region.Cloth||s.packed)return Finish.Atlas;
  string n=(s.name??"").ToLowerInvariant();
  bool Has(params string[] keys)=>keys.Any(n.Contains);
  if(Has("stocking","tights","丝袜","裤袜"))return Finish.Hosiery;
  if(Has("silk","satin","绸缎","丝绸"))return Finish.Satin;
  if(Has("leather","皮革"))return Finish.Leather;
  if(Has("rubber","橡胶"))return Finish.Rubber;
  if(Has("plastic","塑料"))return Finish.Polymer;
  if(Has("glass","透明","薄纱"))return Finish.Transparent;
  if(Has("emiss","发光"))return Finish.Emission;
  return Finish.Atlas;
 }
 public static Vector4 Anchor(SkinnedMeshRenderer sm,Slot[] slots,Vector4 manual){
  if(float.IsNaN(manual.sqrMagnitude)||float.IsInfinity(manual.sqrMagnitude)||manual.w<0)throw new InvalidDataException("眼距或眼线无效");
  if(manual.w>.0001f)return manual;
  var mesh=sm.sharedMesh;
  var v=mesh.vertices;
  // The iris midpoint also works when the model has only expression meshes.
  for(int i=0;i<slots.Length;i++)if(CBEndfield.Classify(slots[i])==Region.Iris){
   var ids=mesh.GetTriangles(i);if(ids.Length<6)continue;
   float mid=.5f*(ids.Min(j=>v[j].x)+ids.Max(j=>v[j].x));
   var sides=new Bounds[2];var count=new int[2];
   foreach(int j in ids){int s=v[j].x<mid?0:1;if(count[s]++==0)sides[s]=new Bounds(v[j],Vector3.zero);else sides[s].Encapsulate(v[j]);}
   Vector4 p=(sides[0].center+sides[1].center)*.5f;
   p.w=(sides[1].center.x-sides[0].center.x)*.5f;
   if(p.w<.012f||p.w>.065f||Mathf.Abs(sides[1].center.y-sides[0].center.y)>.3f*p.w||
      sides.Any(b=>b.size.x>1.4f*p.w||b.size.y>1.6f*p.w))continue;
   // Iris surfaces lie in front of the rotation centre. Back up by one eye radius in head scale.
   p.z-=p.w;
   return p;
  }
  return CBWave25Bake.Anchor(sm,Vector4.zero);
 }
 public static void Tables(Look v){
  var pixels=new Color32[256*32];
  for(int i=0;i<pixels.Length;i++){
   float root=(i>>8)/31f,t=(i%256)/127.5f-1;
   float Bell(float x,float w)=>Mathf.Exp(-x*x/(w*w));
   pixels[i]=new Color(Bell(t+.12f-.065f*root,.077f),Bell(t-.16f,.218f),Bell(t+.25f,.41f),1);
  }
  v.efSilk=CBWave25Bake.Save("EF25Silk",pixels,256,32,false);
  v.efColor=CBWave25Bake.Lut(v.efLutTuning.x,v.efLutTuning.y,v.efLutTuning.z);
 }
 static Texture2D Fibres(Mesh mesh,int slot,int size){
  var v=mesh.vertices;var n=mesh.normals;var t=mesh.tangents;var uv=mesh.uv;
  var ids=mesh.GetTriangles(slot);
  if(t.Length!=v.Length||n.Length!=v.Length||uv.Length!=v.Length||ids.Length<3)throw new InvalidDataException("发束缺少切线、UV 或法线");
  float top=ids.Max(j=>v[j].y),bottom=ids.Min(j=>v[j].y);
  if(ids.Any(j=>uv[j].x<-.001f||uv[j].x>1.001f||uv[j].y<-.001f||uv[j].y>1.001f))throw new InvalidDataException("跨区发束 UV，保留旧图");
  var pixels=new Color32[size*size];var acc=new Vector4[pixels.Length];var hits=new int[pixels.Length];
  var data=new Vector4[v.Length];
  foreach(var j in ids){
   Vector3 tan=t[j],b=Vector3.Cross(n[j],tan)*t[j].w;
   Vector2 dir=new Vector2(-tan.y,-b.y);
   if(dir.sqrMagnitude<.055f)dir=new Vector2(0,1);else dir.Normalize();
   if(dir.y<0)dir=-dir;
   data[j]=new Vector4(dir.x,dir.y,Mathf.InverseLerp(bottom,top,v[j].y),Mathf.Clamp01(.8f+.2f*n[j].y));
  }
  CBWave25Bake.Raster(uv,ids,size,(q,i,j,k,x,y,z)=>{acc[q]+=data[i]*x+data[j]*y+data[k]*z;hits[q]++;});
  if(hits.Count(a=>a>0)<16)throw new InvalidDataException("发束覆盖不足");
  for(int i=0;i<acc.Length;i++){
   var a=hits[i]==0?new Vector4(0,1,.5f,1):acc[i]/hits[i];
   pixels[i]=new Color(.5f+.5f*a.x,.5f+.5f*a.y,a.z,a.w);
  }
  return CBWave25Bake.Save("EF25Flow",pixels,size,size,true);
 }
 // Estimate local thickness by the shortest valid span of three orthographic depth slabs.
 // Bake once from the selected skin only so clothing cannot inflate fingers or ears.
 static Texture2D Thickness(Mesh mesh,int slot,int size){
  int[] ids=mesh.GetTriangles(slot);var v=mesh.vertices;var uv=mesh.uv;
  if(ids.Length<3||uv.Length!=v.Length||ids.Any(j=>uv[j].x<0||uv[j].x>1||uv[j].y<0||uv[j].y>1))
   throw new InvalidDataException("皮肤 UV 缺失或超出范围");
  int[] indices=ids.Distinct().ToArray();
  const int N=512;
  var span=Enumerable.Repeat(float.MaxValue,v.Length).ToArray();
  for(int axis=0;axis<3;axis++){
   var lo=Enumerable.Repeat(float.MaxValue,N*N).ToArray();
   var hi=Enumerable.Repeat(float.MinValue,N*N).ToArray();
   int r=(axis+1)%3,t=(axis+2)%3;
   float xmin=indices.Min(i=>v[i][r]),xmax=indices.Max(i=>v[i][r]),ymin=indices.Min(i=>v[i][t]),ymax=indices.Max(i=>v[i][t]);
   if(xmax-xmin<.002f||ymax-ymin<.002f)continue;
   var xy=new Vector2[v.Length];
   foreach(int i in indices)xy[i]=new Vector2(Mathf.InverseLerp(xmin,xmax,v[i][r]),Mathf.InverseLerp(ymin,ymax,v[i][t]));
   CBWave25Bake.Raster(xy,ids,N,(q,i,j,k,a,b,c)=>{
    float z=v[i][axis]*a+v[j][axis]*b+v[k][axis]*c;
    lo[q]=Mathf.Min(lo[q],z);hi[q]=Mathf.Max(hi[q],z);
   });
   foreach(int j in indices){
    int ix=Mathf.Clamp((int)(xy[j].x*N),1,N-2),iy=Mathf.Clamp((int)(xy[j].y*N),1,N-2);
    float depth=0;
    for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
     int q=(iy+y)*N+ix+x;
     depth=Mathf.Max(depth,hi[q]-lo[q]);
    }
    if(depth>.001f)span[j]=Mathf.Min(span[j],depth);
   }
  }
  var thin=new float[v.Length];
  foreach(int j in indices)thin[j]=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.009f,.064f,span[j]));
  var pixels=Enumerable.Repeat(new Color32(128,255,128,0),size*size).ToArray();
  int count=0;
  CBWave25Bake.Raster(uv,ids,size,(q,i,j,k,a,b,c)=>{
   byte d=(byte)Mathf.RoundToInt(Mathf.Clamp01(thin[i]*a+thin[j]*b+thin[k]*c)*255);
   if(d>pixels[q].a)pixels[q].a=d;
   count++;
  });
  if(count<16)throw new InvalidDataException("皮肤投影不足");
  return CBWave25Bake.Save("EF25Skin",pixels,size,size,true);
 }
 public static void Bake(SkinnedMeshRenderer sm,CBStyleProfile p,int index){
  var v=p.style;var s=p.slots[index];var r=CBEndfield.Classify(s);
  var mesh=sm.sharedMesh;
  if(!mesh||!mesh.isReadable||mesh.subMeshCount!=p.slots.Length)throw new InvalidDataException("槽数不符或网格不可读");
  if(r==Region.Detail||r==Region.Iris||r==Region.Glint||s.efSkip)return;
  if(r==Region.Skin){s.efChart=Thickness(mesh,index,512);s.efProjected=false;s.efChartST=new Vector4(1,1,0,0);return;}
  if(r==Region.Face){
   var anchor=Anchor(sm,p.slots,v.efAnchor);
   var hair=Enumerable.Range(0,p.slots.Length).Where(j=>p.slots[j].efBangs&&!p.slots[j].efSkip&&CBEndfield.Classify(p.slots[j])==Region.Hair).ToArray();
   // Project in bind space to keep left and right distinct even with mirrored facial UVs.
   var tmp=UnityEngine.Object.Instantiate(mesh);
   try{
    var verts=tmp.vertices;
    var uv=verts.Select(pos=>new Vector2(.5f+(pos.x-anchor.x)/(6*anchor.w),.5f+(pos.y-anchor.y)/(6*anchor.w))).ToArray();
    tmp.uv=uv;
    var tri=tmp.GetTriangles(index);var front=new List<int>();
    for(int j=0;j<tri.Length;j+=3){
     bool ok=true;
     for(int q=0;q<3;q++){int t=tri[j+q];var u=uv[t];if(u.x<0||u.x>1||u.y<0||u.y>1||verts[t].z<anchor.z-.38f*anchor.w)ok=false;}
     if(ok){front.Add(tri[j]);front.Add(tri[j+1]);front.Add(tri[j+2]);}
    }
    tmp.SetTriangles(front,index,false);
    var maps=CBWave25Bake.Make(tmp,index,1,anchor,v.efNose,hair,512,true);
    v.efAnchor=anchor;s.efChart=maps.field;s.efCast=maps.fringe;s.efProjected=true;
   }finally{UnityEngine.Object.DestroyImmediate(tmp);}
  }else if(r==Region.Hair||r==Region.Fur||s.efFinish==Finish.Fur){s.efChart=Fibres(mesh,index,512);s.efProjected=false;s.efChartST=new Vector4(1,1,0,0);}
  else {
   var uv=mesh.uv;var tris=mesh.GetTriangles(index);
   if(uv.Length!=mesh.vertexCount||tris.Length<3)throw new InvalidDataException("缺少 UV 或三角形");
   Vector2 min=uv[tris[0]],max=min;
   foreach(var t in tris){min=Vector2.Min(min,uv[t]);max=Vector2.Max(max,uv[t]);}
   var offset=new Vector2(Mathf.Floor(min.x+.0001f),Mathf.Floor(min.y+.0001f));
   var size=new Vector2(Mathf.Max(1,Mathf.Ceil(max.x-.0001f)-offset.x),Mathf.Max(1,Mathf.Ceil(max.y-.0001f)-offset.y));
   if(size.x>4||size.y>4)throw new InvalidDataException("跨越四个以上图块，请提供独立控制图");
   var tmp=UnityEngine.Object.Instantiate(mesh);
   try{
    tmp.uv=uv.Select(q=>new Vector2((q.x-offset.x)/size.x,(q.y-offset.y)/size.y)).ToArray();
    s.efChart=CBWave25Bake.Make(tmp,index,r==Region.Metal?5:4,Vector4.zero,0,null,size.x*size.y>1?512:256).control;
    s.efProjected=false;s.efChartST=new Vector4(1/size.x,1/size.y,-offset.x/size.x,-offset.y/size.y);
   }finally{UnityEngine.Object.DestroyImmediate(tmp);}
  }
 }
 public static void Assign(Material m,Look v,Slot s){
  var r=CBEndfield.Classify(s);var f=v.ef30?EF30Studio.Recommend(s):Suggest(s);
  bool keep=s.efSkip;
  if(!m.HasProperty("_EF25Layout"))throw new InvalidDataException("需重建 2.5 着色器");
  void Check(Texture2D t,int height){
   if(t&&(t.isDataSRGB||height>0&&(t.width!=256||t.height!=height||t.mipmapCount!=1||t.filterMode!=FilterMode.Bilinear)))
    throw new InvalidDataException("终末地控制图须线性导入，查找表使用双线性且无 mip。"+t.name);
  }
  Check(v.efSilk,32);Check(v.efColor,16);Check(s.efChart,0);Check(s.efCast,0);
  if(v.ef26){
   for(int j=0;j<4;j++)if(!(v.ef26Light[j]>=0&&v.ef26Light[j]<=1.5f))throw new InvalidDataException("终末地半写实参数应在 0 至 1.5 之间");
   if(!m.HasProperty("_EF26Light"))throw new InvalidDataException("请重建终末地 2.6 着色器");
   m.SetVector("_EF26Light",v.ef26Light);
   if(v.ef27){
    for(int j=0;j<4;j++)if(!(v.ef27Response[j]>=0&&v.ef27Response[j]<=1.5f))throw new InvalidDataException("2.7 参数范围 0 至 1.5");
    if(!m.HasProperty("_EF27Response"))throw new InvalidDataException("请重建终末地 2.7 着色器");
    m.SetVector("_EF27Response",v.ef27Response);
    if(v.ef28){
     for(int j=0;j<4;j++)if(!(v.ef28Skin[j]>=0&&v.ef28Skin[j]<=1.5f))throw new InvalidDataException("2.8 皮肤参数范围 0 至 1.5");
     if(!m.HasProperty("_EF28Skin"))throw new InvalidDataException("请重建终末地 2.8 着色器");
     m.SetVector("_EF28Skin",v.ef28Skin);
     if(v.ef30)EF30Studio.Assign(m,v,s);
    }
   }
  }
  var tune=v.efTune;var look=v.efLook;
  if(!v.efColor)look.y=0;if(!v.efSilk)tune.z=0;
  if(keep)tune.x=0;
  if(r==Region.Face&&v.efAnchor.w>0&&m.HasProperty("_CBWaveAnchor")&&m.GetVector("_CBWaveAnchor").w<=0)m.SetVector("_CBWaveAnchor",v.efAnchor);
  if(r==Region.Face&&!keep&&s.efProjected&&(!s.efChart||v.efAnchor.w<.0001f))throw new InvalidDataException("投影脸影缺少眼线锚点");
  m.SetVector("_EF25ChartST",s.efChartST.x>0&&s.efChartST.y>0?s.efChartST:new Vector4(1,1,0,0));
  m.SetVector("_EF25Layout",new Vector4(keep?0:f==Finish.Fur?8:(int)r,(int)f,s.efChart?s.efProjected?2:1:0,r==Region.Face&&s.efCast?1:0));
  m.SetVector("_EF25Tune",tune);m.SetVector("_EF25Look",look);m.SetVector("_EF25Anchor",v.efAnchor);
  m.SetTexture("_EF25Chart",s.efChart);m.SetTexture("_EF25Cast",s.efCast);
  m.SetTexture("_EF25Silk",v.efSilk);m.SetTexture("_EF25Color",v.efColor);
 }
 public static RoleControl[] Controls(int[] regions,int available){
  var list=new List<RoleControl>();
  var titles=new[]{"精修混合","皮肤散射","发丝光泽","表面反射","眼部层次","调色强度"};
  var names=new[]{"Mix","Skin","Hair","Surface","Iris","Grade"};
  var values=new[]{1f,.87f,.84f,.82f,.82f,.56f};
  for(int j=0;j<6;j++){
   var slots=Enumerable.Range(0,regions.Length).Where(i=>{
    int k=regions[i];if(k<=0||k==5||k==9)return false;
    return j==1?k==1||k==2:j==2?k==3||k==8:j==3?k==6||k==7:j==4?k==4:true;
   }).ToArray();
   for(int first=0;first<slots.Length&&list.Count<available;first+=32){
    string suffix=first==0?"":"_"+(first/32+1);
    list.Add(new RoleControl{id="ef25"+names[j]+suffix,name=titles[j]+suffix,group="终末地光影25",target="vector",property=j<4?"_EF25Tune":"_EF25Look",channel="xyzw"[j%4].ToString(),slot=slots[first],also=slots.Skip(first+1).Take(31).ToArray(),value=values[j],min=0,max=1,percent=true,description="仅调整终末地 2.5 新增层。精修混合归零仍保留光向修正。"});
   }
  }
  return list.ToArray();
 }
 // These serialized bits are bake prerequisites for one ABI, no longer release switches.
 public static void Enable43(Look v){
  v.ef25=v.ef26=v.ef27=v.ef28=v.ef30=v.ef31=v.ef40=v.ef41=v.ef42=v.ef43=true;
 }
 public static void Require43(Look v){
  if(!(v.ef25&&v.ef26&&v.ef27&&v.ef28&&v.ef30&&v.ef31&&v.ef40&&v.ef41&&v.ef42&&v.ef43))
   throw new InvalidDataException("终末地 4.2 及以前已停用。请在副本中升级至 4.3 并检查控制图。");
 }
 public static void Inspect(Look v){
  if(!v.ef43){
   if(!GUILayout.Button("升级草稿到 4.3 并复查贴图"))return;
   Enable43(v);
  }
  EF30Studio.Panel(v);EF40Maps.Panel(v);EF41Maps.Panel(v);
  if(v.ef43){
   if(v.rainModule==CBRenderModules.Rain.Recipe)v.efLegacyRain=!EditorGUILayout.Toggle("分材质雨水与浸染",!v.efLegacyRain);
   var labels=new[]{"银发提亮","发丝柔光","发梢透明","渐隐长度"};
   for(int j=0;j<4;j++)v.ef43Hair[j]=EditorGUILayout.Slider(labels[j],v.ef43Hair[j],0,1);
  }
  if(v.ef42){
   string[] labels42={"分区描边","发质与透光","投影与眼睑","绒毛轮廓"};
   for(int j=0;j<4;j++)v.ef42Mix[j]=EditorGUILayout.Slider(labels42[j],v.ef42Mix[j],0,1);
  }
  if(v.ef28){
   var labels=new[]{"漫反射扩散","肤色与关节","表面柔光","边缘透光"};
   for(int j=0;j<4;j++)v.ef28Skin[j]=EditorGUILayout.Slider(labels[j],v.ef28Skin[j],0,1.5f);
   EditorGUILayout.HelpBox("仅作用于脸和身体皮肤。蒙皮关节过渡需 Repack 后查看。",MessageType.Info);
  }
  if(v.ef27){
   var labels=new[]{"环境反射","近场遮蔽","发梢透光","皮肤层次"};
   for(int j=0;j<4;j++)v.ef27Response[j]=EditorGUILayout.Slider(labels[j],v.ef27Response[j],0,1.5f);
   EditorGUILayout.HelpBox("接触与发梢由 Repack 烘焙。改变遮挡材质、区域或网格后请重新构建。",MessageType.Info);
  }
  if(v.ef26){
   v.ef26Light.x=EditorGUILayout.Slider("深色密度",v.ef26Light.x,0,1.5f);
   v.ef26Light.y=EditorGUILayout.Slider("材质反射",v.ef26Light.y,0,1.5f);
   v.ef26Light.z=EditorGUILayout.Slider("轮廓光",v.ef26Light.z,0,1.5f);
   v.ef26Light.w=EditorGUILayout.Slider("明暗塑形",v.ef26Light.w,0,1.5f);
  }
  v.efAnchor=EditorGUILayout.Vector4Field("眼线 XYZ 与半眼距，W=0 自动",v.efAnchor);
  v.efNose=EditorGUILayout.Slider("鼻尖相对高度",v.efNose,-1.45f,-.12f);
  for(int i=0;i<4;i++){
   v.efTune[i]=EditorGUILayout.Slider(new[]{"精修混合","皮肤散射","发丝光泽","表面反射"}[i],v.efTune[i],0,1);
   v.efLook[i]=EditorGUILayout.Slider(new[]{"眼部层次","调色强度","薄处透光","刘海接触"}[i],v.efLook[i],0,1);
  }
  v.efLutTuning=EditorGUILayout.Vector3Field("对比度 / 冷暖 / 饱和度",v.efLutTuning);
  v.efSilk=(Texture2D)EditorGUILayout.ObjectField("发束反光 256×32",v.efSilk,typeof(Texture2D),false);
  v.efColor=(Texture2D)EditorGUILayout.ObjectField("调色表 256×16",v.efColor,typeof(Texture2D),false);
 }
 public static void InspectSlot(Slot s){
  s.efSkip=EditorGUILayout.Toggle("跳过 2.5 精修层",s.efSkip);
  if(s.efSkip)return;
  s.efFinish=(Finish)EditorGUILayout.EnumPopup("材质响应",s.efFinish);
  if(CBEndfield.Classify(s)==Region.Hair)s.efBangs=EditorGUILayout.Toggle("刘海投影源",s.efBangs);
  s.efChart=(Texture2D)EditorGUILayout.ObjectField("区域控制图",s.efChart,typeof(Texture2D),false);
  if(CBEndfield.Classify(s)==Region.Face){
   s.efProjected=EditorGUILayout.Toggle("使用绑定空间投影",s.efProjected);
   s.efCast=(Texture2D)EditorGUILayout.ObjectField("发影与接触图",s.efCast,typeof(Texture2D),false);
  }
 }
}
