using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
using Part=CBStyleProfile.Part;

// Editor only. Synthesise a self-contained API 2 pair from the existing pass templates.
// No pass indices, client-side keywords, or shader bundle dependency changes.
public static class CBStyleCompiler {
 const string Root="Assets/CBGenerated/";
 public static string ProfilePath(string id)=>"Assets/Recipes/"+id+"/RenderStyle.asset";
 public static CBStyleProfile Active(string id){
  var p=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(ProfilePath(id));
  if(!p||!p.enabledForBuild)return null;
  if(p.role!=id||p.style==null||string.IsNullOrEmpty(p.style.name))throw new InvalidDataException("渲染风格文件与角色不符或缺少预设，请重新保存。角色 "+id);
  return p;
 }
 static string Folder(string id){
  if(string.IsNullOrEmpty(id)||!id.All(char.IsLetterOrDigit))throw new InvalidDataException("角色编号只能使用字母和数字");
  return Root+"Roles/"+id+"/";
 }
 public static string ShaderPath(string id,string file)=>Folder(id)+file+".shader";
 static string DraftFolder(CBStyleProfile.Look style){
  var key=CBGameShader.Key(style);
  return Root+"Draft/"+(key==null?"":"Gen2/"+key+(style.ef50?"-5.0":style.nte3?"-3.0":style.faceShadow2?"-Face2":"")+(style.sceneLight?"/":"-Unlit/"));
 }
 static string Draft(string file,CBStyleProfile.Look style)=>DraftFolder(style)+file+".shader";
 public static string Settings(string id){
  var original=RoleSettings.PathFor(id);
  if(File.Exists(original)||!Active(id))return original;
  var path=Folder(id)+"RoleSettings.json";
  Write(path,"{\"version\":1,\"label\":\""+id+"\",\"controls\":[]}");
  return path;
 }
 static void Write(string path,string text){
  if(File.Exists(path)&&File.ReadAllText(path)==text)return;
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  File.WriteAllText(path,text);
  AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
 }
 const string Properties=@"
  _CBWaveTone (""鸣潮色调、冷光、曝光和暗面"",Vector)=(0,1,.96,.8)
  _CBLightShape (""色带、阈值、连续性和包裹度"",Vector)=(.1,0,.3,.25)
  _CBFinishShape (""光泽、指数、边缘光和发丝"",Vector)=(.15,32,.05,.55)
  _CBChroma (""饱和度、对比度、曝光和自发光"",Vector)=(1,1,1,1)
  _CBShadowColor (""阴影颜色与混合量"",Vector)=(.8,.75,.84,.5)
  _CBPaintMode (""着色模型、眼睛"",Vector)=(0,0,0,0)
  _CBMapOptions (""排列、自发光、色带和法线Y"",Vector)=(0,0,0,-1)
  _CBPart (""脸部、头发、金属和皮肤"",Vector)=(0,0,0,0)
  _CBPacked (""表面数据"",2D)=""white""{}
  _CBEmission (""自发光"",2D)=""black""{}
  _CBRamp (""横向明暗色带"",2D)=""white""{}
";
 internal static string ShaderSource(string file,string prefix,bool draft,CBStyleProfile.Look style,bool restV2=false){
   if(!draft&&style?.endfield==true&&CBGameShader.Key(style)!="Endfield")
    throw new InvalidDataException("旧终末地只供兼容预览。请用二代终末地 4.3 或 5.0 发布。");
   var modules=CBRenderModules.Resolve(style);
   var key=CBGameShader.Key(style);
   if(key==null&&(style?.nte3==true||style?.faceShadow2==true))throw new InvalidDataException("方向脸影需使用独立二代着色器");
   var scope=key==null?null:new CBShaderIsolation(key,ef50:style.ef50,restV2:restV2,face2:style.faceShadow2,nte3:style.nte3,
    light3:file=="Portrait"&&CBFaceScene.Enabled(style));
   var text=scope==null?File.ReadAllText("Assets/"+file+".shader"):scope.Template(file);
   bool legacyDraft=draft&&CBGameShader.Key(style)==null;
   bool ef=legacyDraft||style?.endfield==true;
   text=text.Replace("Shader \"CharacterBridge/","Shader \""+prefix)
    .Replace("Properties {","Properties {"+Properties+(modules.Actor?ActorWater.Properties:"")+(ef?CBEndfield.Properties:""));
   if(EF25Studio.Active(style)){
    string efProps=EF25Studio.Props+(style.ef50?EF50Studio.Properties:"");
    if(style.ef43){
     if(!style.ef42)throw new InvalidDataException("4.3 需要 4.2");
     efProps+="  _EF43Hair (\"银发、柔光、透射、渐隐长度\",Vector)=(0,0,0,0)\n";
     text=text.Replace("#include \"Assets/ArtInk.cginc\"","#define CB_EF43 1\n   #include \"Assets/ArtInk.cginc\"");
    }
    if(style.ef42){
     if(!style.ef41)throw new InvalidDataException("4.2 需要 4.1");
     efProps+="  [HideInInspector] _EF42HasPile (\"Pile\",Float)=0\n  _EF42Mix (\"轮廓、发质、投影、绒边\",Vector)=(1,1,1,1)\n";
     text=text.Replace("#include \"Assets/ArtInk.cginc\"","#define CB_EF42 1\n   #include \"Assets/ArtInk.cginc\"");
    }
    if(style.ef41){
     if(!style.ef40)throw new InvalidDataException("4.1 需要 4.0 资源基础");
     efProps+=@"  _EF41Mix (""透光、梢端、高光、遮蔽"",Vector)=(0,0,0,0)
  [HideInInspector] _EF41Source (""Alpha、SW、刘海、有效性"",Vector)=(0,0,0,0)
  [NoScaleOffset] _EF41Mask (""发束光学遮罩"",2D)=""white""{}
";
    }
    if(style.ef40){
     if(!style.ef31)throw new InvalidDataException("4.0 需要 3.1 基础层");
     efProps+=@"  _EF40Mix (""材质、皮肤、发眼、绒毛"",Vector)=(0,0,0,0)
  [HideInInspector] _EF40Flags (""P、局部、色带、绒毛"",Vector)=(0,0,0,0)
  [NoScaleOffset] _EF40RD (""漫反射"",2D)=""white""{}
  [NoScaleOffset] _EF40RS (""高光"",2D)=""white""{}
  [NoScaleOffset] _EF40Detail (""区域细节"",2D)=""gray""{}
  [NoScaleOffset] _EF40LUT (""肤色"",2D)=""gray""{}
  [NoScaleOffset] _EF40Fur (""绒毛密度"",2D)=""gray""{}
";
    }
    if(style.ef31){
     if(!style.ef30)throw new InvalidDataException("3.1 需要 3.0 角色光照");
     efProps+=@"  _EF31Detail (""鼻影、发梢、投影、绒边"",Vector)=(1,1,1,1)
  [HideInInspector] _EF31Fibre (""Shared fibre submesh"",Float)=0
  _EF31NoseHeight (""鼻尖相对高度"",Float)=-.74
";
     if(file=="Portrait"){
      int at=text.LastIndexOf('}',text.LastIndexOf("Fallback",StringComparison.Ordinal));
      text=text.Insert(at,@" Pass {
   Name ""FibreShell""
   Cull Front ZTest LEqual ZWrite Off
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex FleeceVertex
   #pragma fragment FleeceFragment
   #include ""PortraitSurface.cginc""
   // A single expanded back shell. Depth rejects its interior. World length,
   // projected width and the material weight all limit its extent.
   VOut FleeceVertex(VIn v){
    VOut o=vertLook(v);
    float3 dir=normalize(o.normal+1.e-7);
    float d=max(.02,o.pos.w);
    float height=_ScreenParams.y*abs(UNITY_MATRIX_P._m11);
    bool tail=_EF31Fibre>.5;
    if(tail&&v.pm.y>=0){o.pos=float4(0,0,0,1);o.pm.w=0;return o;}
    float size=min(tail?.0021:.0022,13*d/max(height,1));
    float fade=1-smoothstep(7,12,d*min(1,1.73205/max(.01,abs(UNITY_MATRIX_P._m11))));
    float strength=saturate(_EF31Detail.w*_EF30Material.z*_EF25Tune.z*_EF25Tune.x*_EFGrade.x);
    float seed=dot(v.rest.xyz,float3(173,373,421));
    float amount=.76+.24*sin(seed);
    float3 offset=dir*size*amount*fade*strength;
    o.pos=UnityWorldToClipPos(o.wp+offset);
    o.pm.w=fade*strength;
    return o;
   }
   #ifdef CB_EF40
   // Emit a denser undercoat only for near shots. Same draw, no additional CPU traversal.
   #ifdef CB_EF42
   [maxvertexcount(9)]
   #else
   [maxvertexcount(6)]
   #endif
   void E40Shell(triangle VOut inputTri[3], inout TriangleStream<VOut> stream){
    if(max(inputTri[0].pm.w,max(inputTri[1].pm.w,inputTri[2].pm.w))<=0)return;
    float close=(1-smoothstep(1.3,3.8,inputTri[0].pos.w/max(1,abs(UNITY_MATRIX_P._m11))))*_EF40Mix.w;
    [unroll] for(int j=0;j<2;j++){
     if(j==0&&close<.003)continue;
     [unroll] for(int k=0;k<3;k++){
      VOut o=inputTri[k];
      if(j==0){o.pos=lerp(UnityWorldToClipPos(o.wp),o.pos,.56);o.pm.w*=close*.78;}
      o.pm.y=j;
      stream.Append(o);
     }
     stream.RestartStrip();
    }
    #ifdef CB_EF42
    // An independent outer tip on near fleece only. Displace in the bind
    // frame at the vertex stage; never displace the eye or the shadow pass.
    if(close*_EF42Mix.w>.003&&_EF31Fibre<.5){
     [unroll] for(int u=0;u<3;u++){
      VOut f=inputTri[u];
      float4 origin=UnityWorldToClipPos(f.wp);
      float phase=dot(f.rest.xyz,float3(317,177,299));
      float tuft=.84+.16*sin(phase);
      f.pos=lerp(origin,f.pos,1+1.27*tuft*_EF42Mix.w);
      float3 down=mul((float3x3)UNITY_MATRIX_V,float3(0,-1,0));
      f.pos.xy+=down.xy*float2(UNITY_MATRIX_P._m00,abs(UNITY_MATRIX_P._m11))*min(.0046,24*origin.w/max(1,_ScreenParams.y*abs(UNITY_MATRIX_P._m11)))*tuft*close*f.pm.w*_EF42Mix.w;
      f.pm.y=2;f.pm.w*=close*_EF42Mix.w;
      stream.Append(f);
     }
     stream.RestartStrip();
    }
    #endif
   }
   #endif
   half4 FleeceFragment(VOut i):SV_Target {
    float3 n=normalize(i.normal+1.e-7);
    float3 v=normalize(UnityWorldSpaceViewDir(i.wp)+1.e-7);
    float f=abs(dot(n,v));
    float2 g=(i.rest.xy+float2(.42,.65)*i.rest.z)*float2(1090,870);
    float footprint=max(fwidth(g.x),fwidth(g.y));
    float fibre=E30Grain(g)*(1-smoothstep(.9,3.2,footprint));
    float bunch=E30Grain(g*.27+1.3)*(1-smoothstep(1.1,4.5,footprint));
    float density=saturate(.43+fibre*.84+bunch*.53);
    #ifdef CB_EF40
    if(_EF40Mix.w>0){
     float mask=E40Pile(i.rest.xyz);
     float coverage=smoothstep(.19,.78,mask+.31*fibre+.24*bunch-.09*i.pm.y);
     density=lerp(density,coverage*1.36,_EF40Mix.w);
    }
    #endif
    float alpha=density*i.pm.w*(1-smoothstep(.10,.62,f))*.46;
    #ifdef CB_EF42
    if(i.pm.y>1.5){
     float2 flow=(i.rest.xy+i.rest.z*float2(.58,-.09))*float2(810,133);
     flow.x+=.42*sin(flow.y*1.43);
     float fade=1-smoothstep(.53,1.76,fwidth(flow.x));
     float strand=E30Grain(flow)*fade;
     float cluster=E30Grain(flow*.36);
     float tuft=smoothstep(.36,.75,.44+.78*strand+.27*cluster+.13*density);
     alpha=tuft*i.pm.w*(1-smoothstep(.20,.94,f))*.84;
    }
    #endif
    clip(alpha-.003);
    float3 viewN=normalize(n+v*max(0,-dot(n,v))+1.e-6);
    float3 key=E25Light(mul(float3(.42,.74,.56),(float3x3)UNITY_MATRIX_V),i.wp);
    float wrap=saturate(.58+.42*dot(viewN,key));
    float3 dye=tex2D(_MainTex,i.uv.xy).rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
     dye=LinearToGammaSpace(dye);
    #endif
    float3 c=dye*lerp(float3(.65,.675,.76),float3(1,.995,1.01),wrap);
    c*=.92+.08*saturate(i.pm.x);
    #ifdef CB_EF40
    c*=1-.135*(1-min(i.pm.y,1))*_EF40Mix.w;
    #ifdef CB_EF42
    c*=1-.12*_EF42Mix.w*(1-smoothstep(.04,.45,f));
    #endif
    #endif
    #ifdef CB_STUDIO_SCENE
     c=CBReceiveEnvironment(c,i.wp,viewN,v,0,_EFLight.w);
    #endif
    alpha*=smoothstep(.035,.33,E25Y(dye));
    alpha*=CBMmdOpacity(i.uv.xy,n,v,1);
    return CBScenePixel(CBOutput(CBRigPaint(c,viewN,v,_StudioGain)),i.wp,viewN)*alpha;
   }
   ENDCG
  }
");
     }
    }
    if(style.ef40&&file=="Portrait")
     text=text.Replace("\r\n","\n").Replace("#pragma target 3.5\n   #pragma vertex FleeceVertex","#pragma target 4.0\n   #pragma geometry E40Shell\n#define CB_EF40_SHELL 1\n   #pragma vertex FleeceVertex");
    if(style.ef30){
     if(!style.ef28)throw new InvalidDataException("终末地 3.0 需要 2.8 皮肤数据");
     efProps+=@"  _EF30Light (""环境、五官、头发、皮肤"",Vector)=(1,1,1,1)
  _EF30Material (""工业、接触、绒毛、色调"",Vector)=(1,1,1,1)
  [NoScaleOffset] _EF30Diffusion (""皮肤预积分"",2D)=""gray""{}
";
     text=text.Replace("\"CBComposite\"=\"PremulRGBA\"","\"CBComposite\"=\"EF30\"");
     if(file=="Portrait")text=text.Replace("half4 portrait=tex2D(_MainTex,i.uv);","#include \"Assets/CBStyles/Gen2/EF30AA.cginc\"");
    }
    if(style.ef28){
     if(!style.ef27)throw new InvalidDataException("2.8 需要 2.7 环境与接触");
     efProps+=@"  _EF28Skin (""皮肤扩散、肤色、柔光、透光"",Vector)=(1,1,1,1)
";
    }
    if(style.ef27){
     if(!style.ef26)throw new InvalidDataException("2.7 需要 2.6 半写实材质");
     efProps+=@"  _EF27Response (""环境反射、近场遮蔽、发梢透光、皮肤层次"",Vector)=(1,1,1,1)
";
    }
    if(style.ef26)efProps+=@"  _EF26Light (""深色密度、材质反射、轮廓光、明暗塑形"",Vector)=(1,1,1,1)
";
    if(draft&&style.sceneLight)efProps+=@"  [HideInInspector] _CBSceneState (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneSky (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneFloor (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneAxis (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneSun (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBReceiver (""Preview"",Vector)=(0,0,0,0)
";
    text=text.Replace("Properties {","Properties {"+efProps);
    // CBEndfieldVersion is the rain/geometry ABI consumed by released clients.
    text=text.Replace("Tags {","Tags { \"CBEndfieldVersion\"=\"4.3\" \"CBEndfieldShader\"=\""+(style.ef50?"5.0":"4.3")+"\" ");
   }
   if(CBGameShader.Key(style)=="WutheringWaves"){
    string waveProps=@"
  [HideInInspector] _CB25Layout (""Wave 2.5 / Face / Control / Ramp row"",Vector)=(0,0,0,0)
  _CB25Mix (""色带 / 调色 / 接触 / 刘海"",Vector)=(0,0,0,0)
  _CB25Art (""渐变 / 补光 / 演出 / 调试"",Vector)=(0,0,0,0)
  [NoScaleOffset] _CB25Control (""材质控制图"",2D)=""white""{}
  [NoScaleOffset] _CB25Shadow (""刘海及接触遮罩"",2D)=""black""{}
  [NoScaleOffset] _CB25Ramp (""五区双层色带"",2D)=""white""{}
  [NoScaleOffset] _CB25LUT (""角色独立调色"",2D)=""white""{}
";
    if(draft&&style.sceneLight)waveProps+=@"  [HideInInspector] _CBSceneState (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneSky (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneFloor (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneAxis (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBSceneSun (""Preview"",Vector)=(0,0,0,0)
  [HideInInspector] _CBReceiver (""Preview"",Vector)=(0,0,0,0)
";
    text=text.Replace("Properties {","Properties {"+waveProps);
   }
   bool scene=file=="Portrait"&&(legacyDraft||style?.sceneLight==true);
   if(draft)text=text.Replace("Properties {","Properties {\n [HideInInspector] _CBRigAxis (\"Rig axis\",Vector)=(0,0,0,0)\n [HideInInspector] _CBRigCurve (\"Rig curve\",Vector)=(0,0,0,0)\n [HideInInspector] _CBTestSky (\"Sky\",Vector)=(.042,.105,.201,0)\n [HideInInspector] _CBTestFloor (\"Bounce\",Vector)=(.042,.105,.201,0)\n [HideInInspector] _CBTestSun (\"Sun\",Vector)=(1,1,1,0)\n [HideInInspector] _CBLampTest (\"Test\",Vector)=(0,0,0,0)\n [HideInInspector] _CBLampColor (\"Test color\",Vector)=(0,0,0,0)\n");
   if(CBGameShader.Key(style)!=null){
    int sub=text.IndexOf("SubShader",StringComparison.Ordinal);
    int tags=text.IndexOf("Tags",sub,StringComparison.Ordinal);
    int brace=text.IndexOf('{',tags);
    if(brace<0)throw new InvalidDataException("未找到子着色器标签");
    text=text.Insert(brace+1,modules.Tags()+" \"CBGameShader\"=\""+CBGameShader.Key(style)+"\" \"CBShaderGeneration\"=\"2\" ");
   }
   if(file=="Portrait"&&CBGameShader.Key(style)=="StarRail")
    text=text.Replace("#define CB_INK_TRACE 1","#define CB_GAME_StarRail 1\n   #define CB_INK_TRACE 1");
   if(file=="Portrait"&&!draft){
    if(!text.Contains("\"CBComposite\"="))throw new InvalidDataException("Missing portrait composite tag");
    if(!scene)text=text.Replace("\"CBSceneResponse\"=\"2\"","\"CBSceneResponse\"=\"0\"");
    var tags="\"CBLightRig\"=\"1\" "+(scene?"\"CBEnvironment\"=\"1\" ":"");
    text=text.Replace("\"CBComposite\"=",tags+"\"CBComposite\"=");
   }
   foreach(string include in new[]{"Palette","PortraitSurface","ActorShadows","WaterFilm","SilkFiber","Hosiery"}){
    string enable=include=="Palette"||include=="PortraitSurface"?"#define CB_STUDIO_RENDER 1\n":"";
    if(enable.Length>0){
     enable+=CBGameShader.Tag(style)+modules.Defines();
     if(EF25Studio.Active(style)){
      if(style.ef50)enable+="#define CB_EF50 1\n";
      enable+="#define CB_EF25 1\n";
      if(style.ef43){
       enable+="#define CB_EF43 1\n";
      }
      if(style.ef42)enable+="#define CB_EF42 1\n";
      if(style.ef41)enable+="#define CB_EF41 1\n";
      if(style.ef40)enable+="#define CB_EF40 1\n";
      if(style.ef31)enable+="#define CB_EF31 1\n";
      if(style.ef30)enable+="#define CB_EF30 1\n";
      if(style.ef28)enable+="#define CB_EF28 1\n";
      if(style.ef27)enable+="#define CB_EF27 1\n";
      if(style.ef26)enable+="#define CB_EF26 1\n";
     }
     if(CBGameShader.Key(style)=="WutheringWaves")enable+="#define CB_WAVE25 1\n";
    }
    if(enable.Length>0 && (legacyDraft || style!=null && style.technique!=CBStyleProfile.Look.Technique.Standard))
     {
      enable+="#define CB_DIRECTED_PAINT 1\n";
      if(legacyDraft||style.technique==CBStyleProfile.Look.Technique.Genshin)enable+="#define CB_GI_PAINT 1\n";
      if(legacyDraft||style.technique==CBStyleProfile.Look.Technique.NTE)enable+="#define CB_NTE_PAINT 1\n";
     }
    if(ef&&enable.Length>0)enable+="#define CB_EF_STYLE 1\n";
    if(scene&&include=="PortraitSurface")
     enable+="#define CB_STUDIO_SCENE 1\n"+(draft?"#define CB_SCENE_DRAFT 1\n":"");
    text=text.Replace("#include \""+include+".cginc\"",enable+"#include \"Assets/"+include+".cginc\"");
   }
   if(modules.light=="WaveV1"){
    text=text.Replace("Assets/ArtInk.cginc","Assets/CBStyles/HostV1/ArtInk.cginc")
             .Replace("Assets/CBContour.cginc","Assets/CBStyles/HostV1/CBContour.cginc");
   }
   text=text.Replace("\r\n","\n");
   return scope==null?text:scope.Bind(text);
 }
 public static void Prepare(string id,bool draft=false,CBStyleProfile.Look preview=null){
  var look=draft?(CBGameShader.Key(preview)==null?null:preview):Active(id)?.style;
  string dir=draft?DraftFolder(look):Folder(id);
  if(!AssetDatabase.IsValidFolder(dir.TrimEnd('/'))){Directory.CreateDirectory(dir);AssetDatabase.Refresh();}
  foreach(var file in new[]{"Toon","Portrait"}){
   string prefix=draft?dir.Replace("Assets/CBGenerated/Draft/","CharacterBridge/Studio/"):"CharacterBridge/Role/"+id+"/";
   string text=ShaderSource(file,prefix,draft,look,!draft&&CBRestStream.Enabled(id));
   string path=draft?Draft(file,look):ShaderPath(id,file);
   Write(path,text);
   var s=AssetDatabase.LoadAssetAtPath<Shader>(path);
   if(!s||!s.isSupported||s.name!=prefix+file||s.FindPropertyIndex("_CBLightShape")<0||ShaderUtil.ShaderHasError(s))
    throw new InvalidDataException(path+" "+(s?string.Join(" / ",ShaderUtil.GetShaderMessages(s).Select(x=>x.message)):"missing"));
   if(file=="Portrait"&&look!=null&&(look.faceShadow2||look.nte3)){
    var check=new Material(s);
    try{CBFacePriority.Validate(check,look);CBFaceScene.Validate(CBFaceScene.Enabled(look),check);}
    finally{UnityEngine.Object.DestroyImmediate(check);}
   }
  }
  if(!draft&&look!=null)Write(dir+"RenderModules.json",CBRenderModules.ReceiptJson(look));
 }
 public static Shader LoadDraft(string kind,CBStyleProfile.Look style=null)=>AssetDatabase.LoadAssetAtPath<Shader>(Draft(kind,style));
 // Copy only textures that need different import semantics. Original files and importers stay untouched.
 static Texture2D Data(Texture2D tex,bool color=false){
  if(!tex)return null;
  var path=AssetDatabase.GetAssetPath(tex);
  var imp=AssetImporter.GetAtPath(path) as TextureImporter;
  if(!imp){
   if(tex.isDataSRGB!=color)throw new InvalidDataException("请提供独立的"+(color?" sRGB":"线性")+"贴图 "+tex.name);
   return tex;
  }
  if(imp.textureType==TextureImporterType.Default&&imp.sRGBTexture==color)return tex;
  string dst=Root+"Maps/"+AssetDatabase.AssetPathToGUID(path)+"_"+AssetDatabase.GetAssetDependencyHash(path)+(color?"_s":"_l")+Path.GetExtension(path);
  if(!File.Exists(dst)){
   if(!AssetDatabase.IsValidFolder(Root+"Maps"))AssetDatabase.CreateFolder(Root.TrimEnd('/'),"Maps");
   if(!AssetDatabase.CopyAsset(path,dst))throw new IOException(dst);
  }
  var clone=(TextureImporter)AssetImporter.GetAtPath(dst);
  if(clone.textureType!=TextureImporterType.Default||clone.sRGBTexture!=color||clone.alphaIsTransparency){
   clone.textureType=TextureImporterType.Default;clone.sRGBTexture=color;clone.alphaIsTransparency=false;
   clone.SaveAndReimport();
  }
  return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
 }
 public static void Apply(Material m,CBStyleProfile p,int index){
  if(!m.HasProperty("_CBLightShape"))throw new InvalidDataException("缺少材质工作室着色器，请检查 Unity 控制台。");
  var slot=p.slots[index];var v=p.style;
  if(m.HasProperty("_EF50Input")!=v.ef50)
   throw new InvalidDataException("配方和终末地 Shader 版本不一致，请先重新编译。");
  if(slot.layout==CBStyleProfile.Layout.FacePair&&
    (CBGameShader.Key(v)==null||slot.part!=Part.Face||!slot.packed))
   throw new InvalidDataException("双侧脸影仅供二代独立脸部，回退前请清除此图与解码方式。");
  if(CBGameShader.Key(v)!=null && m.GetTag("CBGameShader",false,"")!=CBGameShader.Key(v))
   throw new InvalidDataException("请重新编译对应游戏的二代材质 "+v.name);
  var part=slot.part==Part.Auto?(CBGameShader.Key(v)!=null?CBGameShader.Suggest(slot.name):CBTextureMatch.Classify(slot.name)):slot.part;
  bool face=part==Part.Face||part==Part.Eye||slot.part==Part.Auto&&m.GetFloat("_Face")>.5f;
  if(slot.color){m.SetTexture("_MainTex",Data(slot.color,true));m.SetTexture("_Shade",Data(slot.shade?slot.shade:slot.color,true));}
  else if(slot.shade)m.SetTexture("_Shade",Data(slot.shade,true));
  if(slot.normal){m.SetTexture("_NormalXY",Data(slot.normal));m.SetFloat("_Strength",slot.normalScale);}
  if(slot.ink)m.SetTexture("_Ink",Data(slot.ink));
  var packed=slot.layout==CBStyleProfile.Layout.None?null:slot.packed;
  m.SetTexture("_CBPacked",Data(packed));
  m.SetTexture("_CBEmission",Data(slot.emission,true));
  m.SetTexture("_CBRamp",Data(slot.ramp,true));
  m.SetFloat("_Face",face?1:0);
  if(m.HasProperty("_CBWaveShape")){
   // When enabled, the new face field owns skin. Keep the independent eye pass.
   int wavePart=CBFacePriority.WavePart(CBGameShader.Key(v),part==Part.Face,
    slot.part==Part.Eye&&slot.separateSclera,v.waveFace,v.faceShadow2||v.nte3);
   m.SetVector("_CBWaveShape",new Vector4(v.waveFace?wavePart:0,1,v.waveSoftness,v.waveNose));
   m.SetVector("_CBWaveAnchor",v.waveAnchor);
   m.SetVector("_CBWaveLobes",v.waveLobes);
   m.SetVector("_CBWaveKey",v.waveKey);
  }
  CBEndfield.Apply(m,v,slot);
  if(EF25Studio.Active(v)){
   EF25Studio.Assign(m,v,slot);
   if(v.ef40)EF40Maps.Assign(m,p,slot);
   if(v.ef41)EF41Maps.Assign(m,p,slot);
   EF50Studio.Assign(m,v,slot);
   if(v.ef43){
    if(!m.HasProperty("_EF43Hair"))throw new InvalidDataException("4.3 材质未更新");
    for(int j=0;j<4;j++)if(!(v.ef43Hair[j]>=0&&v.ef43Hair[j]<=1))throw new InvalidDataException("4.3 参数越界");
    bool hair43=!slot.efSkip&&m.GetVector("_EF25Layout").x==3&&m.GetVector("_EF41Source").w>.5f;
    m.SetVector("_EF43Hair",hair43?v.ef43Hair:Vector4.zero);
   }
   if(v.ef42){
    if(!m.HasProperty("_EF42Mix"))throw new InvalidDataException("4.2 材质未更新");
    for(int j=0;j<4;j++)if(!(v.ef42Mix[j]>=0&&v.ef42Mix[j]<=1))throw new InvalidDataException("4.2 参数越界");
    m.SetVector("_EF42Mix",v.ef42Mix);
    m.SetFloat("_EF42HasPile",System.Array.Exists(p.slots,t=>t!=null&&CBOutlineBake.ZoneFor(t)==CBArtInk.Zone.Fur)?1:0);
   }
  }
  CBWave25Studio.Apply(m,p,slot,part);
  m.SetVector("_CBWaveTone",v.waveTone);
  m.SetFloat("_ToneEdge",v.edge);
  m.SetVector("_CBLightShape",v.light);
  m.SetVector("_CBFinishShape",v.finish);
  m.SetVector("_CBChroma",v.chroma);
  m.SetVector("_CBShadowColor",v.shadow);
  bool directional=v.nte3||v.faceShadow2;
  CBFacePriority.Validate(m,v);
  if(directional&&(!(v.faceContrast>=0&&v.faceContrast<=.45f)||!(v.faceSoftness>=.008f&&v.faceSoftness<=.12f)))
   throw new InvalidDataException("脸影参数越界");
  if(m.HasProperty("_CBPaintMode"))m.SetVector("_CBPaintMode",new Vector4((int)v.technique,part==Part.Eye?1:0,
   directional?v.faceContrast:0,directional?v.faceSoftness*(slot.invertFaceField?-1:1):0));
  m.SetVector("_CBPart",new Vector4(face?1:0,part==Part.Hair?1:0,part==Part.Metal?1:0,part==Part.Skin||face?1:0));
  if(v.artInk||(v.ef42&&EF25Studio.Active(v))){
   var inkZone=CBOutlineBake.ZoneFor(slot);
   Vector4? inkColor=slot.inkOverride?(Vector4?)slot.inkTint:null;
   bool railInk=!slot.inkOverride&&CBGameShader.Key(v)=="StarRail";
   if(railInk)inkColor=CBStarRailStudio.Ink(inkZone);
   bool endInk=v.ef42&&EF25Studio.Active(v);
   if(endInk&&!slot.inkOverride){
    switch(inkZone){
     case CBArtInk.Zone.Hair:inkColor=new Vector4(.39f,.47f,.59f,1.34f);break;
     case CBArtInk.Zone.Face:inkColor=new Vector4(.57f,.375f,.32f,1.63f);break;
     case CBArtInk.Zone.Skin:inkColor=new Vector4(.64f,.455f,.38f,1.46f);break;
     case CBArtInk.Zone.Cloth:inkColor=new Vector4(.29f,.31f,.35f,1.22f);break;
     case CBArtInk.Zone.Metal:inkColor=new Vector4(.28f,.31f,.36f,1.05f);break;
    }
   }
   CBArtInk.Apply(m,inkZone,inkColor);
   if(endInk)m.SetVector("_CBStrokeTune",new Vector4(1,1.18f,1,slot.inkOverride?1:.62f));
   if(railInk)m.SetVector("_CBStrokeTune",new Vector4(1,1.12f,1,.26f));
  }
  else if(m.HasProperty("_CBStrokeStyle"))m.SetVector("_CBStrokeStyle",Vector4.zero);
  m.SetVector("_CBMapOptions",new Vector4(packed?(int)slot.layout:0,slot.emission?1:0,slot.ramp?1:0,slot.positiveY?1:-1));
  EditorUtility.SetDirty(m);
 }
 public static void Validate(CBStyleProfile profile,string[] slots){
  if(profile.style==null||!CBStyleProfile.Presets.Any(v=>v.name==profile.style.name))
   throw new InvalidDataException("原预设已停用或未知。请在材质工作室重新选择游戏，或停用风格后重打包。");
  CBRenderModules.Resolve(profile.style);
  if(profile.slots==null||!slots.SequenceEqual(profile.slots.Select(s=>s.name)))
   throw new InvalidDataException("材质槽名称或顺序已改变，请重新扫描并确认 RenderStyle。");
 }
 public static void ApplyBuild(string id,Material[] mats,string[] names){
  var profile=Active(id);if(!profile)return;
  Validate(profile,names);
  for(int i=0;i<mats.Length;i++)Apply(mats[i],profile,i);
 }
 [Serializable] sealed class EyePair { public string[] eyes=Array.Empty<string>(); }
 // Decode only the eye names. PMX channels may use generated names and
 // their textures may be mirrored. Use the same rest space as UV5.
 public static void FitWave(string id,SkinnedMeshRenderer skin,Material[] mats){
  // Zenless uses the same bind-space eye pair without enabling Wave shading.
  bool NeedsAnchor(Material m)=>m.HasProperty("_CBWaveAnchor")&&m.GetVector("_CBWaveAnchor").w<=.0001f&&
   (m.HasProperty("_CBZenEye")||(m.GetTag("CBShaderGeneration",false)=="2"&&m.HasProperty("_CBPart")&&m.GetVector("_CBPart").x>.5f)||(m.HasProperty("_CBWaveShape")&&m.GetVector("_CBWaveShape").x>.5f));
  if(!mats.Any(NeedsAnchor))return;
  string path="../Input/"+id+"/Performance.json";
  if(!File.Exists(path))path="Assets/Output/"+id+"/Performance.json";
  var eyes=File.Exists(path)?JsonUtility.FromJson<EyePair>(File.ReadAllText(path)).eyes:null;
  var bones=skin.bones;var binds=skin.sharedMesh.bindposes;
  int Find(string name)=>Array.FindIndex(bones,t=>t&&t.name==name);
  if(eyes==null||eyes.Length!=2){
   var config=RoleSettings.PathFor(id);
   var gaze=File.Exists(config)?RoleSettings.Parse(File.ReadAllText(config)).gaze:null;
   if(gaze!=null)eyes=new[]{gaze.left,gaze.right};
   else eyes=new[]{new[]{"eye_l","eye_r"},new[]{"L_eye","R_eye"},new[]{"LeftEye","RightEye"},new[]{"Eye.L","Eye.R"}}.FirstOrDefault(pair=>pair.All(n=>Find(n)>=0));
  }
  int a=eyes==null?-1:Find(eyes[0]),b=eyes==null?-1:Find(eyes[1]);
  if(a<0||b<0||a>=binds.Length||b>=binds.Length){
   Debug.LogWarning("未识别双眼，请为面部光影填写双眼中点和半眼距。");
   return;
  }
  var l=binds[a].inverse.MultiplyPoint3x4(Vector3.zero);
  var r=binds[b].inverse.MultiplyPoint3x4(Vector3.zero);
  Vector4 anchor=(l+r)*.5f;
  anchor.y-=skin.sharedMesh.bounds.min.y;
  anchor.w=Vector3.Distance(l,r)*.5f;
  if(anchor.w<=.0001f){Debug.LogWarning("眼骨重合，请手动标定面部光影。");return;}
  foreach(var m in mats)if(NeedsAnchor(m)){
   m.SetVector("_CBWaveAnchor",anchor);
   if(EditorUtility.IsPersistent(m))EditorUtility.SetDirty(m);
  }
 }
 public static string PortraitPath(string fallback,Material material){
  if(!material||!material.HasProperty("_CBLightShape"))return fallback;
  return Path.GetDirectoryName(AssetDatabase.GetAssetPath(material.shader)).Replace('\\','/')+"/Portrait.shader";
 }
}
