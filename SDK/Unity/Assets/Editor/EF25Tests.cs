using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public static class EF25Tests {
 static void Check(bool ok,string name){if(!ok)throw new InvalidDataException("Endfield 2.5 "+name);}
 [MenuItem("CharacterBridge/检查工具/终末地 2.5 烘焙与材质")]
 public static void CheckAll(){
  var p=ScriptableObject.CreateInstance<CBStyleProfile>();
  var mesh=new Mesh();var obj=new GameObject("EF25 bake test"){hideFlags=HideFlags.HideAndDontSave};
  try{
   var source=CBStyleProfile.Presets.Single(o=>o.name=="混合光照/明日方舟：终末地");
   var v=p.style=CBGameShader.Set(source,CBGameShader.Generation.Second);
   Check(!EF25Studio.Active(v),"default");
   v.ef25=true;v.sceneLight=true;
   Vector3 mid=new Vector3(.125f,1.31f,-.02f);
   const float scale=.034f;
   mesh.vertices=new[]{new Vector3(-2,-2,1),new Vector3(2,-2,1),new Vector3(2,2,1),new Vector3(-2,2,1),
    new Vector3(-1,.35f,1.22f),new Vector3(1,.35f,1.22f),new Vector3(1,1.55f,1.22f),new Vector3(-1,1.55f,1.22f)}.Select(t=>mid+scale*t).ToArray();
   mesh.normals=Enumerable.Repeat(Vector3.forward,8).ToArray();
   mesh.tangents=Enumerable.Repeat(new Vector4(1,0,0,1),8).ToArray();
   mesh.uv=new[]{Vector2.zero,Vector2.zero,Vector2.up,Vector2.up,Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
   mesh.subMeshCount=2;mesh.SetTriangles(new[]{0,1,2,2,3,0},0);mesh.SetTriangles(new[]{4,5,6,6,7,4},1);
   var sm=obj.AddComponent<SkinnedMeshRenderer>();sm.sharedMesh=mesh;
   Vector4 anchor=mid;anchor.w=scale;v.efAnchor=anchor;
   var face=new CBStyleProfile.Slot{name="Face",part=CBStyleProfile.Part.Face};
   var hair=new CBStyleProfile.Slot{name="Hair",part=CBStyleProfile.Part.Hair,efBangs=true};
   p.slots=new[]{face,hair};
   EF25Studio.Bake(sm,p,0);EF25Studio.Bake(sm,p,1);
   Check(face.efProjected&&face.efChart&&face.efCast&&hair.efChart&&mesh.uv[1]==Vector2.zero,"collapsed UV");
   var prior=face.efChart;EF25Studio.Bake(sm,p,0);Check(prior==face.efChart,"repeat bake");
   EF25Studio.Tables(v);
   Check(v.efColor.height==16&&v.efSilk.height==32&&!v.efColor.isDataSRGB,"tables");
   var controls=EF25Studio.Controls(new[]{1,2,3,4,5,6,7,8,9},6);
   Check(controls.Length==6&&controls.Select(o=>o.id).Distinct().Count()==6&&EF25Studio.Controls(new[]{1},0).Length==0,"capacity");
   var many=EF25Studio.Controls(Enumerable.Repeat(6,65).ToArray(),48);
   Check(many.Length==9&&many.All(o=>o.also.Length<=31)&&many.Select(o=>o.id).Distinct().Count()==9,"large role");
   Check(!controls.SelectMany(o=>o.also).Any(i=>i==4||i==8),"exclusions");
   var cloth=new CBStyleProfile.Slot{name="Leather",endfieldRegion=CBEndfield.Region.Cloth};
   p.slots[1]=cloth;
   var uv=mesh.uv;uv[5].x=uv[6].x=1.9f;mesh.uv=uv;
   EF25Studio.Bake(sm,p,1);
   Check(cloth.efChart&&cloth.efChartST.x==.5f&&EF25Studio.Suggest(cloth)==EF25Studio.Finish.Leather,"UV tile");
   foreach(int version in new[]{25,26,27,28,30,31,40,41,42,43})
   foreach(bool scene in new[]{true,false}){
    bool realism=version>=26;v.ef43=version>=43;v.ef42=version>=42;v.ef41=version>=41;v.ef40=version>=40;v.ef31=version>=31;v.ef30=version>=30;v.ef28=version>=28;v.ef27=version>=27;v.ef26=realism;
    v.ef26Light=new Vector4(.91f,.89f,.7f,1.07f);
    v.sceneLight=scene;
    CBStyleCompiler.Prepare("Preview",true,v);
    foreach(var pass in new[]{"Toon","Portrait"}){
     var sh=CBStyleCompiler.LoadDraft(pass,v);
     var m=new Material(sh);
     try{
      for(int i=0;i<m.passCount;i++)ShaderUtil.CompilePass(m,i,true);
      Check(!ShaderUtil.ShaderHasError(sh)&&sh.isSupported,sh.name);
      CBStyleCompiler.Apply(m,p,0);
      Check(m.GetTag("CBEndfieldVersion",false)==(v.ef43?"4.3":v.ef42?"4.2":v.ef41?"4.1":v.ef40?"4.0":v.ef31?"3.1":v.ef30?"3.0":v.ef28?"2.8":v.ef27?"2.7":realism?"2.6":"2.5"),"version");
      Check(m.HasProperty("_EF30Light")==v.ef30,"3.0 opt in");
      Check(m.HasProperty("_EF43Hair")==v.ef43,"4.3 opt in");
      if(v.ef43)Check(m.GetVector("_EF43Hair")==Vector4.zero,"non-hair protected");
      Check(m.HasProperty("_EF42Mix")==v.ef42,"4.2 opt in");
      if(v.ef42)Check(m.GetVector("_CBStrokeStyle").x>0,"4.2 missing ink");
      Check(m.HasProperty("_EF41Mix")==v.ef41,"4.1 opt in");
      if(v.ef41)Check(m.GetVector("_EF41Mix")==Vector4.zero,"4.1 missing atlas");
      Check(m.HasProperty("_EF40Mix")==v.ef40,"4.0 opt in");
      if(v.ef40)Check(m.GetVector("_EF40Mix")==Vector4.zero,"missing maps fallback");
      Check(m.HasProperty("_EF31Detail")==v.ef31,"3.1 opt in");
      Check((m.FindPass("FibreShell")>=0)==(pass=="Portrait"&&v.ef31),"shell pass");
      if(v.ef30)Check(m.GetTexture("_EF30Diffusion")==EF30Studio.Table()&&m.GetVector("_EF30Material")==Vector4.one,"3.0 settings");
      Check(m.HasProperty("_EF28Skin")==v.ef28,"skin opt in");
      if(v.ef28)Check(m.GetVector("_EF28Skin")==v.ef28Skin,"skin values");
      Check(m.HasProperty("_EF27Response")==v.ef27,"contact opt in");
      Check(m.HasProperty("_EF26Light")==realism,"opt in");
      if(realism)Check(m.GetVector("_EF26Light")==v.ef26Light,"response values");
      Check(m.GetVector("_EF25Layout").z==2&&m.GetTexture("_EF25Cast")==face.efCast,"face");
      foreach(EF25Studio.Finish f in Enum.GetValues(typeof(EF25Studio.Finish))){
       cloth.efFinish=f;EF25Studio.Assign(m,v,cloth);
       Check(m.GetVector("_EF25Layout").y==(int)EF25Studio.Suggest(cloth),"finish "+f);
      }
      cloth.efSkip=true;EF25Studio.Assign(m,v,cloth);Check(m.GetVector("_EF25Layout").x==0&&m.GetVector("_EF25Tune").x==0,"skip");cloth.efSkip=false;
     }finally{Object.DestroyImmediate(m);}
    }
   }
   v.ef25=false;
   Check(!CBStyleCompiler.ShaderSource("Portrait","Hidden/EF25Test/",false,v).Contains("CBEndfieldVersion"),"legacy");
   Check(!CBStyleCompiler.ShaderSource("Toon","Hidden/EF26Test/",false,v).Contains("CB_EF26"),"legacy define");
   Debug.Log("EF25 SELF PASS");
   Debug.Log("EF26 SELF PASS");Debug.Log("EF27 SELF PASS");Debug.Log("EF28 SELF PASS");EF30Studio.Test();Debug.Log("EF30 SELF PASS");Debug.Log("EF31 SELF PASS");Debug.Log("EF40 SELF PASS");Debug.Log("EF41 SELF PASS");Debug.Log("EF42 SELF PASS");Debug.Log("EF43 SELF PASS");
  }finally{Object.DestroyImmediate(obj);Object.DestroyImmediate(mesh);Object.DestroyImmediate(p);}
 }
}
