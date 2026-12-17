Shader "CharacterBridge/Studio/Portrait" {
 Properties {
 [HideInInspector] _CBRigAxis ("Rig axis",Vector)=(0,0,0,0)
 [HideInInspector] _CBRigCurve ("Rig curve",Vector)=(0,0,0,0)
 [HideInInspector] _CBTestSky ("Sky",Vector)=(.042,.105,.201,0)
 [HideInInspector] _CBTestFloor ("Bounce",Vector)=(.042,.105,.201,0)
 [HideInInspector] _CBTestSun ("Sun",Vector)=(1,1,1,0)
 [HideInInspector] _CBLampTest ("Test",Vector)=(0,0,0,0)
 [HideInInspector] _CBLampColor ("Test color",Vector)=(0,0,0,0)

  _CBWaveTone ("鸣潮色调、冷光、曝光和暗面",Vector)=(0,1,.96,.8)
  _CBLightShape ("色带、阈值、连续性和包裹度",Vector)=(.1,0,.3,.25)
  _CBFinishShape ("光泽、指数、边缘光和发丝",Vector)=(.15,32,.05,.55)
  _CBChroma ("饱和度、对比度、曝光和自发光",Vector)=(1,1,1,1)
  _CBShadowColor ("阴影颜色与混合量",Vector)=(.8,.75,.84,.5)
  _CBPaintMode ("着色模型、眼睛",Vector)=(0,0,0,0)
  _CBMapOptions ("排列、自发光、色带和法线Y",Vector)=(0,0,0,-1)
  _CBPart ("脸部、头发、金属和皮肤",Vector)=(0,0,0,0)
  _CBPacked ("表面数据",2D)="white"{}
  _CBEmission ("自发光",2D)="black"{}
  _CBRamp ("横向明暗色带",2D)="white"{}

  _EFRegion ("终末地分区与通道",Vector)=(0,0,0,0)
  _EFGrade ("终末地调色",Vector)=(0,0,0,1)
  _EFLight ("终末地光照",Vector)=(1,.18,1,1)
  _EFSkin ("终末地肌肤",Vector)=(1,1,.85,0)
  _EFHair ("终末地发色",Vector)=(0,0,1,1)
  _EFLocks ("终末地发丝",Vector)=(1,0,1,1)
  _EFEye ("终末地虹膜",Vector)=(0,1,1,1)
  _EFPbr ("终末地材质",Vector)=(1,1,1,1)

  [HideInInspector] _CBStrokeStyle ("Art ink zone, opacity, light, folds",Vector)=(0,0,0,0)
  [HideInInspector] _CBStrokeTint ("Art ink color and width",Vector)=(1,1,1,1)
  [HideInInspector] _CBStrokeTune ("Art ink tuning",Vector)=(1,1,1,1)
  [HideInInspector] _CBFeatureRole ("Veil region",Float)=0
  [HideInInspector] _CBFeatureChannels ("Brow Lash White Iris",Vector)=(.75,.65,.25,.45)
  [HideInInspector] _CBFeatureOptions ("Glint View",Vector)=(.35,.8,0,0)
  [HideInInspector] _CBFeatureHair ("Density Retention Feather Strength",Vector)=(.6,.7,.15,1)
  [Header(Wave Portrait)]
  _CBWaveShape ("区域 强度 柔边 鼻高", Vector)=(0,1,.073,-.72)
  _CBWaveAnchor ("双眼中点与半眼距 单位米", Vector)=(0,0,0,0)
  _CBWaveLobes ("鼻光 颧光 发影 水光",Vector)=(1,1,.60,.85)
  _CBWaveKey ("演出光混合 方位角 仰角 明暗偏置",Vector)=(0,83,21,0)

  [HideInInspector] _CBPlay ("表演材质",Vector)=(0,0,0,0)
  [HideInInspector] _CBPulse ("流光与星点",Vector)=(0,0,0,0)
  [HideInInspector] _CBLight ("流光颜色",Vector)=(0,0,0,0)
  [HideInInspector] _CBTint ("形变乘色",Vector)=(1,1,1,1)
  [HideInInspector] _CBGloss ("形变反光",Vector)=(0,0,0,0)
  [HideInInspector] _CBEdge ("形变边线",Vector)=(1,1,1,1)
  [HideInInspector] _CBMmd ("PMX surface",Vector)=(0,1,.35,1)
  [HideInInspector] _CBMmdWeather ("PMX weather",Float)=0
  [HideInInspector] _CBRainCull ("Cull",Float)=0
  [HideInInspector] _CBRainZWrite ("Depth",Float)=1
  [HideInInspector] _CBRainDst ("Destination",Float)=0
  _CBLineColor ("Multiply contour RGB and width px", Vector)=(0,0,0,0)
  _CBEyeWindow ("Fringe eye window X Y Z radius", Vector)=(0,0,0,0)
  _CBVeilUV ("Sheer UV bounds", Vector)=(0,0,0,0)

  [HideInInspector] _HMode ("Hosiery profile",Float)=0
  [HideInInspector] _HStyle ("Hosiery Style",Vector)=(0,0,0,0)
  [HideInInspector] _HDye ("Hosiery Dye",Vector)=(0,0,0,0)
  [HideInInspector] _HCover ("Hosiery Cover",Vector)=(0,0,0,0)
  [HideInInspector] _HFinish ("Hosiery Finish",Vector)=(0,0,0,0)
  [HideInInspector] _HFiber ("Hosiery Fiber",Vector)=(0,0,0,0)
  [HideInInspector] _HKnit ("Hosiery Knit",Vector)=(0,0,0,0)
  [HideInInspector] _HDetail ("Hosiery Detail",Vector)=(0,0,0,0)
  [HideInInspector] _HTrim ("Hosiery Trim",Vector)=(0,0,0,0)
  [HideInInspector] _HPrint ("Hosiery Print",Vector)=(0,0,0,0)
  [HideInInspector] _HTiles ("Hosiery Tiles",Vector)=(0,0,0,0)
  [HideInInspector] _HPrintUV ("Hosiery PrintUV",Vector)=(0,0,0,0)
  [HideInInspector] _HRain ("Hosiery Rain",Vector)=(0,0,0,0)
  [HideInInspector] _HWater ("Hosiery Water",Vector)=(0,0,0,0)
  [HideInInspector] _HLeg ("Hosiery Leg",Vector)=(0,0,0,0)
  [HideInInspector] _HThigh ("Hosiery Thigh",Vector)=(0,0,0,0)
  [HideInInspector] _HLevels ("Hosiery Levels",Vector)=(0,0,0,0)
  [HideInInspector] _HUnder ("Hosiery Under",Vector)=(0,0,0,0)
  [HideInInspector] _HMaskUV ("Hosiery MaskUV",Vector)=(0,0,0,0)
  [HideInInspector] _HLace ("Hosiery Lace",2D)="white"{}
  [HideInInspector] _HPattern ("Hosiery Pattern",2D)="white"{}
  [HideInInspector] _HFoot ("Hosiery Foot",2D)="white"{}
  [HideInInspector] _HTop ("Hosiery Top",2D)="white"{}
  [HideInInspector] _CBLodSupport ("Portrait LOD",Float)=1
  _CBLayerMask ("第一暗面、第二暗面和边缘光", 2D)="white"{}
  _CBShadeA ("第一暗面",Vector)=(.82,.76,.85,1)
  _CBShadeB ("第二暗面",Vector)=(.68,.66,.79,1)
  _CBSteps ("暗面阈值",Vector)=(.5,.12,.22,.13)
  _CBRimColor ("边缘光色调",Vector)=(.78,.83,1,1)
  _CBLine ("边缘光响应",Vector)=(3.5,.5,.65,0)
  _CBEnable ("阴影、边缘光和遮罩",Vector)=(0,0,0,0)
  _CBEye ("眼球光学、纵深、光泽和纤维",Vector)=(0,1,1,1)
  _CBWater ("凝珠、流痕、尺寸和速度", Vector)=(1,1,1,1)
  _CBSilk ("丝绸混合、方向、织纹和拉伸",Vector)=(0,.7,.32,0)
  _CBRainCap ("雨滴冲击、法线、寿命和侧面",Vector)=(0,1,.65,.46)
  _CBKind ("皮肤、涂层、丝袜和分区", Vector)=(0,0,0,0)
  _CBZones ("材质分区", 2D)="black"{}
  _CBPlanes ("实时水位与时间",Vector)=(-10000,-10000,-1,0)
  _CBLeft ("负X残留水位",Vector)=(0,0,0,0)
  _CBRight ("正X残留水位",Vector)=(0,0,0,0)
  [Header(Hybrid surface)]
  _SurfaceMix ("物理材质混合",Range(0,1))=0
  _SurfaceAtlas ("编号、遮蔽、曲率和天空可见度",2D)="white"{}
  _SurfaceTable ("表面响应",2D)="black"{}
  _SurfaceORM ("遮蔽、粗糙度和金属度",2D)="white"{}
  _SurfaceDetail ("微表面法线（RG）",2D)="gray"{}
  _SurfaceOptions ("指定编号、ORM、细节和平铺",Vector)=(-1,0,0,56)
  _RunoffLength ("长水痕",Range(0,2))=0
  [Toggle] _SurfaceDebug ("材质编号预览",Float)=0
  [Header(Rain and wet surface)]
  [Enum(Auto,0,Fabric,1,Leather,2,Metal,3,Plastic,4,Skin,5,Glass,6)] _RainMaterial ("雨水材质",Float)=0
  _RainAmount ("雨量下限",Range(0,1))=0
  _Wetness ("湿润度",Range(0,1))=1
  _SurfaceExposure ("表面暴露程度",Range(0,1))=1
  _RainExposureMap ("天空可见度R与凹陷遮蔽G",2D)="white"{}
  _DropletDensity ("水珠密度",Range(0,2))=1
  _DropletSize ("水珠尺寸",Range(.4,1.5))=1
  _DropletSizeVariation ("水珠大小差异",Range(0,1))=.72
  _DropletNormalStrength ("水珠法线强度",Range(0,2))=1
  _DropletSpecular ("水珠高光",Range(0,2))=1
  _SmallDroplets ("小水珠半径（毫米）、密度、高光和种子",Vector)=(.62,.92,.75,7)
  _MediumDroplets ("中水珠半径（毫米）、密度、高光和种子",Vector)=(1.36,.74,1,37)
  _LargeDroplets ("大水珠半径（毫米）、密度、高光和种子",Vector)=(2.68,.46,1.16,73)
  _WetnessRoughness ("湿润粗糙度",Range(.08,.8))=.32
  _StreakAmount ("水痕数量",Range(0,2))=1
  _FlowSpeed ("流速",Range(0,2))=1
  _FlowDirection ("流动方向（世界坐标）",Vector)=(0,-1,0,0)
  _GlassOpacity ("玻璃不透明度",Range(0,1))=.18
  _Metallic ("金属度",Range(0,1))=1
  _Roughness ("金属粗糙度",Range(.04,1))=.34
  _MetalMap ("金属度R与粗糙度G",2D)="white"{}
  [Header(Toon)]
  _WetZone ("湿润遮罩",2D)="white"{}
  _RainTint ("淋雨暗化",Range(0,0.6))=.155
  _RainSpec ("淋雨高光",Range(0,1))=.19
  _RainRim ("淋雨边缘光",Range(0,1))=.06
  _Glint ("高光集中度",Range(6,96))=38
  _FilmSpec ("涂层高光",Range(0,1))=.52
  _FiberContour ("织物边缘透光",Range(0,1))=.18
  _FiberPower ("织物反射指数",Range(1,22))=7
  _FiberShine ("织物光泽",Range(0,2))=1
  _ToneEdge ("边缘权重",Range(0,1.7))=1
  _ToneInk ("线条权重",Range(0,2))=1
  _Band ("阴影柔和度",Range(.03,.6))=.245
  _WetResponse ("湿润响应",Range(0,1))=.8
  _Wet ("湿润度", Range(0,1))=0
  _Latex ("表面涂层",Range(0,1))=0
  _GlossZone ("涂层遮罩",2D)="white"{}
  _Weave ("丝袜强度",Range(0,1.5))=1
  _FabricMask ("丝袜遮罩", 2D)="black"{}
  _Fabric ("Hosiery contrast", Range(0,1))=0
  _MainTex ("亮面贴图", 2D)="white"{}
  _Shade ("暗面贴图", 2D)="white"{}
  _NormalXY ("法线XY", 2D)="gray"{}
  _Ink ("内线贴图", 2D)="black"{}
  _View ("显示色彩变换",2D)="white"{}
  _Face ("面部柔和度",Range(0,1))=0
  _Guide ("法线引导",Range(0,1))=0
  _Dark ("暗部加深",Float)=1
  _Strength ("法线强度",Float)=1
  _Brightness ("卡通亮度",Float)=0.5
  _StudioGain ("Preview gain", Range(.4,1.5))=1.04
  _ViewMix ("色彩变换混合",Range(0,1))=1
  _SkyPos ("正向环境光",Vector)=(.5,1,.5,0)
  _SkyNeg ("负向环境光",Vector)=(.5,.1,.5,0)
  _Color ("基础色调", Color)=(1,1,1,1)
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry" "CBSceneResponse"="2" "CBComposite"="PremulRGBA"}
  Cull Off
  ZWrite Off
  ZTest Equal
  Blend Off
  ColorMask RGBA
  Pass {
   Name "VisiblePortrait"
   Cull [_CBRainCull]
   CGPROGRAM
   #pragma vertex vertLook
   #pragma fragment preview
   #pragma target 3.0
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#define CB_STUDIO_SCENE 1
#define CB_SCENE_DRAFT 1
#include "Assets/PortraitSurface.cginc"
   ENDCG
  }
  Pass {
   Name "CompositePortrait"
   Cull Off ZTest Always ZWrite Off ColorMask RGBA
   // Resolved MSAA edges already have coverage premultiplied into RGB.
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment composite
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   half4 composite(v2f_img i):SV_Target{
    half4 portrait=tex2D(_MainTex,i.uv);
    return portrait;
   }
   ENDCG
  }
  Pass {
   Name "ActorDepth"
   Cull Off ZTest Always ZWrite Off ColorMask R
   Blend One One
   BlendOp Min
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex CBDepth
   #pragma fragment CBClosest
   #include "UnityCG.cginc"
   #define CB_DEPTH_PASS
   #include "Assets/ActorShadows.cginc"
   ENDCG
  }
  Pass {
   Name "GlassPortrait"
   Cull Back ZTest LEqual ZWrite Off
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma vertex vertLook
   #pragma fragment preview
   #pragma target 3.0
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#define CB_STUDIO_SCENE 1
#define CB_SCENE_DRAFT 1
#include "Assets/PortraitSurface.cginc"
   ENDCG
  }
   Pass {
   Name "TintedContour"
   Cull Front ZWrite Off ZTest LEqual Offset 1,1
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex lineVert
   #pragma fragment lineFrag
   #include "Assets/CBContour.cginc"
   ENDCG
  }
  Pass {
   Name "VeilDepth"
   Cull Off ZTest LEqual ZWrite On ColorMask 0
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vertLook
   #pragma fragment veilDepth
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#include "Assets/Palette.cginc"
   half4 veilDepth(VOut i):SV_Target{
    if(_CBFeatureRole<5.5)clip(CBTransparency(i)-.00401);
    else if(!CBFeatureLate(i))discard;
    if(_CBMmd.x==2)CBMmdClip(i.uv.xy);else if(_CBMmd.x==0)clip(tex2D(_MainTex,i.uv.xy).a-.32);
    return 0;
   }
   ENDCG
  }
  Pass {
   Name "SoftVeil"
   Cull Off ZTest Equal ZWrite Off
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vertLook
   #pragma fragment preview
   #define CB_SOFT_VEIL
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#define CB_STUDIO_SCENE 1
#define CB_SCENE_DRAFT 1
#include "Assets/PortraitSurface.cginc"
   ENDCG
  }
  Pass {
   Name "GlassPortraitBack"
   Cull Front ZTest LEqual ZWrite Off
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma vertex vertLook
   #pragma fragment preview
   #pragma target 3.0
   #define CB_BACK_WALL
   float _CBRainCull;
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#define CB_STUDIO_SCENE 1
#define CB_SCENE_DRAFT 1
#include "Assets/PortraitSurface.cginc"
   ENDCG
  }
   // Reuse the scene depth to select the foremost, animated facial material.
  // No stencil bits are reserved in the host render target.
  Pass {
   Name "BrowFeatures"
   Cull Off ZTest Equal ZWrite Off ColorMask R
   Blend One One
   BlendOp Max
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vertLook
   #pragma fragment CBWriteBrow
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#include "Assets/Palette.cginc"
   float4 _CBFeatureWeights,_CBFeatureDetail,_CBFeatureView;
   half4 CBWriteBrow(VOut i):SV_Target{
    float4 tex=tex2D(_MainTex,i.uv.xy);
    CBFeatureClip(i,tex.a);
    // The source can be an independent glint mesh or baked into the iris.
    float low=min(tex.r,min(tex.g,tex.b));
    float high=max(tex.r,max(tex.g,tex.b));
    float highlight=smoothstep(.56,.90,low)*(1-smoothstep(.16,.36,high-low));
    float value=_CBFeatureRole<1.5?_CBFeatureWeights.x:
      _CBFeatureRole<2.5?_CBFeatureWeights.y:
      _CBFeatureRole<3.5?_CBFeatureWeights.z:
      _CBFeatureRole<4.5?lerp(_CBFeatureWeights.w,_CBFeatureDetail.x,highlight):_CBFeatureDetail.x;
    float lateral=_CBFeatureView.x;
    float facing=_CBFeatureView.y;
    float side=(i.rest.x-_CBFeatureView.z)*lateral;
    float farSide=1-smoothstep(-.003,.003,side);
    // Always reject rear views. The far-side guard remains active at zero artistic falloff.
    float front=smoothstep(.025,.33,facing);
    float farGuard=smoothstep(.32,.63,facing);
    float soft=smoothstep(.26,.94,facing);
    float gate=front*lerp(1,farGuard,farSide)*lerp(1,soft,_CBFeatureDetail.y*(.44+.56*farSide));
    return saturate(value*gate).xxxx;
   }
   ENDCG
  }
  // Front hair fragments in front of the visible face attenuate transmission
  // multiplicatively, so overlapping locks cover more than an isolated strand.
  Pass {
   Name "BrowLayers"
   ZTest LEqual ZWrite Off Cull Back ColorMask R
   Blend DstColor Zero
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vertLook
   #pragma fragment CBHairDensity
   #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#include "Assets/Palette.cginc"
   half4 CBHairDensity(VOut i):SV_Target{
    half alpha=tex2D(_MainTex,i.uv.xy).a;
    CBFeatureClip(i,alpha);
    float3 V=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w)+1e-6);
    float grazing=1-saturate(abs(dot(normalize(i.normal+1e-6),V)));
    float keep=1-saturate(_CBFeatureHair.x)*(.16+.22*grazing*grazing);
    return keep.xxxx;
   }
   ENDCG
  }

   Pass {
   Name "ArtInkGuide"
   Cull Off ZTest Equal ZWrite Off
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex InkVertex
   #pragma fragment InkGuide
   #include "Assets/ArtInk.cginc"
   ENDCG
  }
  Pass {
   Name "ArtInkTrace"
   Cull Off ZTest Equal ZWrite Off ColorMask RGB
   Blend DstAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex InkVertex
   #pragma fragment InkTrace
   #define CB_INK_TRACE 1
   #include "Assets/ArtInk.cginc"
   ENDCG
  }

 }
 Fallback Off
}
