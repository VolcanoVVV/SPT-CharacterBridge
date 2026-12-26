using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Portrait {
 // Only the client fallback uses these bindings. Embedded ArtInk, private
 // outlines, game styles and the historical Wave renderer keep their passes.
 struct GeneralBrush {
  static readonly int Mmd=Shader.PropertyToID("_CBBrushMmd"),Tint=Shader.PropertyToID("_CBBrushTint"),
   Edge=Shader.PropertyToID("_CBBrushEdge"),Style=Shader.PropertyToID("_CBBrushStyle"),
   Dye=Shader.PropertyToID("_CBBrushDye"),Tune=Shader.PropertyToID("_CBBrushTune"),
   Veil=Shader.PropertyToID("_CBBrushVeil"),Role=Shader.PropertyToID("_CBBrushRole"),
   Hair=Shader.PropertyToID("_CBBrushHair"),Orbit=Shader.PropertyToID("_CBBrushOrbit");
  static readonly int MorphTint=Shader.PropertyToID("_CBTint"),MorphEdge=Shader.PropertyToID("_CBEdge"),
   SurfaceMode=Shader.PropertyToID("_CBMmd");
  readonly Vector4 style,dye,veil,hair;
  readonly float feature;
  readonly bool morph,pmx;
  public bool Protected=>style.x==8;
  // InkNeighbour compares IDs with a 0.49 tolerance. Encode all hair
  // slots in [0.25, 0.5), away from background (<0.1), eyes (<0) and
  // regular surfaces (1..256). All 256 owners remain exact in RGHalf.
  // A painted sheen then needs a depth break to generate a stroke.
  public float GuideIndex(int slot)=>style.x==3 ? .25f+slot/1024f : slot+1;
  public static bool Eligible(Surface s,Material screen,bool custom){
   if(custom||s.host||s.artSlots!=null||s.lines!=null||s.paint.Length>256||
      screen.GetTag("CBGameShader",false,"")=="WutheringWaves"||screen.GetTag("CBFoundation",false,"")!="")return false;
   string composite=screen.GetTag("CBComposite",false,"");
   if(composite!="PremulRGB"&&composite!="PremulRGBA")return false;
   foreach(var m in s.paint)
    if(!m.HasProperty(mainAtlas)||m.HasProperty("_CBWaveShape")&&m.GetVector("_CBWaveShape").x>.5f)return false;
   return true;
  }
  public static GeneralBrush[] Create(Surface s,PmxPerformance.Layer[] layers){
   var brushes=new GeneralBrush[s.paint.Length];
   for(int i=0;i<brushes.Length;i++){
    bool eye=s.protectEyes[i];
    if(layers!=null)foreach(var layer in layers)if(layer.slot==s.sourceSlots[i]){eye|=layer.kind==3;break;}
    brushes[i]=new GeneralBrush(s.paint[i],s.regions[i],eye);
   }
   return brushes;
  }
  GeneralBrush(Material m,Vector4 part,bool eye){
   liveTint=liveMode=default;
   morph=m.HasProperty(MorphTint)&&m.HasProperty(MorphEdge);
   pmx=m.HasProperty(SurfaceMode);
   feature=m.HasProperty("_CBFeatureRole")?m.GetFloat("_CBFeatureRole"):0;
   hair=m.HasProperty("_CBFeatureHair")?m.GetVector("_CBFeatureHair"):Vector4.zero;
   veil=m.HasProperty("_CBVeilUV")?m.GetVector("_CBVeilUV"):Vector4.zero;
   // The generic mesh may have only PMX semantic layers, only the optical
   // layout, or only the transmitted brow/eye layers. Honour all three.
   if(eye||feature>=1&&feature<=5||m.HasProperty("_CBPaintMode")&&m.GetVector("_CBPaintMode").y>.5f){
    style=new Vector4(8,0,0,0);dye=Vector4.zero;
   }else if(part.x>.5f){
    style=new Vector4(1,.93f,.32f,.70f);dye=new Vector4(.56f,.35f,.31f,1.18f);
   }else if(part.y>.5f||feature>=5.5f){
    style=new Vector4(3,.96f,.94f,1);dye=new Vector4(.58f,.48f,.50f,1.44f);
   }else if(part.w>.5f){
    style=new Vector4(2,.82f,.86f,.53f);dye=new Vector4(.61f,.41f,.37f,1.01f);
   }else if(part.z>.5f){
    style=new Vector4(6,.98f,.36f,.95f);dye=new Vector4(.25f,.26f,.33f,1.23f);
   }else{
    style=new Vector4(4,.85f,.6f,.86f);dye=new Vector4(.36f,.38f,.51f,1.22f);
   }
  }
  public static void Begin(CommandBuffer cmd,Surface s){
   // Animated world axes match i.wp even for old rigs without a rest stream.
   Vector4 orbit=Vector4.zero;
   if(s.head&&s.socketBind.w>.001f){
    var l=s.head.TransformPoint(s.leftOrbit);var r=s.head.TransformPoint(s.rightOrbit);
    orbit=(l+r)*.5f;orbit.w=Vector3.Distance(l,r)*.5f;
   }
   cmd.SetGlobalVector(Orbit,orbit);
   cmd.SetGlobalVector(Tune,new Vector4(foldPixels/1.45f,foldMix/.69f,contourParams.w,1));
  }
  public struct Bindings {
   public VectorBinding st,tint,mode,dye,edge,veil,hair,style;
   public Texture atlas;
  }
  // Guide and trace are recorded back to back. Read the animated material
  // on the guide, reuse it only for this slot's matching trace.
  Vector4 liveTint,liveMode;
  public void Draw(CommandBuffer cmd,Surface s,Material pen,int i,bool trace,ref Bindings state){
   var source=s.paint[i];
   ref var stroke=ref s.pens[i];
   if(!ReferenceEquals(state.atlas,stroke.atlas)){
    cmd.SetGlobalTexture(strokeAtlas,stroke.atlas);
    state.atlas=stroke.atlas;
   }
   state.st.Write(cmd,penST,stroke.st);
   if(!trace){
    liveTint=morph?source.GetVector(MorphTint):Vector4.one;
    liveMode=pmx?source.GetVector(SurfaceMode):new Vector4(0,1,.32f,1);
   }
   state.tint.Write(cmd,Tint,liveTint);
   state.mode.Write(cmd,Mmd,liveMode);
   if(trace){
    var color=dye;
    if(contourParams.z==0){
     color.x*=contourTint.x/.57f;color.y*=contourTint.y/.425f;color.z*=contourTint.z/.53f;
    }
    state.dye.Write(cmd,Dye,color);
    state.edge.Write(cmd,Edge,morph?source.GetVector(MorphEdge):Vector4.one);
    state.veil.Write(cmd,Veil,veil);
    cmd.SetGlobalFloat(Role,feature);
    state.hair.Write(cmd,Hair,hair);
   }
   state.style.Write(cmd,Style,style);
   cmd.DrawRenderer(s.skin,pen,i,trace?3:2);
  }
  public static void End(CommandBuffer cmd){
   cmd.SetGlobalTexture(strokeAtlas,Texture2D.whiteTexture);
   cmd.SetGlobalVector(penST,Vector4.zero);cmd.SetGlobalVector(Orbit,Vector4.zero);
   cmd.SetGlobalVector(Tint,Vector4.zero);cmd.SetGlobalVector(Mmd,Vector4.zero);
   cmd.SetGlobalVector(Style,Vector4.zero);cmd.SetGlobalVector(Dye,Vector4.zero);
   cmd.SetGlobalVector(Edge,Vector4.zero);cmd.SetGlobalVector(Tune,Vector4.zero);
   cmd.SetGlobalVector(Veil,Vector4.zero);cmd.SetGlobalFloat(Role,0);cmd.SetGlobalVector(Hair,Vector4.zero);
  }
 }
}
}
