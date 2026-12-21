using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Object=UnityEngine.Object;
using Layout=CBStyleProfile.Layout;

// Safe checks for the authoring assembly. No writes to recipe or output folders.
public static class CBStyleTests {
 static void Check(bool ok,string item){if(!ok)throw new InvalidDataException("Shader Studio: "+item);}
 [MenuItem("CharacterBridge/检查工具/材质工作室自检")]
 public static void CheckStudio(){
  var samples=new[]{"T_Hair_BaseColor","Hair_NormalGL","Hair_ORM","Face_LightMap","T_Face_D","Face_Albedo","T_Hair_Emissive","布料_法线","Eye_RMA","T_Hair_Ramp"}
    .Select(n=>new Texture2D(2,2){name=n}).ToArray();
  try{
   var slots=CBTextureMatch.Scan(new[]{"MI_Hair","Face","布料","Eye","Unknown"},null,samples,true);
   Check(slots[0].color==samples[0]&&slots[0].normal==samples[1]&&slots[0].positiveY,"normal");
   Check(slots[0].layout==Layout.ORM&&slots[0].packed==samples[2]&&slots[0].emission==samples[6]&&slots[0].ramp==samples[9],"surface");
   Check(!slots[1].color&&!slots[1].packed&&slots[1].note.Contains("LightMap"),"tie and unknown");
   Check(slots[2].normal==samples[7]&&slots[3].layout==Layout.RMA&&!slots[4].color,"language and fallback");
   var p=ScriptableObject.CreateInstance<CBStyleProfile>();
   try{
    p.slots=slots;
    p.style=CBStyleProfile.Presets[0].Copy();
    bool blocked=false;
    try{CBStyleCompiler.Validate(p,new[]{"Face","MI_Hair","布料","Eye","Unknown"});}catch(InvalidDataException){blocked=true;}
    Check(blocked,"changed slot order");
    CBStyleCompiler.Prepare("Preview",true);
    var toon=new Material(CBStyleCompiler.LoadDraft("Toon"));
    var portrait=new Material(CBStyleCompiler.LoadDraft("Portrait"));
    try{
     var trial=new com.volcano.characterbridge.LightingRig();
     for(int mode=4;mode<=7;mode++){
      ToonPreview.Trial(toon,mode,trial,Vector3.up);
      portrait.CopyPropertiesFromMaterial(toon);
      Check(portrait.GetVector("_CBRigCurve").x>0&&portrait.GetVector("_CBRigAxis").w==(mode==4?1:0),"fixture "+mode);
      if(mode>4)Check(portrait.GetVector("_CBLampTest").w>.7f,"environment "+mode);
     }
     Debug.Log("LIGHT PASS draft studio, day, interior, night");
     p.slots=new[]{new CBStyleProfile.Slot{name="Hair"}};
     foreach(var preset in CBStyleProfile.Presets){
      var publish=preset.endfield?CBGameShader.Set(preset,CBGameShader.Generation.Second):preset;
      var code=CBStyleCompiler.ShaderSource("Portrait","CharacterBridge/Role/QA/",false,publish);
      string contract=preset.endfield?"EF30":"PremulRGBA";
      Check(code.Contains("\"CBLightRig\"=\"1\"")&&code.Contains("\"CBComposite\"=\""+contract+"\""),"rig tags "+preset.name);
      Check(code.Contains("\"CBEnvironment\"=\"1\"")==preset.sceneLight&&code.Contains("#define CB_STUDIO_SCENE 1")==preset.sceneLight,"scene tag "+preset.name);
      Check(code.Contains("\"CBSceneResponse\"=\""+(preset.sceneLight?"2":"0")+"\""),"scene receiver opt-out");
      Check(!code.Contains("_CBTestSky")&&!code.Contains("_CBRigAxis (")&&!code.Contains("#define CB_SCENE_DRAFT"),"no draft uniforms");
      p.style=preset;
      CBStyleCompiler.Apply(toon,p,0);
      portrait.CopyPropertiesFromMaterial(toon);
      Check(portrait.FindPass("ArtInkGuide")>=0&&portrait.FindPass("ArtInkTrace")>=0,"art passes");
      Check(portrait.GetVector("_CBStrokeStyle").x==(preset.artInk?3:0),"hair zone "+preset.name);
      bool paint=preset.name=="经典卡通/原神"||preset.name=="混合光照/异环";
      Check(preset.artInk==(preset.name=="混合光照/鸣潮"||paint),"opt-in "+preset.name);
      Check(code.Contains("#define CB_DIRECTED_PAINT 1")==paint,"technique "+preset.name);
      Check(code.Contains("#define CB_GI_PAINT 1")==(preset.technique==CBStyleProfile.Look.Technique.Genshin),"GI variant "+preset.name);
      Check(code.Contains("#define CB_NTE_PAINT 1")==(preset.technique==CBStyleProfile.Look.Technique.NTE),"NTE variant "+preset.name);
      Check(portrait.GetVector("_CBPaintMode").x==(paint?(preset.name=="经典卡通/原神"?1:2):0),"paint ABI "+preset.name);
      Check(portrait.GetVector("_CBLightShape")==preset.light&&portrait.GetVector("_CBPart").y==1,"portrait "+preset.name);
      Check(portrait.GetVector("_CBWaveShape").x==0,"hair face mask");
      Check(portrait.GetVector("_CBWaveTone")==preset.waveTone,"tone transfer "+preset.name);
      Check((preset.waveTone.x>0)==(preset.name=="混合光照/鸣潮"),"tone opt-in "+preset.name);
      Check(preset.waveTone.x<=0||preset.sceneLight,"wave scene response");
      p.slots[0].part=CBStyleProfile.Part.Face;
      CBStyleCompiler.Apply(toon,p,0);portrait.CopyPropertiesFromMaterial(toon);
      Check(toon.GetVector("_CBStrokeStyle").x==(preset.artInk?1:0),"face zone "+preset.name);
      Check(portrait.GetVector("_CBWaveShape").x==(preset.waveFace?1:0),"wave face "+preset.name);
      p.slots[0].part=CBStyleProfile.Part.Eye;
      p.slots[0].separateSclera=true;
      CBStyleCompiler.Apply(toon,p,0);
      Check(toon.GetVector("_CBWaveShape").x==(preset.waveFace?2:0),"wave sclera "+preset.name);
      Check(toon.GetVector("_CBStrokeStyle").x==(preset.artInk?8:0),"protect "+preset.name);
      p.slots[0].separateSclera=false;
      CBStyleCompiler.Apply(toon,p,0);
      Check(toon.GetVector("_CBWaveShape").x==0,"iris "+preset.name);
      p.slots[0].part=CBStyleProfile.Part.Auto;
     }
     Check((int)Layout.FaceSDF==6 && (int)Layout.HairP==7 && (int)Layout.ToonAtlas==8 && (int)Layout.FaceSDFReverse==9,"map layout ABI");
     Check(portrait.FindPass("VisiblePortrait")==0&&portrait.FindPass("CompositePortrait")==1,"pass order");
     p.style=CBStyleProfile.Presets.Single(v=>v.artInk&&v.waveFace).Copy();
     p.slots[0].inkZone=CBArtInk.Zone.Trim;p.slots[0].inkOverride=true;
     p.slots[0].inkTint=new Vector4(.2f,.25f,.3f,1.6f);
     CBStyleCompiler.Apply(toon,p,0);
     Check(toon.GetVector("_CBStrokeTint")==p.slots[0].inkTint&&toon.GetVector("_CBStrokeStyle").x==5,"custom tint");
     Check(CBArtInk.Classify("前发")==CBArtInk.Zone.Hair&&CBArtInk.Classify("チェーンmetal")==CBArtInk.Zone.Metal&&
           CBArtInk.Classify("Ribbon")==CBArtInk.Zone.Trim&&CBArtInk.Classify("eyebrow")==CBArtInk.Zone.Protect,"zones");
    }finally{Object.DestroyImmediate(toon);Object.DestroyImmediate(portrait);}
   }finally{Object.DestroyImmediate(p);}
  }finally{foreach(var t in samples)Object.DestroyImmediate(t);}
  var aux=new[]{"HairHN","HairP","ClothP","Face_SDF","Tail_P"}.Select(n=>new Texture2D(2,2){name=n}).ToArray();
  try{
   var match=CBTextureMatch.Scan(new[]{"Hair","Cloth","Face","Tail"},null,aux,true);
   Check(match[0].normal==aux[0]&&match[0].layout==Layout.HairP&&match[0].packed==aux[1],"hair guides");
   Check(match[1].layout==Layout.Mask&&match[2].layout==Layout.FaceSDF&&match[3].packed==null,"packed maps and unknowns");
   Check(CBStyleProfile.Presets.Count(t=>t.endfield)==1,"single Endfield preset");
   var draft=ScriptableObject.CreateInstance<CBStyleProfile>();
   var tm=new Material(CBStyleCompiler.LoadDraft("Toon"));var pm=new Material(CBStyleCompiler.LoadDraft("Portrait"));
   try{
    draft.style=CBStyleProfile.Presets.Single(t=>t.endfield).Copy();
    foreach(var region in Enum.GetValues(typeof(CBEndfield.Region)).Cast<CBEndfield.Region>()){
     draft.slots=new[]{new CBStyleProfile.Slot{name="Example",endfieldRegion=region}};
     CBStyleCompiler.Apply(tm,draft,0);pm.CopyPropertiesFromMaterial(tm);
     Check(pm.GetVector("_EFGrade").x==1&&pm.GetVector("_EFRegion").x==(int)CBEndfield.Classify(draft.slots[0]),"region transfer");
    }
    draft.style=CBStyleProfile.Presets[0].Copy();
    CBStyleCompiler.Apply(tm,draft,0);
    Check(tm.GetVector("_EFGrade").x==0,"reset when changing presets");
   }finally{Object.DestroyImmediate(tm);Object.DestroyImmediate(pm);Object.DestroyImmediate(draft);}
  }finally{foreach(var t in aux)Object.DestroyImmediate(t);}
  Debug.Log("STUDIO PASS layouts, ambiguity, slot ordering, portrait copy, presets="+CBStyleProfile.Presets.Length);
 }
}
