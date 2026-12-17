using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Object=UnityEngine.Object;

// Offline only. Encoded maps are immutable, content addressed inputs to a recipe.
public static class CBGameMaps {
 static Texture2D Save(string kind,Texture2D texture,bool linear){
  byte[] bytes;
  try{bytes=texture.EncodeToPNG();}finally{Object.DestroyImmediate(texture);}
  var path="Assets/CBGenerated/AuthorMaps/"+kind+"-"+Hash128.Compute(bytes)+".png";
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  if(File.Exists(path)){
   if(!File.ReadAllBytes(path).SequenceEqual(bytes))throw new InvalidDataException("缓存图已被改动，请移走后重新生成 "+path);
  }else File.WriteAllBytes(path,bytes);
  AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
  var imp=(TextureImporter)AssetImporter.GetAtPath(path);
  bool mip=kind!="Ramp";
  if(imp.npotScale!=TextureImporterNPOTScale.None||imp.sRGBTexture==linear||imp.mipmapEnabled!=mip||imp.textureCompression!=TextureImporterCompression.Uncompressed||imp.wrapMode!=TextureWrapMode.Clamp||imp.alphaIsTransparency){
   imp.npotScale=TextureImporterNPOTScale.None;imp.sRGBTexture=!linear;imp.textureCompression=TextureImporterCompression.Uncompressed;
   imp.mipmapEnabled=mip;imp.wrapMode=TextureWrapMode.Clamp;imp.alphaIsTransparency=false;
   imp.SaveAndReimport();
  }
  return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
 }
 public static Texture2D Ramp(Gradient day,Gradient night,bool atlas,Color[] rows){
  int height=atlas?20:2;
  var t=new Texture2D(256,height,TextureFormat.RGBA32,false,false);
  for(int y=0;y<height;y++)for(int x=0;x<256;x++){
   var c=(!atlas||y>=10?day:night).Evaluate(x/255f);
   t.SetPixel(x,y,atlas?c*rows[(y%10)/2]:c);
  }
  return Save("Ramp",t,false);
 }
 public static Texture2D Pack(Texture2D[] inputs,Vector4 defaults){
  if(inputs.Length!=4)throw new ArgumentException("需要 RGBA 四项");
  var valid=inputs.Where(x=>x).ToArray();
  if(valid.Length==0)throw new InvalidDataException("请至少提供一个线性通道");
  int w=valid[0].width,h=valid[0].height;
  if(w>2048||h>2048||valid.Any(x=>x.width!=w||x.height!=h||x.isDataSRGB||!x.isReadable))
   throw new InvalidDataException("请用同尺寸、可读、关闭 sRGB 的数据图，边长上限 2048。");
  var dst=new Color32[w*h];
  Color32 neutral=(Color)defaults;
  for(int i=0;i<dst.Length;i++)dst[i]=neutral;
  for(int ch=0;ch<4;ch++){
   if(!inputs[ch])continue;
   var src=inputs[ch].GetPixels32();
   for(int i=0;i<dst.Length;i++)dst[i][ch]=src[i].r;
  }
  var t=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
  t.SetPixels32(dst);return Save("Control",t,true);
 }
 // Approximate the last illuminated angle on each side from the bind-pose
 // normal and the cheek arc. RG channels avoid assuming a centred UV chart.
 public static Texture2D Face(Mesh mesh,int slot,int size=512){
  if(!mesh||!mesh.isReadable||slot<0||slot>=mesh.subMeshCount||size<32||size>1024)
   throw new InvalidDataException("请使用可读取的脸部子网格");
  var idx=mesh.GetTriangles(slot);var uv=mesh.uv;var n=mesh.normals;var v=mesh.vertices;
  if(uv.Length!=v.Length||n.Length!=v.Length||idx.Length==0)throw new InvalidDataException("脸部缺少 UV0、法线或三角形");
  float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
  foreach(int j in idx){lo=Mathf.Min(lo,v[j].x);hi=Mathf.Max(hi,v[j].x);}
  if(hi-lo<.00001f)throw new InvalidDataException("脸宽异常");
  var pixels=new Color32[size*size];int covered=0,conflict=0;
  for(int j=0;j<idx.Length;j+=3){
   int a=idx[j],b=idx[j+1],c=idx[j+2];
   var p=uv[a]*size;var u=uv[b]*size-p;var w=uv[c]*size-p;
   float det=u.x*w.y-u.y*w.x;
   if(Mathf.Abs(det)<.00001f)continue;
   var min=Vector2.Min(p,Vector2.Min(p+u,p+w));var max=Vector2.Max(p,Vector2.Max(p+u,p+w));
   if(min.x<-.5||min.y<-.5||max.x>size+.5||max.y>size+.5)throw new InvalidDataException("多象限 UV，请改用外部脸影图");
   for(int y=Mathf.Max(0,(int)min.y);y<size&&y<=max.y;y++)
   for(int x=Mathf.Max(0,(int)min.x);x<size&&x<=max.x;x++){
    float dx=x+.5f-p.x,dy=y+.5f-p.y;
    float r=(dx*w.y-dy*w.x)/det,s=(dy*u.x-dx*u.y)/det,t=1-r-s;
    if(Mathf.Min(r,s)<-.00001f||t<-.00001f)continue;
    Vector3 normal=n[a]*t+n[b]*r+n[c]*s;
    float side=2*((v[a].x*t+v[b].x*r+v[c].x*s)-lo)/(hi-lo)-1;
    float yaw=Mathf.Atan2(normal.x,Mathf.Max(.18f,normal.z))/Mathf.PI;
    float threshold=Mathf.Clamp(.32f*yaw+.24f*side,-.43f,.43f);
    byte q=(byte)Mathf.RoundToInt((.5f+threshold)*255);
    int i=y*size+x;
    if(pixels[i].a!=0){if(Mathf.Abs(pixels[i].r-q)>28)conflict++;continue;}
    pixels[i]=new Color32(q,(byte)(255-q),128,255);covered++;
   }
  }
  if(covered<16||conflict>covered*.025f)throw new InvalidDataException("脸部 UV 面积不足或重叠，保持解析脸影或提供手绘图");
  // Grow a four-texel guard around islands before mip generation.
  for(int step=0;step<4;step++){
   var next=(Color32[])pixels.Clone();
   for(int i=0;i<pixels.Length;i++)if(pixels[i].a==0){
    int x=i%size;
    if(x>0&&pixels[i-1].a!=0)next[i]=pixels[i-1];
    else if(x<size-1&&pixels[i+1].a!=0)next[i]=pixels[i+1];
    else if(i>=size&&pixels[i-size].a!=0)next[i]=pixels[i-size];
    else if(i+size<pixels.Length)next[i]=pixels[i+size];
   }
   pixels=next;
  }
  for(int i=0;i<pixels.Length;i++)if(pixels[i].a==0)pixels[i]=new Color32(128,128,128,255);
  var image=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
  image.SetPixels32(pixels);return Save("FaceRG",image,true);
 }
 public static void Assign(CharacterRecipe r,CBStyleProfile draft,int index){
  var slot=draft.slots[index];
  if(CBGameShader.Key(draft.style)==null||slot.part!=CBStyleProfile.Part.Face||slot.packed)
   throw new InvalidOperationException("仅适用于未占用通道图的二代独立脸部");
  var sm=CBStyleAssets.Avatar(r).GetComponentInChildren<SkinnedMeshRenderer>(true);
  slot.packed=Face(sm.sharedMesh,index);slot.layout=CBStyleProfile.Layout.FacePair;
 }
}
public sealed class CBGameMapWindow:EditorWindow {
 [MenuItem("CharacterBridge/二代色带与控制图")]
 static void Open()=>GetWindow<CBGameMapWindow>("色带和 ILM");
 [SerializeField] Gradient day=new Gradient(),night=new Gradient();
 [SerializeField] Color[] rows={Color.white,Color.white,Color.white,Color.white,Color.white};
 [SerializeField] Texture2D[] channels=new Texture2D[4];
 [SerializeField] Vector4 defaults=new Vector4(.25f,1,.45f,0);
 [SerializeField] bool atlas;
 string message;
 void Output(Func<Texture2D> action){
  try{var image=action();EditorGUIUtility.PingObject(image);message=AssetDatabase.GetAssetPath(image);}
  catch(Exception ex){message=ex.Message;}
 }
 void OnGUI(){
  EditorGUILayout.LabelField("明暗色带 · sRGB",EditorStyles.boldLabel);
  atlas=EditorGUILayout.Toggle("原神十行图集",atlas);
  day=EditorGUILayout.GradientField("日间",day);
  if(atlas){
   night=EditorGUILayout.GradientField("夜间",night);
   for(int i=0;i<5;i++)rows[i]=EditorGUILayout.ColorField("分区 "+i,rows[i]);
  }
  if(GUILayout.Button("生成色带"))Output(()=>CBGameMaps.Ramp(day,night,atlas,rows));
  EditorGUILayout.Space();
  EditorGUILayout.LabelField("线性控制图 · 从每张图读取红通道",EditorStyles.boldLabel);
  for(int j=0;j<4;j++)channels[j]=(Texture2D)EditorGUILayout.ObjectField("RGBA"[j].ToString(),channels[j],typeof(Texture2D),false);
  defaults=EditorGUILayout.Vector4Field("空通道常数",defaults);
  if(GUILayout.Button("合并 RGBA"))Output(()=>CBGameMaps.Pack(channels,defaults));
  EditorGUILayout.HelpBox("生成后拖到工作室的色带或通道贴图栏。按实际用途选解码方式。\n"+message,MessageType.Info);
 }
}
