using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using R=CBEndfield.Region;
using Slot=CBStyleProfile.Slot;
using Look=CBStyleProfile.Look;
using Finish=EF25Studio.Finish;

// This adapter is editor-only. The runtime sees a self-contained texture and constants.
public static class EF30Studio {
 const int W=128,H=32;
 static Texture2D table;
 // Integrate cosine irradiance over a curved cross section. X is N.L,
 // Y is angular spread. Store only the signed correction, zero at 128.
 // When fur shares the hair atlas, identify only disconnected locks whose
 // full chain runs to the pelvis through accessory bones. Hair extending
 // below the waist still belongs to the head. Uncertain regions stay hair.
 internal static void BindFibres(Mesh mesh,Transform[] bones,Material[] materials,CBStyleProfile p){
  if(!p||!p.style.ef31||!EF25Studio.Active(p.style))return;
  var uv=new List<Vector4>();mesh.GetUVs(7,uv);
  if(uv.Count!=mesh.vertexCount||mesh.subMeshCount!=materials.Length)return;
  var weights=mesh.boneWeights;if(weights.Length!=uv.Count)return;
  var aux=new bool[bones.Length];
  for(int k=0;k<bones.Length;k++){
   Transform b=bones[k];int depth=0;
   while(b&&b.name.StartsWith("pmx_b",StringComparison.Ordinal)){depth++;b=b.parent;}
   aux[k]=depth>0&&b&&b.name=="pelvis";
  }
  var parent=Enumerable.Range(0,uv.Count).ToArray();
  int Root(int i){while(i!=parent[i]){parent[i]=parent[parent[i]];i=parent[i];}return i;}
  void Join(int i,int j){i=Root(i);j=Root(j);if(i!=j)parent[Math.Max(i,j)]=Math.Min(i,j);}
  var block=new bool[uv.Count];
  bool Hair(int s)=>!p.slots[s].efSkip&&materials[s].HasProperty("_EF31Fibre")&&materials[s].GetVector("_EF25Layout").x==3;
  for(int s=0;s<materials.Length;s++)if(!Hair(s))foreach(int i in mesh.GetTriangles(s))block[i]=true;
  bool overlay=false;
  int count=0;
  for(int s=0;s<materials.Length;s++){
   var m=materials[s];if(!m.HasProperty("_EF31Fibre"))continue;
   string title=(p.slots[s].name??"").ToLowerInvariant();
   // Keep original facial overlays. Attenuate only explicitly named transparent
   // hair shadows; they duplicate the projected fringe shadow on this pipeline.
   if(m.GetVector("_CBMmd").x>=3&&(title.Contains("发影")||title.Contains("髪影")||title.Contains("hairshadow")||title.Contains("hair_shadow"))){
    // The painted shadow is often an untextured polygon that terminates
    // below the physical fringe. Measure its free lower edges in metres.
    int[] index=mesh.GetTriangles(s);
    var adj=new Dictionary<int,List<int>>();
    void Link(int a,int b){
     if(!adj.TryGetValue(a,out var ns))adj[a]=ns=new List<int>();
     ns.Add(b);
    }
    for(int i=0;i<index.Length;i+=3)for(int j=0;j<3;j++){
     Link(index[i+j],index[i+(j+1)%3]);Link(index[i+j],index[i+(j+2)%3]);
    }
    var used=new HashSet<int>();
    for(int t=0;t<materials.Length;t++)if(t!=s)used.UnionWith(mesh.GetTriangles(t));
    var pos=mesh.vertices;var end=new Dictionary<int,float>();
    foreach(int i in adj.Keys.OrderBy(i=>pos[i].y)){
     float bottom=pos[i].y;
     foreach(int j in adj[i])if(pos[j].y<pos[i].y-.00001f)bottom=Mathf.Min(bottom,end[j]);
     end[i]=bottom;
     if(!used.Contains(i)){var q=uv[i];q.y=pos[i].y-bottom;uv[i]=q;overlay=true;}
    }
    m.SetFloat("_EF31Fibre",-1);EditorUtility.SetDirty(m);
    Debug.Log("EF31 HAIR SHADOW "+s);continue;
   }
   if(!Hair(s))continue;
   var tri=mesh.GetTriangles(s);
   for(int i=0;i<tri.Length;i+=3){Join(tri[i],tri[i+1]);Join(tri[i],tri[i+2]);}
   var valid=new HashSet<int>();var rejected=new HashSet<int>();
   foreach(var i in tri.Distinct()){
    int root=Root(i);var b=weights[i];
    float score=(aux[b.boneIndex0]?b.weight0:0)+(aux[b.boneIndex1]?b.weight1:0)
               +(aux[b.boneIndex2]?b.weight2:0)+(aux[b.boneIndex3]?b.weight3:0);
    if(block[i]||score<.45f)rejected.Add(root);
    if(score>.82f)valid.Add(root);
   }
   valid.ExceptWith(rejected);if(valid.Count==0)continue;
   foreach(var i in tri.Distinct())if(valid.Contains(Root(i))){
    var f=uv[i];f.y=-1;uv[i]=f;count++;
   }
   m.SetFloat("_EF31Fibre",1);EditorUtility.SetDirty(m);
  }
  if(count>0||overlay)mesh.SetUVs(7,uv);
  Debug.Log("EF31 SEPARATED FIBRE vertices="+count);
 }
 public static Texture2D Table(){
  if(table)return table;
  var data=new Color32[W*H];
  for(int y=0;y<H;y++)for(int x=0;x<W;x++){
   double nl=x*2.0/(W-1)-1,theta=Math.Acos(nl);
   double width=.025+.49*y/(H-1);
   byte Channel(double sigma){
    double sum=0,norm=0;
    for(int k=-32;k<=32;k++){
     double d=k*.05625;
     double g=Math.Exp(-.5*d*d/(sigma*sigma));
     sum+=g*Math.Max(0,Math.Cos(theta+d));norm+=g;
    }
    return (byte)Mathf.Clamp(Mathf.RoundToInt(128+(float)(sum/norm-Math.Max(0,nl))*510),0,255);
   }
   data[x+y*W]=new Color32(Channel(width),Channel(width*.63),Channel(width*.4),255);
  }
  table=CBWave25Bake.Save("EF30Diffusion",data,W,H,false);
  return table;
 }
 public static void Assign(Material m,Look v,Slot s){
  if(!m.HasProperty("_EF30Light"))throw new InvalidDataException("请重新生成终末地 3.0");
  for(int j=0;j<4;j++){
   float a=v.ef30Light[j],b=v.ef30Material[j];
   if(!(a>=0&&a<=1.5f&&b>=0&&b<=1.5f))throw new InvalidDataException("3.0 控制范围为 0 至 1.5");
  }
  if(v.ef31){
   if(!m.HasProperty("_EF31Detail"))throw new InvalidDataException("请重新生成终末地 3.1");
   for(int i=0;i<4;i++)if(!(v.ef31Detail[i]>=0&&v.ef31Detail[i]<=1))throw new InvalidDataException("3.1 局部细节超出范围");
   m.SetVector("_EF31Detail",v.ef31Detail);
   m.SetFloat("_EF31NoseHeight",v.efNose);
  }
  m.SetVector("_EF30Light",v.ef30Light);m.SetVector("_EF30Material",v.ef30Material);
  m.SetTexture("_EF30Diffusion",Table());
  var packed=m.GetTexture("_CBPacked") as Texture2D;var normal=m.GetTexture("_NormalXY") as Texture2D;
  if((s.packed&&s.layout!=CBStyleProfile.Layout.None&&(!packed||packed.isDataSRGB))||(s.normal&&(!normal||normal.isDataSRGB)))
   throw new InvalidDataException("请复核输出遮罩或法线贴图色彩空间 "+m.name);
 }
 public static void Panel(Look v){
  v.ef30=v.ef28&&EditorGUILayout.Toggle("3.0 角色光照",v.ef30);
  v.ef31=v.ef30&&EditorGUILayout.Toggle("3.1 局部细节",v.ef31);
  if(!v.ef30)return;
  if(v.ef31){
   string[] detail={"鼻影与脸颊分离","发梢渐隐","皮肤投影透光","绒毛轮廓"};
   for(int i=0;i<4;i++)v.ef31Detail[i]=EditorGUILayout.Slider(detail[i],v.ef31Detail[i],0,1);
   EditorGUILayout.HelpBox("绒毛轮廓需要 Bridge 0.8.68.1。调节只影响当前配方。",MessageType.Info);
  }
  string[] names={"环境反弹","面部与眼睛","发束与发梢","皮肤扩散","工业材质","接触投影","绒毛纤维","色调映射"};
  for(int j=0;j<4;j++){
   v.ef30Light[j]=EditorGUILayout.Slider(names[j],v.ef30Light[j],0,1.5f);
   v.ef30Material[j]=EditorGUILayout.Slider(names[j+4],v.ef30Material[j],0,1.5f);
  }
  EditorGUILayout.HelpBox("使用 0.8.68.0 或更新的 Bridge。成品回读用于验证关节、接触和边缘滤波。",MessageType.Info);
 }
 public static Finish Recommend(Slot s){
  if(s.efFinish!=Finish.Atlas||s.packed||s.efSkip)return EF25Studio.Suggest(s);
  string name=(s.name??"").ToLowerInvariant();
  bool Is(params string[] parts)=>parts.Any(name.Contains);
  if(CBEndfield.Classify(s)==R.Cloth){
   if(Is("绒毛","毛绒","fleece","fur_","_fur"))return Finish.Fur;
   if(Is("coated","塑料","polymer","plastic"))return Finish.Polymer;
   if(Is("针织","knit","棉布","cotton"))return Finish.Cloth;
  }
  return EF25Studio.Suggest(s);
 }
 public static string Inspect(CBStyleProfile p){
  var rows=new List<string>();int warning=0;
  foreach(var s in p.slots){
   var region=CBEndfield.Classify(s);var notes=new List<string>();
   if(!s.efSkip){
    if(region==R.Face&&(!s.efChart||!s.efCast))notes.Add("复核脸部控制图及刘海投影");
    if(region==R.Hair&&!s.efChart)notes.Add("缺少方向图，使用切线回退");
    if(region==R.Skin&&!s.efChart)notes.Add("未烘焙厚度");
    if(s.efBangs&&region!=R.Hair)notes.Add("非发束投影源");

    if(region==R.Cloth&&!s.packed&&Recommend(s)==Finish.Atlas)notes.Add("混合材质缺少遮罩，请复核粗糙度");
    if(region==R.Iris&&p.style.efAnchor.w<.001f)notes.Add("缺少眼部锚点");
   }
   warning+=notes.Count;
   if(s.normal&&s.normal.isDataSRGB||s.packed&&s.packed.isDataSRGB)notes.Add("源图为 sRGB，编译时检查线性副本");
   rows.Add($"{s.name}\t{region}\t{(s.efSkip?"保留":Recommend(s).ToString())}\t{string.Join("，",notes)}");
  }
  return $"材质 {rows.Count}　待复核 {warning}\n槽名\t分区\t建议表面\t说明\n"+string.Join("\n",rows);
 }
 [MenuItem("CharacterBridge/终末地 3.0/检查所选配方并导出清单")]
 static void Report(){
  var p=Selection.activeObject as CBStyleProfile;
  if(!p||!EF25Studio.Active(p.style))throw new InvalidOperationException("请在 Project 选中终末地 RenderStyle.asset");
  string dst=EditorUtility.SaveFilePanel("保存材质报告","",p.name+"-materials","tsv");
  if(dst.Length>0)File.WriteAllText(dst,Inspect(p),new System.Text.UTF8Encoding(true));
 }
 [MenuItem("CharacterBridge/终末地 3.0/只补烘缺失的控制图")]
 static void Fill(){
  var p=Selection.activeObject as CBStyleProfile;
  if(!p||!EF25Studio.Active(p.style)||!p.style.ef30)throw new InvalidOperationException("请选择启用 3.0 的 RenderStyle.asset");
  var go=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+p.role+"/Avatar.prefab");
  var sm=go?go.GetComponentInChildren<SkinnedMeshRenderer>(true):null;
  if(!sm||sm.sharedMesh.subMeshCount!=p.slots.Length)throw new InvalidDataException("请先构建角色并核对材质槽");
  var draft=UnityEngine.Object.Instantiate(p);
  try{
   for(int j=0;j<draft.slots.Length;j++){
    var s=draft.slots[j];var r=CBEndfield.Classify(s);
    if(s.efSkip||r==R.Glint||r==R.Detail||r==R.Iris||EF25Studio.Suggest(s)==Finish.Transparent)continue;
    if(s.efChart&&(r!=R.Face||s.efCast))continue;
    if(r==R.Face&&s.efChart&&!s.efProjected)continue;
    var chart=s.efChart;var cast=s.efCast;
    EF25Studio.Bake(sm,draft,j);
    if(chart)s.efChart=chart;if(cast)s.efCast=cast;
   }
   Undo.RecordObject(p,"烘焙终末地控制图");
   EditorUtility.CopySerialized(draft,p);EditorUtility.SetDirty(p);AssetDatabase.SaveAssetIfDirty(p);
   Debug.Log(Inspect(p));
  }finally{UnityEngine.Object.DestroyImmediate(draft);}
 }
 [MenuItem("CharacterBridge/终末地 3.0/自检曲线与材质规则")]
 public static void Test(){
  var t=Table();
  if(t.width!=W||t.height!=H||t.isDataSRGB||t.mipmapCount!=1||t!=Table())throw new InvalidDataException("扩散表");
  var s=new Slot{name="cotton",part=CBStyleProfile.Part.Cloth};
  if(Recommend(s)!=Finish.Cloth)throw new InvalidDataException("棉布分类");
  s.efFinish=Finish.Rubber;if(Recommend(s)!=Finish.Rubber)throw new InvalidDataException("手动设置优先");
  Debug.Log("EF30 TABLE PASS");
 }
}
