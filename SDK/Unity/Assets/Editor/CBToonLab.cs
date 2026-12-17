using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UDebug=UnityEngine.Debug;

#pragma warning disable 0649
// Role-local overrides. Only new builds consume explicitly enabled profiles.
public sealed class CBToonLab : EditorWindow {
    [Serializable] class Slot {
        public string name,normal;
        public float brightness,dark,guide,strength;
    }
    [Serializable] class Source { public Slot[] materials; public int triangles; public string[] shapes; }
    [Serializable] class Tuning {
        public string name;
        public float light=1, shade=1, ink=1, normal=1;
    }
    [Serializable] class Settings {
        public bool enabled;
        public Tuning[] slots;
    }
    static string Root(string id)=>Path.GetFullPath("../ToonLab/"+id);
    static string FileName(string id)=>Root(id)+"/Tuning.json";
    static string SourcePath(string id)=>Path.GetFullPath("../Input/"+id);
    static Source ReadSource(string id)=>JsonUtility.FromJson<Source>(File.ReadAllText(SourcePath(id)+"/source.json"));
    static Settings Defaults(string[] names)=>new Settings{slots=names.Select(n=>new Tuning{name=n}).ToArray()};
    static Settings Read(string id,string[] names){
        if(!File.Exists(FileName(id)))return Defaults(names);
        var s=JsonUtility.FromJson<Settings>(File.ReadAllText(FileName(id)));
        if(s==null||s.slots==null||!names.SequenceEqual(s.slots.Select(x=>x.name)))
            throw new InvalidDataException("材质槽变化，请备份并移走 "+FileName(id));
        foreach(var t in s.slots)
            if(!(t.light>=.5f&&t.light<=1.5f&&t.shade>=.5f&&t.shade<=1.5f&&t.ink>=0&&t.ink<=2&&t.normal>=0&&t.normal<=2))
                throw new InvalidDataException("参数越界 "+t.name);
        return s;
    }
    public static void ApplyBuild(string id, Mesh m, Material[] mats, string[] names){
        if(!File.Exists(FileName(id)))return;
        var s=Read(id,names);
        if(s.enabled) Apply(m,mats,s,true);
    }
    static void Apply(Mesh m,Material[] mats,Settings s,bool dirty){
        if(mats.Length!=s.slots.Length||m.subMeshCount!=mats.Length)throw new InvalidDataException("材质槽数量不一致");
        if(s.slots.Any(x=>x.ink!=1)){
            if(m.GetVertexAttributeDimension(VertexAttribute.TexCoord5)!=4)
                throw new InvalidDataException("缺少四分量描边通道");
            var ink=new List<Vector4>();m.GetUVs(5,ink);
            var weights=Enumerable.Repeat(-1f,m.vertexCount).ToArray();
            for(int i=0;i<mats.Length;i++){
                float scale=s.slots[i].ink;
                foreach(int k in m.GetTriangles(i)){
                    if(weights[k]>=0&&weights[k]!=scale)
                        throw new InvalidDataException("共用顶点的材质槽需要相同线宽，顶点 "+k);
                    weights[k]=scale;
                }
            }
            for(int k=0;k<ink.Count;k++)if(weights[k]>=0){
                var p=ink[k];p.w*=weights[k];ink[k]=p;
            }
            m.SetUVs(5,ink);
            if(dirty)EditorUtility.SetDirty(m);
        }
        for(int i=0;i<mats.Length;i++){
            var mat=mats[i];var t=s.slots[i];
            void Scale(string key,float value){
                if(value==1)return;
                if(!mat.HasProperty(key))throw new InvalidDataException(key);
                mat.SetFloat(key,mat.GetFloat(key)*value);
                if(dirty)EditorUtility.SetDirty(mat);
            }
            Scale("_Brightness",t.light);Scale("_Dark",t.shade);Scale("_Strength",t.normal);
        }
    }

    static string[] Roles()=>Directory.GetFiles("../Input","source.json",SearchOption.AllDirectories)
        .Where(f=>File.Exists(Path.ChangeExtension(f,"bin"))).Select(f=>Path.GetFileName(Path.GetDirectoryName(f)))
        .Where(id=>File.Exists("Assets/Output/"+id+"/Mesh.asset")).OrderBy(id=>id).ToArray();
    string id;
    Source src;
    Settings settings;
    Mesh mesh;
    int slot;
    int[] visible;
    float angle=90;
    Vector2 scroll;
    Texture2D threshold,region,preview;
    string status;
    bool HasInk=>mesh && mesh.HasVertexAttribute(VertexAttribute.TexCoord5);
    static Mesh GetMesh(string role)=>AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Output/"+role+"/Mesh.asset");
    static Texture2D Load(string path){
        var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true){hideFlags=HideFlags.HideAndDontSave};
        if(!t.LoadImage(File.ReadAllBytes(path))){DestroyImmediate(t);throw new IOException(path);}
        return t;
    }
    void OnDisable(){
        if(threshold)DestroyImmediate(threshold);
        if(region)DestroyImmediate(region);
        if(preview)DestroyImmediate(preview);
    }
    void Init(string role){
        OnDisable();id=role;slot=0;mesh=GetMesh(id);src=ReadSource(id);
        settings=Read(id,src.materials.Select(x=>x.name).ToArray());
        var ink=new List<Vector4>();mesh.GetUVs(5,ink);
        visible=Enumerable.Range(0,mesh.subMeshCount).Select(i=>ink.Count==0?0:
            mesh.GetTriangles(i).Distinct().Count(k=>ink[k].w>0)).ToArray();
        status="配置仅在保存并重新构建后生效。";
        var dir=Root(id)+"/Face/";
        if(File.Exists(dir+"FaceThreshold.png")&&File.Exists(dir+"FaceRegion.png")){
            threshold=Load(dir+"FaceThreshold.png");region=Load(dir+"FaceRegion.png");
            preview=new Texture2D(threshold.width,threshold.height,TextureFormat.RGBA32,false,true){hideFlags=HideFlags.HideAndDontSave};
            DrawMap();
        }
    }
    void DrawMap(){
        var pixels=threshold.GetPixels32();var mask=region.GetPixels32();
        for(int i=0;i<pixels.Length;i++)
            pixels[i]=mask[i].r==0?new Color32(29,34,43,255):
                pixels[i].r*180f/255f<angle?new Color32(157,113,125,255):new Color32(255,224,197,255);
        preview.SetPixels32(pixels);preview.Apply();
    }
    static void Bake(string role){
        var tool=Path.GetFullPath("../../CharacterBridge/Tools/ToonLab");
        var proc=new System.Diagnostics.ProcessStartInfo(tool+"/.venv/Scripts/python.exe",
            "\""+tool+"/face.py\" \""+SourcePath(role)+"\" \""+Root(role)+"/Face\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,WorkingDirectory=tool};
        using var child=System.Diagnostics.Process.Start(proc);
        var errors=child.StandardError.ReadToEnd();
        child.WaitForExit();
        if(child.ExitCode!=0)throw new IOException(errors);
    }
    [MenuItem("CharacterBridge/卡通材质调试")]
    static void Open(){
        var win=GetWindow<CBToonLab>("卡通材质调试");win.minSize=new Vector2(430,540);
    }
    void OnGUI(){
        var roles=Roles();
        if(roles.Length==0){EditorGUILayout.HelpBox("请先构建展示模型。",MessageType.Info);return;}
        if(!mesh||settings==null)Init(roles[0]);
        scroll=EditorGUILayout.BeginScrollView(scroll);
        try{
            int next=EditorGUILayout.Popup("角色",Array.IndexOf(roles,id),roles);
            if(next>=0&&roles[next]!=id)Init(roles[next]);
            EditorGUILayout.LabelField($"{mesh.vertexCount:N0} 顶点   {src.triangles:N0} 三角形   {mesh.blendShapeCount} 形态键",EditorStyles.boldLabel);
            if(GUILayout.Button("检查网格与描边数据")){
                try{status=Audit(id);}catch(Exception ex){status=ex.Message;}
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("材质与描边  /  相对原始参数的倍率",EditorStyles.boldLabel);
            slot=EditorGUILayout.Popup("材质槽",slot,settings.slots.Select(x=>x.name).ToArray());
            var t=settings.slots[slot];var original=src.materials[slot];
            t.light=EditorGUILayout.Slider("亮度",t.light,.5f,1.5f);
            t.shade=EditorGUILayout.Slider("暗面颜色",t.shade,.5f,1.5f);
            if(!string.IsNullOrEmpty(original.normal))t.normal=EditorGUILayout.Slider("法线贴图强度",t.normal,0,2);
            if(visible[slot]>0)t.ink=EditorGUILayout.Slider($"几何描边 ({visible[slot]} 点)",t.ink,0,2);
            else if(HasInk)EditorGUILayout.LabelField("该材质的顶点已全部排除描边。");
            else EditorGUILayout.LabelField("当前模型没有独立几何描边通道。");
            settings.enabled=EditorGUILayout.Toggle("下次构建启用",settings.enabled);
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("保存角色配置")){
                    Directory.CreateDirectory(Root(id));
                    File.WriteAllText(FileName(id),JsonUtility.ToJson(settings,true));
                    status="已保存，下一次构建"+(settings.enabled?"应用倍率。":"使用原始参数。");
                }
                if(GUILayout.Button("重置全部倍率"))settings=Defaults(src.materials.Select(x=>x.name).ToArray());
            }
            EditorGUILayout.HelpBox(status,MessageType.Info);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("面部转光  /  UV 草稿预览",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("白色表示入影。按 30° 间隔修订 Keys，保持阴影随角度扩大。此图仅供制作，尚未接入运行时着色器。",MessageType.None);
            if(preview){
                float a=EditorGUILayout.Slider("光源角度",angle,0,180);
                if(angle!=a){angle=a;DrawMap();}
                GUI.DrawTexture(GUILayoutUtility.GetRect(200,260,GUILayout.ExpandWidth(true)),preview,ScaleMode.ScaleToFit);
            }
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("打开草稿目录")){Directory.CreateDirectory(Root(id));EditorUtility.RevealInFinder(Root(id)+"/Face");}
                if(GUILayout.Button("重烘阈值图")){
                    var keep=settings;int k=slot;
                    try{Bake(id);Init(id);settings=keep;slot=k;status="阈值图已更新。";}
                    catch(Exception ex){UDebug.LogException(ex);status=ex.Message;}
                }
            }
        }finally{EditorGUILayout.EndScrollView();}
    }

    static string Audit(string role){
        var m=GetMesh(role);var s=ReadSource(role);
        // Recipe.Bake appends corrective shapes. Source shapes must retain their original indices.
        if(m.subMeshCount!=s.materials.Length||m.triangles.Length!=s.triangles*3||
            m.blendShapeCount<s.shapes.Length||!s.shapes.SequenceEqual(Enumerable.Range(0,s.shapes.Length).Select(m.GetBlendShapeName)))
            throw new InvalidDataException("输入与 Mesh 不一致，请重建 "+role);
        var ink=new List<Vector4>();m.GetUVs(5,ink);
        var log=new List<string>{"slot,triangles,vertices,outlineVertices,excludedVertices,uvOutside01"};
        for(int i=0;i<m.subMeshCount;i++){
            var tr=m.GetTriangles(i);var v=tr.Distinct().ToArray();var uv=m.uv;
            int used=ink.Count==0?0:v.Count(k=>ink[k].w>0);
            int outside=v.Count(k=>uv[k].x<0||uv[k].x>1||uv[k].y<0||uv[k].y>1);
            log.Add($"{s.materials[i].name},{tr.Length/3},{v.Length},{used},{(ink.Count==0?0:v.Length-used)},{outside}");
        }
        Directory.CreateDirectory(Root(role));File.WriteAllLines(Root(role)+"/Mesh.csv",log);
        return $"{role}  {m.vertexCount} 顶点，{s.shapes.Length} 原始形态 + {m.blendShapeCount-s.shapes.Length} 修正形态，描边 {ink.Count(x=>x.w>0)} 顶点。见 Mesh.csv";
    }
    public static void Verify(){
        var roles=Roles();
        if(roles.Length==0)throw new Exception("Missing role");
        foreach(var role in roles){
            var message=Audit(role);var original=GetMesh(role);
            var m=Instantiate(original);
            var names=ReadSource(role).materials.Select(x=>x.name).ToArray();
            var mats=names.Select((x,i)=>Instantiate(AssetDatabase.LoadAssetAtPath<Material>($"Assets/Output/{role}/Surface{i}.mat"))).ToArray();
            var lab=CreateInstance<CBToonLab>();
            try{
                Bake(role);
                lab.Init(role);
                if(!lab.preview||lab.preview.width!=512||lab.preview.GetPixels32().Distinct().Count()<3)throw new Exception("UV preview");
                var test=Defaults(names);
                var lum=mats[0].GetFloat("_Brightness");test.slots[0].light=1.1f;
                var old=new List<Vector4>();original.GetUVs(5,old);
                if(old.Count>0)test.slots[0].ink=.75f;
                Apply(m,mats,JsonUtility.FromJson<Settings>(JsonUtility.ToJson(test)),false);
                if(!Mathf.Approximately(mats[0].GetFloat("_Brightness"),lum*1.1f))throw new Exception("Brightness");
                var now=new List<Vector4>();m.GetUVs(5,now);
                if(old.Count>0){
                    var first=new HashSet<int>(m.GetTriangles(0));
                    for(int k=0;k<old.Count;k++){
                        var expected=old[k];if(first.Contains(k))expected.w*=.75f;
                        if(now[k]!=expected)throw new Exception("Width");
                    }
                }
                for(int c=0;c<8;c++)if(c!=5){
                    var a=new List<Vector4>();var b=new List<Vector4>();m.GetUVs(c,a);original.GetUVs(c,b);
                    if(!a.SequenceEqual(b))throw new Exception("UV"+c);
                }
                if(!m.triangles.SequenceEqual(original.triangles)||m.blendShapeCount!=original.blendShapeCount)throw new Exception("Mesh");
                UDebug.Log("CB LAB PASS "+message);
            }finally{
                DestroyImmediate(lab);DestroyImmediate(m);foreach(var mat in mats)DestroyImmediate(mat);
            }
        }
    }
}
