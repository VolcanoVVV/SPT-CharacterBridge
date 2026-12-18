using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public static class CBWave25Tests {
 static void Check(bool ok,string item){if(!ok)throw new InvalidDataException("Wave25 "+item);}
 [MenuItem("CharacterBridge/检查工具/鸣潮 2.5 烘焙与预览")]
 public static void CheckAll(){
  var p=ScriptableObject.CreateInstance<CBStyleProfile>();
  var mesh=new Mesh();
  try{
   var v=CBGameShader.Set(CBStyleProfile.Presets.Single(s=>s.name=="混合光照/鸣潮"),CBGameShader.Generation.Second);
   p.style=v;v.wave25=true;
   // Off-centre UV, arbitrary eye separation. The slots intentionally share vertex indices.
   Vector3 center=new Vector3(.12f,1.04f,-.05f);float scale=.025f;
   mesh.vertices=new[]{new Vector3(-2,-2,1),new Vector3(2,-2,1),new Vector3(2,2,1),new Vector3(-2,2,1),
    new Vector3(-1,.35f,1.22f),new Vector3(1,.35f,1.22f),new Vector3(1,1.55f,1.22f),new Vector3(-1,1.55f,1.22f)}.Select(t=>center+scale*t).ToArray();
   mesh.normals=Enumerable.Repeat(Vector3.forward,8).ToArray();
   mesh.uv=new[]{new Vector2(.02f,.02f),new Vector2(.89f,.02f),new Vector2(.89f,.98f),new Vector2(.02f,.98f),Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
   mesh.subMeshCount=2;mesh.SetTriangles(new[]{0,1,2,2,3,0},0);mesh.SetTriangles(new[]{4,5,6,6,7,4},1);
   Vector4 anchor=center;anchor.w=scale;
   var model=new GameObject("FirstLook bake probe"){hideFlags=HideFlags.HideAndDontSave};
   try{
    var skin=model.AddComponent<SkinnedMeshRenderer>();skin.sharedMesh=mesh;
    p.slots=new[]{new CBStyleProfile.Slot{part=CBStyleProfile.Part.Face},new CBStyleProfile.Slot{part=CBStyleProfile.Part.Hair}};
    var plan=new[]{new CBFirstLook.Entry{bakeFace=true},new CBFirstLook.Entry{waveBangs=true,bakeRegion=true}};
    CBFirstLook.BakeWave(p,plan,skin,anchor);
    Check(p.slots[0].waveShadow&&p.slots[0].waveDetail&&p.slots[1].waveControl,"FirstLook ordering");
    plan[0].usePacked=true;
    bool conflict=false;
    try{CBFirstLook.BakeWave(p,plan,skin,anchor);}catch(InvalidDataException){conflict=true;}
    Check(conflict,"FirstLook conflict");
    Debug.Log("WAVE25 FIRSTLOOK PASS");
   }finally{Object.DestroyImmediate(model);}
   var maps=CBWave25Bake.Make(mesh,0,1,anchor,-.72f,new[]{1},256);
   Check(maps.field&&!maps.field.isDataSRGB&&maps.fringe&&!maps.fringe.isDataSRGB,"mask format");
   Check(maps.field==CBWave25Bake.Make(mesh,0,1,anchor,-.72f,null,256).field,"deterministic face");
   var control=CBWave25Bake.Make(mesh,1,3,Vector4.zero,0,null,128);
   Check(control.control&&!control.field,"hair");
   var uvs=mesh.uv;uvs[1].x=2;mesh.uv=uvs;
   bool blocked=false;
   try{CBWave25Bake.Make(mesh,0,1,anchor,-.72f,new[]{1},128);}catch(InvalidDataException){blocked=true;}
   Check(blocked,"tiled UV detection");
   CBWave25Studio.Palette(v);Check(v.waveRamp.height==10&&v.waveLut.height==16&&v.waveLut.mipmapCount==1,"palette");
   CBStyleCompiler.Prepare("Preview",true,v);
   var a=new Material(CBStyleCompiler.LoadDraft("Toon",v));var b=new Material(CBStyleCompiler.LoadDraft("Portrait",v));
   try{
    v.waveAnchor=anchor;
    p.slots=new[]{new CBStyleProfile.Slot{name="Face",part=CBStyleProfile.Part.Face,waveDetail=true,waveShadow=maps.fringe,layout=CBStyleProfile.Layout.FacePair,packed=maps.field}};
    CBStyleCompiler.Apply(a,p,0);
    Check(a.GetVector("_CB25Layout").y==2,"layout");
    var play=new CBWave25Preview();
    foreach(int fixture in new[]{4,5,6,7}){
     ToonPreview.Trial(a,fixture,play.rig,Vector3.up);play.Scene(a,fixture,Vector3.up);
     b.CopyPropertiesFromMaterial(a);
     Vector4 state=b.GetVector("_CBSceneState");
     Check(fixture==4?b.GetVector("_CBRigAxis").w==1:Mathf.Abs(state.x-play.mix)<.001f,"lighting");
     if(fixture==5)Check(state.y==1,"daylight");
     if(fixture==7)Check(state.y==0,"night");
     Check(b.GetTexture("_CB25Shadow")==maps.fringe&&b.GetTexture("_CB25LUT")==v.waveLut,"material copy");
    }
    v.wave25=false;CBStyleCompiler.Apply(a,p,0);Check(a.GetVector("_CB25Layout")==Vector4.zero,"fallback");
   }finally{Object.DestroyImmediate(a);Object.DestroyImmediate(b);}
   Debug.Log("WAVE25 SDK PASS masks, UV, fallback, day, night, studio, roof, channels");
  }finally{Object.DestroyImmediate(mesh);Object.DestroyImmediate(p);}
 }
}
