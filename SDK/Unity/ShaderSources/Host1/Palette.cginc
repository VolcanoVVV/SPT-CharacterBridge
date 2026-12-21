  #include "UnityCG.cginc"
// The live game publishes the solar direction even under an overcast sky.
// Unset globals are zero in the SDK preview and in other host projects.
#if defined(CB_EF43) || defined(CB_RAIN_SHARED)
float3 TOD_SunDirection;
bool CBHasSky(){
 float lengthSq=dot(TOD_SunDirection,TOD_SunDirection);
 return lengthSq>.95 && lengthSq<1.05;
}
#endif
  #include "Lighting.cginc"
  sampler2D _MainTex,_Ink,_NormalXY;
  #ifndef CB_STUDIO_RENDER
   sampler2D _Shade;
  #endif
  #include "MmdSurface.cginc"
  half4 _Color;
  sampler2D _View;
  half _ToneEdge,_ToneInk,_Band;
  half _Face,_Guide,_Dark,_Strength,_Brightness,_ViewMix;
  half4 _SkyPos,_SkyNeg;
  #ifdef CB_ACTOR_RAIN
  Texture2D<float4> _CBSurfacePoints;
  float4 _CBSurfaceGrid;
  #endif
  struct VIn {
   #ifdef CB_MATERIAL_RAIN
   float4 rainData:TEXCOORD1;
   #endif
   float4 pm:TEXCOORD7;
   #ifdef CB_EF41
   float4 shelter:TEXCOORD6;
   #else
   float2 shelter:TEXCOORD6;
   #endif
   float4 vertex:POSITION; float3 normal:NORMAL; float4 tangent:TANGENT;
   #ifdef CB_ACTOR_RAIN
   float4 texcoord:TEXCOORD0;
   #else
   float2 texcoord:TEXCOORD0;
   #endif
   float4 authored:TEXCOORD2; float4 eyeFrame:TEXCOORD3; float4 rest:TEXCOORD4;
  };
  struct VOut {
   #ifdef CB_MATERIAL_RAIN
   float4 rainNormal:TEXCOORD10;
   #ifdef CB_ACTOR_RAIN
   float4 rainPin:TEXCOORD11;
   float3 rainLocal:TEXCOORD12;
   #endif
   #endif
   float4 pm:TEXCOORD9;
   #ifdef CB_EF41
   float4 shelter:TEXCOORD8;
   #else
   float2 shelter:TEXCOORD8;
   #endif
   float4 pos:SV_POSITION;float3 uv:TEXCOORD0;float3 wp:TEXCOORD1;
   half3 normal:TEXCOORD2;half3 t:TEXCOORD3;half3 b:TEXCOORD4;half3 smoothN:TEXCOORD5;
   UNITY_FOG_COORDS(6)
   float4 rest:TEXCOORD7;
  };
  float4 _CBEye;
  float3 CBAxis(float4 q,float3 axis){
   return axis+2*cross(q.xyz,cross(q.xyz,axis)+q.w*axis);
  }
  VOut vertLook(VIn v){
   VOut o;o.pm=v.pm;o.rest=v.rest;o.pos=UnityObjectToClipPos(v.vertex);
   o.shelter=v.shelter;
   #ifdef CB_MATERIAL_RAIN
   // Decode before interpolation. The normal travels through skinning as UV
   // data so neither bone rotations nor a mirrored viewing side can flip it.
   float2 packedNormal=v.rainData.zw;
   float sheet=0;
   if(packedNormal.y<=-3 && packedNormal.y>=-5 && packedNormal.x>=6){
    sheet=floor((packedNormal.x-1)*.25);
    packedNormal+=float2(-4*sheet,4);
   }
   float2 e=packedNormal-float2(3,0);
   float3 anchor=float3(e,1-abs(e.x)-abs(e.y));
   anchor.xy-=clamp(-anchor.z,0,1)*float2(e.x<0?-1:1,e.y<0?-1:1);
   o.rainNormal=float4(packedNormal.x>=2 && packedNormal.x<=4 ? normalize(anchor) : 0,sheet);
   #ifdef CB_ACTOR_RAIN
   o.rainLocal=mul((float3x3)unity_ObjectToWorld,v.vertex.xyz);
   o.rainPin=0;
   if(_CBSurfaceGrid.w==3 && v.texcoord.w>=1)
    o.rainPin=_CBSurfacePoints.Load(int3(v.texcoord.zw-float2(0,1),0));
   #endif
   #endif
   o.wp=mul(unity_ObjectToWorld,v.vertex).xyz;
   o.uv=float3(v.texcoord.xy,0);
   o.normal=UnityObjectToWorldNormal(v.normal);
   o.t=UnityObjectToWorldDir(v.tangent.xyz);
   o.b=cross(o.normal,o.t)*v.tangent.w*unity_WorldTransformParams.w;
   half3 guide=v.authored.x*o.t+v.authored.y*o.b+v.authored.z*o.normal;
   o.smoothN=lerp(o.normal,guide,_Guide*v.authored.w);
   #ifdef CB_EF_STYLE
    if(v.authored.w>1.5)o.smoothN=guide;
   #endif
   if(_CBEye.x>.5 && v.rest.w>1.5){
    // Keep the authored glint (3) and sclera (4) on their original UVs.
    // Both use the normal paint pass, without skin rain or iris parallax.
    if(v.rest.w>2.5)o.uv.z=-1;
    else{
     float3x3 frame=float3x3(o.t,cross(o.normal,o.t),o.normal);
     o.t=mul(CBAxis(v.eyeFrame,float3(1,0,0)),frame);
     o.b=mul(CBAxis(v.eyeFrame,float3(0,1,0)),frame);
     o.uv.z=1;
    }
   }
   UNITY_TRANSFER_FOG(o,o.pos);
   return o;
  }
  half3 toPaint(half3 x){
   #ifdef UNITY_COLORSPACE_GAMMA
    return x;
   #else
    return LinearToGammaSpace(max(x,0));
   #endif
  }
  half3 fromPaint(half3 x){
   #ifdef UNITY_COLORSPACE_GAMMA
    return x;
   #else
    return GammaToLinearSpace(x);
   #endif
  }
  #include "Assets/CBVeil.cginc"
  #include "EyeOptics.cginc"
  #ifdef CB_STUDIO_RENDER
   #include "Assets/CBStyles/Surface.cginc"
  #else
  // Reference palette from lit/shaded maps, no screen blend or second shell.
  half3 CBBaseLook(VOut i,out half3 n,out float tone){
   half3 cl=toPaint(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb);
   half3 cs=toPaint(tex2D(_Shade,i.uv.xy).rgb*_Color.rgb);
   half ink=smoothstep(.10,.78,tex2D(_Ink,i.uv.xy).r);
   half2 xy=(tex2D(_NormalXY,i.uv.xy).rg-.5)*half2(2,-2);
   half face=_Face;
   n=normalize(i.smoothN+(xy.x*i.t+xy.y*i.b)*_Strength*lerp(.38,.045,face)+half3(0,.00001,0));
   half3 v=normalize(UnityWorldSpaceViewDir(i.wp));
   half edge=abs(dot(normalize(i.normal),v));
   half3 w=n*n;
   half d=dot(w,lerp(_SkyNeg.xyz,_SkyPos.xyz,step(0,n)))-.37;
   half band=smoothstep(.005-_Band,.005+_Band,d);
   half blend=lerp(.28+.64*band,.81+.16*smoothstep(-.62,.57,d),face);
   half3 color=lerp(cs*_Dark,cl,blend);
   half contour=(1-smoothstep(.02,clamp(fwidth(edge)*1.2,.085,.28),edge));
   color*=1-ink*.34*_ToneInk;
   color*=1-contour*_ToneEdge*lerp(.49,.10,face);
   // Reuse the same band, ink and contour for dyed yarn without sampling skin colour.
   tone=lerp(.66*_Dark,1,blend)*(1-ink*.34*_ToneInk)*(1-contour*_ToneEdge*lerp(.49,.10,face));
   // Blender display LUT using tiled green slices, nonlinear spacing and linear texture reads.
   float3 rgb=sqrt(saturate(GammaToLinearSpace(saturate(color))*_Brightness*.57))*32.;
   float z=floor(rgb.y);
   float2 uv=(float2(rgb.x+z*33.,rgb.z)+.5)/float2(1089.,33.);
   float3 graded=lerp(tex2Dlod(_View,float4(uv,0,0)).rgb,tex2Dlod(_View,float4(uv+float2(1./33.,0),0,0)).rgb,frac(rgb.y));
   return lerp(color*.765,graded,_ViewMix);
  }
  #endif
  #include "WaveFace.cginc"
  #include "PmxFinish.cginc"
  #if defined(CB_EF40) && defined(CB_PAINT_CAPTURE)
  half3 surfaceLook(VOut i,out half3 n,out float tone,float selfVis){
  #else
  half3 surfaceLook(VOut i,out half3 n,out float tone){
   #ifdef CB_EF40
   float selfVis=1;
   #endif
  #endif
   CBMmdClip(i.uv.xy);
   tone=1;
   half3 paint=0;
   n=i.normal;
   UNITY_BRANCH if(i.uv.z>.5)paint=CBIris(i,n);
   else {
    #ifdef CB_EF40
    paint=CBBaseLook(i,n,tone,selfVis);
    #else
    paint=CBBaseLook(i,n,tone);
    #endif
   }
   #ifdef CB_EF25
   if(_EF25Layout.x==4){
    float3 R=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
    float3 U=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
    paint=E25Refract(paint,i,E25U(UnityWorldSpaceViewDir(i.wp)),R,U);
    float3 eyeV=E25U(UnityWorldSpaceViewDir(i.wp)),eyeL=E25Light(E25U(float3(-.42,.74,.56)),i.wp);
    paint=E25Eye(paint,i.rest.xyz,eyeV,n,eyeL,R,U);
    #ifdef CB_EF30
    paint=E30Eye(paint,i.rest.xyz,eyeV,eyeL,R,U);
    #ifdef CB_EF40
    paint=E40Iris(paint,i.rest.xyz,eyeV,E25U(eyeV+eyeL),R,U,eyeL);
    #endif
    #endif
   }
   paint=E25Tone(paint);
   #ifdef CB_EF26
   float zone=_EF25Layout.x;
   if(zone==1||zone==2){
    float pigment=smoothstep(.44,.95,E25Y(paint));
    float3 skin=paint*lerp(float3(1.008,.994,.960),float3(.910,.905,.870),pigment);
    float excess=smoothstep(.87,.97,E25Y(paint));
    skin*=lerp(float3(1.019,1.020,1.030),float3(.96,.963,.974),excess);
    paint=lerp(paint,skin,saturate(_EF25Tune.x*_EF25Tune.y));
   }
   if(zone==4){
    float centre=smoothstep(.16,.52,E25Y(paint))*(1-smoothstep(.71,.99,E25Y(paint)));
    float blue=smoothstep(.09,.27,paint.b-paint.r);
    float3 eye=paint*float3(1.072,1.079,1.03)+.047;
    eye=lerp(eye,lerp(eye,E25Y(eye).xxx,.22),blue);
    paint=lerp(paint,eye,centre*saturate(_EF25Look.x*_EF25Tune.x));
   }
   #endif
   #endif
   return PmxFinish(i,paint,n);
  }
  half room(){
   half3 a=max(0,ShadeSH9(half4(0,1,0,1)));
   return saturate(dot(toPaint(a),half3(.24,.65,.11)));
  }

#ifdef CB_EF43
// Black translucent eyelid-shadow decals share the face texture family.
// Work in the bind-space eye frame so head turns and blinking stay stable.
void E43EyeLayers(VOut i,half3 view,inout half3 palette,inout half alpha){
    if(_CBMmd.x==3 && _CBMmd.y<.9 && _EF25Anchor.w>.001 &&
       max(_Color.r,max(_Color.g,_Color.b))<.06 && _CBFeatureRole==0){
     float3 rel=(i.rest.xyz-_EF25Anchor.xyz)/_EF25Anchor.w;
     float2 orbit=float2((abs(rel.x)-1)*1.32,rel.y*1.97);
     // Eye anchors sit behind the iris. A front decal may sit more than
     // one half-eye-spacing ahead of the anchor, especially on deep rigs.
     float front=smoothstep(-.48,-.07,rel.z)*(1-smoothstep(1.45,1.92,rel.z));
     float area=(1-smoothstep(.81,1.15,length(orbit)))*front;
     float light=E40EyeLight(view,E25Light(E25U(float3(-.42,.74,.56)),i.wp));
     float shade=lerp(.87,.40,light)*lerp(.26,1,smoothstep(-.045,.26,rel.y));
     alpha*=lerp(1,shade,area);
    }
    // Authored reflection meshes can be saturated blue, rose or white.
    // Stay inside their coverage, preserve the rim hue and grade before tone.
    if(_CBFeatureRole==5){
     float source=E40EyeLight(view,E25Light(E25U(float3(-.42,.74,.56)),i.wp));
     half level=max(palette.r,max(palette.g,palette.b));
     half core=smoothstep(.23,.81,level);
     half3 colour=palette/max(.14,level);
     half3 litGlint=lerp(colour,half3(1,.99,1),.21+.47*core)*(.89+.32*core);
     palette=lerp(palette,max(palette,litGlint),(.24+.74*source)*smoothstep(.05,.32,level));
    }
}
#endif
