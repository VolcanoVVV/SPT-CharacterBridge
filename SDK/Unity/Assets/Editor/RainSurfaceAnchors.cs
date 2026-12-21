using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Bake once from indexed rest geometry. Texture rows are a point index, not a
// rasterized mask. Each point is a triangle sample in the same barycentric
// coordinates interpolated by the GPU after skinning (including blend shapes).
internal static class RainSurfaceAnchors {
 const int Width=1024, CellsPerMetre=80, MaxPoints=196608;
 const double Density=13600;
 const int MaxSheet=16383;
 const string Grid="_CBSurfaceGrid", Points="_CBSurfacePoints";
 // Includes the maximum band radius and the entire AA skirt in WaterFilm.
 static readonly float[] Reach={.00225f,.00520f,.00980f};
 internal struct Point {
  public int triangle, sheet, band, seed;
  public Vector3 bary,center;
 }
 static int Root(int[] link,int x){
  while(link[x]!=x){link[x]=link[link[x]];x=link[x];}
  return x;
 }
 static void Union(int[] link,int a,int b){
  a=Root(link,a);b=Root(link,b);
  if(a!=b)link[Math.Max(a,b)]=Math.Min(a,b);
 }
 // Separate even coincident geometry unless the surfaces actually share
 // vertices. Welding by position would couple two independently moving locks.
 internal static List<Point> Sample(Vector3[] v,int[] t,out int[] sheets){
  var parent=new int[v.Length];
  for(int i=0;i<v.Length;i++)parent[i]=i;
  var area=new double[t.Length/3];double total=0;
  for(int k=0;k<t.Length;k+=3){
   int a=t[k],b=t[k+1],c=t[k+2];
   double size=.5*Vector3.Cross(v[b]-v[a],v[c]-v[a]).magnitude;
   if(size<1e-12)continue;
   Union(parent,a,b);Union(parent,b,c);
   area[k/3]=size;total+=size;
  }
  if(double.IsNaN(total)||double.IsInfinity(total))throw new InvalidOperationException("Invalid rain surface");
  sheets=new int[v.Length];
  var groups=new Dictionary<int,int>();
  for(int i=0;i<t.Length;i++){
   int key=Root(parent,t[i]);
   if(!groups.TryGetValue(key,out int sheet))groups.Add(key,sheet=groups.Count+1);
   sheets[t[i]]=sheet;
  }
  var points=new List<Point>();
  if(groups.Count>MaxSheet||total<1e-10)return points;
  // A stratified cumulative area scan avoids rounding away small faces.
  var rng=new System.Random(0x41534b);
  double carry=rng.NextDouble(),perMetre=Math.Min(Density,MaxPoints/total);
  for(int k=0;k<t.Length;k+=3){
   carry+=area[k/3]*perMetre;
   while(carry>=1){
    carry--;
    float s=Mathf.Sqrt((float)rng.NextDouble()),r=(float)rng.NextDouble();
    var b=new Vector3(1-s,s*(1-r),s*r);
    var pos=v[t[k]]*b.x+v[t[k+1]]*b.y+v[t[k+2]]*b.z;
    int size=rng.Next(100);
    points.Add(new Point{triangle=k/3,sheet=sheets[t[k]],bary=b,center=pos,
     band=size<24?0:(size<81?1:2),seed=rng.Next(256)});
   }
  }
  return points;
 }
 // Same integer arithmetic as CBSurfaceBucket. Exact sheet + distance tests
 // reject hash collisions. An anchor can occur at most once in a bucket.
 internal static int Bucket(int x,int y,int z,int sheet,int mask){
  unchecked{return (x*73856093 ^ y*19349663 ^ z*83492791 ^ sheet*265443577)&mask;}
 }
 // The larger fabric footprints have their own coarse grid. Reuse the
 // unused zw half of each droplet header and the very same triangle points.
 // No second sampler, per-frame projection or dependence on camera motion.
 const int WickCells=9;
 static List<int>[] IndexWicks(List<Point> points,int slots,out int entries){
  var rows=new List<int>[slots];entries=0;
  // Choose one surface sample from each stratum of 144 (~94 sites/m²).
  // A partial final stratum has proportionally lower probability.
  var random=new System.Random(0x5749434B);
  for(int start=0;start<points.Count;start+=144){
   int i=start+random.Next(144);
   if(i>=points.Count)break;
   var p=points[i];
   // Hard cutoffs in CBSurfaceWick include the entire feather band.
   var reach=new Vector3(.073f,.139f,.073f);
   var lo=Vector3Int.FloorToInt((p.center-reach)*WickCells);
   var hi=Vector3Int.FloorToInt((p.center+reach)*WickCells);
   for(int z=lo.z;z<=hi.z;z++)for(int y=lo.y;y<=hi.y;y++)for(int x=lo.x;x<=hi.x;x++){
    int key=Bucket(x,y,z,p.sheet,slots-1);
    var row=rows[key]??(rows[key]=new List<int>(2));
    if(row.Count!=0&&row[row.Count-1]==i)continue;
    row.Add(i);entries++;
   }
  }
  return rows;
 }
 static Vector4 Record(Point p){
  int code=p.sheet*1024+p.band*256+p.seed;
  return new Vector4(p.center.x,p.center.y,p.center.z,code);
 }
 internal static Texture2D Index(List<Point> points,out Vector4 grid){
  int slots=Mathf.NextPowerOfTwo(Math.Max(1024,points.Count*3/2));
  int mask=slots-1,entries=0;
  var rows=new List<int>[slots];
  for(int i=0;i<points.Count;i++){
   var p=points[i];var c=p.center*CellsPerMetre;
   float d=Reach[p.band]*CellsPerMetre;
   var lo=Vector3Int.FloorToInt(c-Vector3.one*d);var hi=Vector3Int.FloorToInt(c+Vector3.one*d);
   for(int z=lo.z;z<=hi.z;z++)for(int y=lo.y;y<=hi.y;y++)for(int x=lo.x;x<=hi.x;x++){
    var delta=c-new Vector3(Mathf.Clamp(c.x,x,x+1),Mathf.Clamp(c.y,y,y+1),Mathf.Clamp(c.z,z,z+1));
    if(delta.sqrMagnitude>d*d)continue;
    int key=Bucket(x,y,z,p.sheet,mask);
    var row=rows[key]??(rows[key]=new List<int>(4));
    if(row.Count>0&&row[row.Count-1]==i)continue;
    row.Add(i);entries++;
   }
  }
  var wicks=IndexWicks(points,slots,out int wickEntries);
  int height=(slots+entries+wickEntries+Width-1)/Width;
  if(height>SystemInfo.maxTextureSize)throw new InvalidOperationException("Surface point table exceeds GPU limits");
  var data=new Vector4[Width*height];int at=slots,peak=0;
  for(int i=0;i<slots;i++){
   var row=rows[i];if(row==null)continue;
   peak=Math.Max(peak,row.Count);
   data[i]=new Vector4(at,row.Count,0,0);
   foreach(int j in row)data[at++]=Record(points[j]);
  }
  for(int i=0;i<slots;i++){
   var row=wicks[i];if(row==null)continue;
   data[i].z=at;data[i].w=row.Count;
   foreach(int j in row)data[at++]=Record(points[j]);
  }
  var tex=new Texture2D(Width,height,TextureFormat.RGBAFloat,false,true){
    name="SurfaceDrops",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
  tex.SetPixelData(data,0);tex.Apply(false,true);
  grid=new Vector4(mask,CellsPerMetre,at,2);
  Debug.Log($"DROP INDEX anchors={points.Count} entries={entries} buckets={slots} max={peak} wickEntries={wickEntries} bytes={data.Length*16}");
  return tex;
 }
 // SDK rain graph. Row-major RGBAFloat: immutable rest vertices, then
 // two records per triangle (indices+slot, opposite-edge neighbours+area CDF).
 // The spare components of the *paint UV* carry exact texel addresses.
 // They survive vertex reordering and do not depend on motion-vector streams.
 static Texture2D BakeGraph(Mesh mesh,Material[] materials,string folder,List<Vector4> rest,List<Vector4> uv){
  var paint=new List<Vector4>();mesh.GetUVs(0,paint);
  int nv=mesh.vertexCount;
  if(paint.Count!=nv)throw new InvalidOperationException("Rain graph requires UV0");
  var tri=mesh.triangles;
  int nt=tri.Length/3;
  int rows=(nv+2*nt+Width-1)/Width;
  if(nt==0||rows>8192||mesh.subMeshCount>1023)throw new InvalidOperationException("Invalid rain graph size");
  var data=new Color[Width*rows];
  var link=new int[nv];
  for(int i=0;i<nv;i++)link[i]=i;
  for(int i=0;i<tri.Length;i+=3){
   if(.5f*Vector3.Cross(rest[tri[i+1]]-rest[tri[i]],rest[tri[i+2]]-rest[tri[i]]).magnitude<1e-12f)continue;
   Union(link,tri[i],tri[i+1]);Union(link,tri[i+1],tri[i+2]);
  }
  var groups=new Dictionary<int,int>();
  // Keep legacy sheet order so switching providers preserves UV1 exactly.
  foreach(int index in tri){
   int root=Root(link,index);
   if(!groups.ContainsKey(root))groups.Add(root,groups.Count+1);
  }
  for(int i=0;i<nv;i++){
   groups.TryGetValue(Root(link,i),out int sheet);
   if(sheet>MaxSheet)throw new InvalidOperationException("Too many isolated rain sheets");
   var p=rest[i];data[i]=new Color(p.x,p.y,p.z,sheet);
   var a=paint[i];
   if(a.z!=0||a.w!=0)throw new InvalidOperationException("UV0.zw already in use");
   a.z=i%Width;a.w=1+i/Width;paint[i]=a;
   var b=uv[i];
   if(b.z<2||b.z>4){b.z=3;b.w=0;}
   b.z+=4*sheet;b.w-=4;uv[i]=b;
  }
  // Only a unique manifold edge in the same material may carry a runner.
  var edges=new Dictionary<ulong,int>();
  int k=0;
  for(int slot=0;slot<mesh.subMeshCount;slot++){
   edges.Clear();
   if(mesh.GetTopology(slot)!=MeshTopology.Triangles)throw new InvalidOperationException("Rain graph requires triangles");
   int stop=k+(int)mesh.GetIndexCount(slot)/3;
   double cdf=0;
   for(;k<stop;k++){
    int a=tri[3*k],b=tri[3*k+1],c=tri[3*k+2];
    float area=.5f*Vector3.Cross(rest[b]-rest[a],rest[c]-rest[a]).magnitude;
    if(float.IsInfinity(area)||float.IsNaN(area))throw new InvalidOperationException("Invalid triangle");
    cdf+=area;
    data[nv+k*2]=new Color(a,b,c,slot);
    data[nv+k*2+1]=new Color(-1,-1,-1,(float)cdf);
    if(area<1e-12f)continue;
    for(int j=0;j<3;j++){
     int x=tri[k*3+(j+1)%3],y=tri[k*3+(j+2)%3];
     ulong edge=((ulong)Math.Min(x,y)<<32)|(uint)Math.Max(x,y);
     if(!edges.TryGetValue(edge,out int prev)){edges[edge]=k*3+j;continue;}
     if(prev<0)continue;
     int row=nv+2*(prev/3)+1;
     int other=(int)data[row][prev%3];
     if(other>=0){
      for(int n=0;n<3;n++)if(data[nv+2*other+1][n]==prev/3)data[nv+2*other+1][n]=-1;
      data[row][prev%3]=-1;edges[edge]=-1;continue;
     }
     data[row][prev%3]=k;data[nv+2*k+1][j]=prev/3;
    }
   }
  }
  if(k!=nt)throw new InvalidOperationException("Rain graph slot count");
  var graph=new Texture2D(Width,rows,TextureFormat.RGBAFloat,false,true){
    name="RainGraph",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point};
  graph.SetPixelData(data,0);graph.Apply(false,false);
  if(folder!=null)AssetDatabase.CreateAsset(graph,folder+"/RainGraph.asset");
  mesh.SetUVs(0,paint);mesh.SetUVs(1,uv);
  if(folder!=null)EditorUtility.SetDirty(mesh);
  for(int i=0;i<materials.Length;i++){
   var mat=materials[i];
   mat.SetTexture(Points,graph);mat.SetVector(Grid,new Vector4(nv,nt,i+1,3));
   if(folder!=null)EditorUtility.SetDirty(mat);
  }
  Debug.Log($"RAIN GRAPH {mesh.name} vertices={nv} faces={nt} sheets={groups.Count}");
  return graph;
 }

 internal static Texture2D Bake(Mesh mesh,Material[] materials,string folder,bool required=false,bool actor=false){
  Texture2D Missing(string why){
   if(required)throw new InvalidOperationException("无法构建动态雨水 "+mesh.name+" / "+why);
   Debug.LogWarning(why+" Using compatible rest-space rain.");
   return null;
  }
  if(required)foreach(var m in materials)
   if(!m||!m.HasProperty(Points)||!m.HasProperty(Grid))
    return Missing((m?m.name:"空槽")+" 缺少表面索引属性");
  if(!Array.Exists(materials,m=>m&&m.HasProperty(Points)&&m.HasProperty(Grid)))return Missing("缺少表面索引属性");
  var rest=new List<Vector4>();mesh.GetUVs(4,rest);
  var uv=new List<Vector4>();mesh.GetUVs(1,uv);
  if(mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1)!=4||
     rest.Count!=mesh.vertexCount||uv.Count!=mesh.vertexCount)return Missing("需要 UV1 法线和 UV4 静止位置");
  // Leave any custom four-channel UV stream intact.
  foreach(var value in uv)
   if((value.z!=0||value.w!=0)&&(value.z<2||value.z>4||Mathf.Abs(value.w)>1))return Missing("UV1.zw 已被使用");
  if(actor){
   if(!Array.TrueForAll(materials,m=>m&&m.HasProperty("_CBRainState")&&m.HasProperty("_CBRainDrops")))
    throw new InvalidOperationException("缺少独立雨滴材质接口");
   return BakeGraph(mesh,materials,folder,rest,uv);
  }
  var points=Sample(rest.ConvertAll(p=>(Vector3)p).ToArray(),mesh.triangles,out var sheets);
  if(points.Count==0)return Missing("无有效三角形或独立表面过多");
  var lookup=Index(points,out var grid);
  if(folder!=null)AssetDatabase.CreateAsset(lookup,folder+"/SurfaceDrops.asset");
  // UV1.xy stay authored. Pack the constant component index in the integer
  // part of the octahedral normal + an explicit marker outside the old range.
  for(int i=0;i<uv.Count;i++){
   var v=uv[i];
   if(v.z<2||v.z>4){v.z=3;v.w=0;}
   v.z+=4*sheets[i];v.w-=4;uv[i]=v;
  }
  mesh.SetUVs(1,uv);if(folder!=null)EditorUtility.SetDirty(mesh);
  foreach(var m in materials){
   if(!m||!m.HasProperty(Points)||!m.HasProperty(Grid))continue;
   m.SetTexture(Points,lookup);m.SetVector(Grid,grid);if(folder!=null)EditorUtility.SetDirty(m);
  }
  return lookup;
 }
 // Preview works on a disposable mesh. A packed mesh can already carry an
 // index. Never add the sheet offset a second time or mutate a source asset.
 internal static Texture2D Preview(Mesh mesh,Material[] mats){
  if(EditorUtility.IsPersistent(mesh))throw new InvalidOperationException("雨水预览需要临时网格");
  var uv=new List<Vector4>();mesh.GetUVs(1,uv);
  if(uv.Exists(v=>v.w<=-3&&v.w>=-5&&v.z>=6)){
   if(Array.TrueForAll(mats,m=>m&&m.HasProperty(Grid)&&m.GetVector(Grid).w>=2&&m.GetTexture(Points)))return null;
   for(int i=0;i<uv.Count;i++){
    var v=uv[i];
    if(v.w<=-3&&v.w>=-5){v.z-=4*Mathf.Floor((v.z-1)*.25f);v.w+=4;uv[i]=v;}
   }
   mesh.SetUVs(1,uv);
  }
  RainShelter.BindNormals(mesh,mesh.normals);
  return Bake(mesh,mats,null,true,mats.Length>0&&mats[0].GetTag("CBRainModule",false)=="Actor");
 }
}
