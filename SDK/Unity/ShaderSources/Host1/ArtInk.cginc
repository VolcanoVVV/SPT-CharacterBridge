#include "UnityCG.cginc"
#include "Assets/CBStyles/SceneResponse.cginc"
// Shared by all independent character renderers. A point-loaded RG half pair
// stores relative eye depth in metres and a signed surface index (negative
// means a protected region such as lashes). No camera stencil bits required.
#ifdef CB_EF42
float4 _EF42Mix;float _EF42HasPile;
#endif
float4 _CBInkFrame;       // target width, height, origin depth, guide available
float4 _CBInkScale;       // width scale, alpha, light response, edge softening
float4 _CBInkFixed;       // fixed-colour override in display space
float4 _CBStrokeStyle;    // zone, coverage, light response, fold strength
float4 _CBStrokeTint;     // local multiplier in display space and width at 1080
float4 _CBStrokeTune;     // per-zone width, coverage, colour, sun
float4 _CBMmd,_CBTint,_CBEdge;
float4 _CBEyeWindow,_CBVeilUV,_CBStyleSwitch;
float3 _CBSelfLight;
float _CBInkIndex;
sampler2D _MainTex;
#define CB_FEATURE_CONTOUR 1
#include "Assets/FeatureMask.cginc"
#ifdef CB_EF43
 float4 _CBFeatureOptions,_EF25Anchor;
 #endif
 struct InkInput {
 float4 position:POSITION;
 float3 normal:NORMAL;
 float4 tangent:TANGENT;
 float2 uv:TEXCOORD0;
 float4 guide:TEXCOORD5;
 #ifdef CB_EF42
 float4 rest:TEXCOORD4;
 #ifdef CB_EF43
 float4 branch:TEXCOORD7;
 #endif
 #endif
};
struct InkPixel {
 float4 pos:SV_POSITION;
 float2 uv:TEXCOORD0;
 float3 normal:TEXCOORD1;
 float2 depthWidth:TEXCOORD2;
 float3 wp:TEXCOORD5;
 #ifdef CB_EF42
 float3 bind:TEXCOORD3;
 #ifdef CB_EF43
 float2 tip:TEXCOORD4;
 #endif
 #endif
};
#ifdef CB_EF43
 float CBInkEnd(InkPixel i){
  float visible=_CBFeatureOptions.w<-.5?smoothstep(0,.012,i.bind.z-_CBFeatureOptions.z):1;
  return E43OpacityLoss(i.tip.x,i.tip.y)*visible;
 }
 #endif
 InkPixel InkVertex(InkInput v){
 InkPixel o;
 o.pos=UnityObjectToClipPos(v.position);
 o.uv=v.uv;
 o.wp=mul(unity_ObjectToWorld,v.position).xyz;
 #ifdef CB_EF42
 o.bind=v.rest.xyz;
 #ifdef CB_EF43
 o.tip=v.branch.yw;
 #endif
 #endif
 float3 smoothN=v.tangent.xyz*v.guide.x+cross(v.normal,v.tangent.xyz)*v.tangent.w*v.guide.y+v.normal*v.guide.z;
 float3 n=(_CBInkFrame.w>.5&&dot(smoothN,smoothN)>.1)?smoothN:v.normal;
 o.normal=mul((float3x3)UNITY_MATRIX_IT_MV,n);
 o.depthWidth=float2(-UnityObjectToViewPos(v.position.xyz).z-_CBInkFrame.z,
                    _CBInkFrame.w>.5?clamp(v.guide.w,0,2):1);
 return o;
}
half4 InkBase(float2 uv){
 half4 c=tex2D(_MainTex,uv);
 clip(_CBTint.a-.005);
 if(_CBMmd.x>=3)discard;
 if(_CBMmd.x==2)clip((_CBMmd.w>.5?c.a:1)*_CBMmd.y-_CBMmd.z);
 else if(_CBMmd.x==0)clip(c.a-.32);
 return c;
}
float4 InkGuide(InkPixel i):SV_Target{
 InkBase(i.uv);
 float guideID=_CBInkIndex;
 #ifdef CB_EF43
 // Sclera is sometimes classified as cloth. Protect both sides of the
 // seam, including MSAA samples. Keep the brow/face atlas independent.
 if(_CBFeatureRole>=2 && _CBFeatureRole<=5)return float4(i.depthWidth.x,-4096,0,0);
 #endif
 #ifdef CB_EF42
 if(_CBStrokeStyle.x==3){
  guideID+=512.;
  #ifdef CB_EF43
  // IDs in [513,768] are hair. Add 256 to mark the translucent ends.
  if(_CBFeatureRole>5.5&&CBInkEnd(i)>.32)guideID+=256.;
  #endif
 }else if(_CBStrokeStyle.x==7)guideID+=1024.;
 #endif
 return float4(i.depthWidth.x,_CBStrokeStyle.x>7.5?-4096:guideID,0,0);
}
#ifdef CB_INK_TRACE
Texture2D<float2> _CBInkBuffer;
#ifdef CB_EF42
 float E42Lock(int2 p,float z,int2 offset){
  int2 q=clamp(p+offset,int2(0,0),int2(_CBInkFrame.xy)-1);
  float2 sample42=_CBInkBuffer.Load(int3(q,0));
  float dz=z-sample42.x;
  float shadowWeight=1.;
  #ifdef CB_EF43
  shadowWeight=lerp(1.,.45,step(768.5,sample42.y));
  #endif
  return shadowWeight*step(512.5,sample42.y)*(1-step(1024.,sample42.y))*smoothstep(.0005,.004,dz)*(1-smoothstep(.053,.087,dz));
 }
 #endif
 float2 InkNeighbour(int2 p,float depth,float2 slope,float pixel,int2 delta){
 int2 q=clamp(p+delta,int2(0,0),int2(_CBInkFrame.xy)-1);
 float2 m=_CBInkBuffer.Load(int3(q,0));
 if(abs(m.y)<.1)return float2(1,1);
 if(m.y<0)return 0;
 float dz=m.x-depth;
 // Draw on the closer surface only. Subtract local plane slope to reject a
 // continuous, steeply receding surface, including the sides of the nose.
 float reach=length(float2(delta));
 #ifdef CB_EF42
 if(m.y>1024)m.y-=1024;
 #ifdef CB_EF43
 else if(m.y>768)m.y-=768;
 #endif
 else if(m.y>512)m.y-=512;
 #endif
 bool other=abs(m.y-_CBInkIndex)>.49;
 float stepZ=dz-max(0,dot(slope,float2(delta)));
 float jump=smoothstep(max(.00065,pixel*.74),max(.0016,pixel*2.15),stepZ);
 float seam=other?smoothstep(-pixel*.07,pixel*.58+.00018,dz):0;
 if(_CBStrokeStyle.x<1.5)seam*=smoothstep(.002,.005,dz);
 float fold=jump*_CBStrokeStyle.w;
 if(_CBStrokeStyle.x<2.5)fold*=smoothstep(.007,.014,dz/reach);
 if(_CBStrokeStyle.x==3)fold*=smoothstep(.00085,.0024,dz/reach);
 #ifdef CB_GAME_StarRail
 // Thin cloth panels and their linings may share a depth plane. An ID change
 // is not a contour when both neighbours lie on the same local surface.
 if(_CBStrokeStyle.x==3)seam*=smoothstep(.00024,.0011,stepZ);
 if(_CBStrokeStyle.x>=4){
  float separation=smoothstep(.0012,.0036,stepZ);
  seam*=separation;
  fold*=separation;
 }
 #endif
 #ifdef CB_EF42
 // y distinguishes background silhouette, overlap, and same-material fold.
 if(_CBStrokeStyle.x==3){
  float layer=smoothstep(max(.00042,.55*pixel),max(.00145,1.6*pixel),stepZ/reach);
  fold=max(fold,.84*layer);
 }
 if(_CBStrokeStyle.x<=2)fold=max(fold,smoothstep(.005,.012,stepZ/reach)*.87);
 return float2(max(seam,fold),other?.5*seam:0);
 #else
 return float2(max(seam,fold),0);
 #endif
}
float2 InkRing(int2 p,float z,float2 slope,float pixel,int r){
 float2 x=InkNeighbour(p,z,slope,pixel,int2(r,0));
 float2 y=InkNeighbour(p,z,slope,pixel,int2(-r,0));
 float2 a=InkNeighbour(p,z,slope,pixel,int2(0,r));
 float2 b=InkNeighbour(p,z,slope,pixel,int2(0,-r));
 float2 axial=max(max(x,y),max(a,b));
 #ifdef CB_GAME_StarRail
 // Keep diagonals close to the same radius as the four axes.
 r=max(1,(int)floor(.707107*r+.5));
 #endif
 #ifdef CB_EF42
 // One-pixel diagonals are preserved; outer taps sample only axial coverage.
 UNITY_BRANCH if(r>1)return axial;
 #endif
 float2 diagonal=InkNeighbour(p,z,slope,pixel,int2(r,r))+InkNeighbour(p,z,slope,pixel,int2(-r,r))
                 +InkNeighbour(p,z,slope,pixel,int2(-r,-r))+InkNeighbour(p,z,slope,pixel,int2(r,-r));
 return lerp(axial,saturate(.65*axial+.155*diagonal+.06*(x+y+a+b)),_CBInkScale.w);
}
half4 InkTrace(InkPixel i):SV_Target{
 half4 tex=InkBase(i.uv);
 if(_CBVeilUV.z>_CBVeilUV.x&&all(i.uv>=_CBVeilUV.xy)&&all(i.uv<=_CBVeilUV.zw))discard;
 float zone=_CBStrokeStyle.x;
 #ifdef CB_EF43
 if(_CBFeatureRole>=2 && _CBFeatureRole<=5)discard;
 #endif
 float z=i.depthWidth.x;
 float d=max(.001,z+_CBInkFrame.z);
 float pixel=2*lerp(d,1.,unity_OrthoParams.w)/max(.001,abs(UNITY_MATRIX_P._m11)*_CBInkFrame.y);
 float2 slope=clamp(float2(ddx(z),ddy(z)),-3*pixel,3*pixel);
 float3 n=normalize(i.normal+1e-6);
 float3 L=mul((float3x3)UNITY_MATRIX_V,_CBSelfLight);
 if(dot(L,L)<.01)L=float3(-.4,.8,.45);
 float sun=smoothstep(-.58,.86,dot(n,L)) * _CBInkScale.z*_CBStrokeStyle.z*_CBStrokeTune.w;
 #ifdef CB_EF42
 clip(_EF42Mix.x-.001);
 #endif
 float size=_CBStrokeTint.w*i.depthWidth.y*_CBEdge.w*_CBStrokeTune.x*_CBInkScale.x;
 #ifdef CB_GAME_StarRail
 // The zone scale comes after the distance cap. Applying it before that cap
 // makes the upper half of the range ineffective on a full-length portrait.
 float factor=clamp(_CBStrokeTune.x,0.,5.);
 size=min(32.,min(.0038*factor/pixel,size*(1-.18*sun)));
 #else
 #ifdef CB_EF43
 // Trace has three rings. Preserve subpixel coverage through alpha at range.
 float ceiling=min(3.,(zone==1?1.52:2.08)*_CBInkFrame.y/1080.);
 size=min(ceiling,min(.00285/pixel,size*(1-.13*sun)));
 #else
 size=min(3.,min(.0038/pixel,size*(1-.18*sun)));
 #endif
 #endif
 clip(size-.008);
 int2 p=int2(i.pos.xy);
 // Negative IDs have enough magnitude to remain negative when MSAA
 // resolves even one protected sample next to opaque facial skin.
 float centerId=_CBInkBuffer.Load(int3(p,0)).y;
 if(centerId<0)discard;
 #ifdef CB_GAME_StarRail
 if(zone>=4&&abs(centerId-_CBInkIndex)>.49)discard;
 #endif
 float2 coverage=InkRing(p,z,slope,pixel,1);
 UNITY_BRANCH if(size>1.0)coverage=max(coverage,InkRing(p,z,slope,pixel,2)*saturate(size-1));
 #ifdef CB_GAME_StarRail
 // Keep narrow seams at short range. Sample intermediate and boundary
 // radii for wider strokes, with fractional coverage at the outer edge.
 // Bound the number of taps even at 500% and high resolution.
 UNITY_BRANCH if(size>2.0){
  int inner=max(2,(int)floor(size));
  UNITY_BRANCH if(inner>3)coverage=max(coverage,InkRing(p,z,slope,pixel,(inner+2)/2));
  UNITY_BRANCH if(inner>2)coverage=max(coverage,InkRing(p,z,slope,pixel,inner));
  coverage=max(coverage,InkRing(p,z,slope,pixel,inner+1)*frac(size));
 }
 #else
 UNITY_BRANCH if(size>2.0)coverage=max(coverage,InkRing(p,z,slope,pixel,3)*saturate(size-2));
 #endif
 float edge=coverage.x*saturate(size);
 #ifdef CB_EF42
 float silhouette=smoothstep(.56,.91,coverage.y);
 float boundary=smoothstep(.055,.44,coverage.y);
 // Keep form lines on thin overlaps, give the exposed contour more weight.
 edge*=zone==3?lerp(.78,1.04,boundary):lerp(.84,1.06,boundary);
 #endif
 #ifdef CB_EF43
 // A shared face atlas may contain the eye opening in its own geometry.
 // Suppress folds only inside each socket, preserving the outer profile.
 if(zone==1 && _EF25Anchor.w>.001){
  float3 face=(i.bind-_EF25Anchor.xyz)/_EF25Anchor.w;
  float2 orbit=float2((abs(face.x)-1)*1.38,face.y*2.45);
  edge*=lerp(smoothstep(.83,1.08,length(orbit)),1,silhouette);
 }
 #endif
 // Accent narrow painted borders only on cloth and hardware. The darker
 // side receives ink; skin, hair textures and smooth shading are untouched.
 UNITY_BRANCH if(zone>=4&&zone<=6){
  float3 lum=float3(.26,.62,.12);
  float mid=dot(tex.rgb,lum);
  float2 dx=ddx(i.uv),dy=ddy(i.uv);
  float high=max(max(dot(tex2Dgrad(_MainTex,i.uv+dx,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dx,dx,dy).rgb,lum)),
                 max(dot(tex2Dgrad(_MainTex,i.uv+dy,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dy,dx,dy).rgb,lum)));
  float painted=smoothstep(.14,.4,high-mid)*smoothstep(.08,.28,mid)*saturate(size);
  edge=max(edge,painted*(zone==4?.24:.40));
 }
 #ifdef CB_EF42
 // Reuse the private depth guide, no scene colour grab. Sample towards the
 // light at a physical distance and reject hair behind or far from the face.
 float contact42=0;
 float pile42=0;
 // Integrate the fibre fringe over the camera-visible lock, in bind-space.
 // The private guide identifies fleece coverage even at a front-facing hem.
 float phase42=dot(i.bind,float3(3510,371,1431));
 float footprint42=fwidth(phase42);
 UNITY_BRANCH if(zone==3&&_EF42HasPile>.5&&pixel<.0019&&_EF42Mix.w>.001){
  float fine42=sin(phase42+.55*sin(phase42*.43))*(1-smoothstep(1.4,3.14,footprint42));
  float tuft42=.55+.109*fine42+.076*sin(phase42*.49)+.055*sin(phase42*.193);
  float radius42=min(32.,.0047/max(.00001,pixel));
  float2 axis42=float2(.21*n.x,1.);
  #if UNITY_UV_STARTS_AT_TOP
   axis42.y=-_ProjectionParams.x;
  #endif
  float2 reach42=axis42*radius42;
  float2 a42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*tuft42)),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float2 b42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*.94)),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float fur42=step(1024.5,a42.y)*step(-.003,z-a42.x)*(1-smoothstep(.055,.085,z-a42.x));
  float shade42=step(1024.5,b42.y)*step(-.003,z-b42.x)*(1-smoothstep(.055,.085,z-b42.x));
  float2 c42=_CBInkBuffer.Load(int3(clamp(p+int2(round(reach42*(tuft42*.59))),int2(0,0),int2(_CBInkFrame.xy)-1),0));
  float short42=step(1024.5,c42.y)*step(-.003,z-c42.x)*(1-smoothstep(.055,.085,z-c42.x));
  pile42=(.27*fur42+.13*shade42+.21*short42)*(1-smoothstep(.00064,.0019,pixel))*_EF42Mix.w;
 }

 UNITY_BRANCH if(zone==1&&pixel<.002&&_EF42Mix.z>.001){
  float2 toward=float2(.52*L.x,.93+.16*L.y);
  #if UNITY_UV_STARTS_AT_TOP
   toward.y*=-_ProjectionParams.x;
  #endif
  float2 offset=toward*min(26.,.00265/max(pixel,.00001));
  float h0=E42Lock(p,z,int2(round(offset)));
  float h1=E42Lock(p,z,int2(round(offset*.76)));
  float h2=E42Lock(p,z,int2(round(offset*1.08)));
  contact42=(.55*h0+.25*h1+.20*h2)*(1-smoothstep(.00072,.002,pixel))*_EF42Mix.z;
 }
 clip(max(max(contact42,pile42),edge)-.004);
 #else
 clip(edge-.004);
 #endif
 half3 base=tex.rgb*saturate(_CBTint.rgb);
 #ifndef UNITY_COLORSPACE_GAMMA
 base=LinearToGammaSpace(base);
 #endif
 half3 dye=lerp(half3(.47,.43,.53),_CBStrokeTint.rgb,saturate(_CBStrokeTune.z));
 // Pale rose and lavender hair keep chroma on their dark side. Do not
 // shift the palette of dark fibres or a manually selected fixed ink.
 if(zone==3){
  half pastel=smoothstep(.52,.88,min(base.r,base.b))*smoothstep(.04,.19,base.r-base.g);
  dye=lerp(dye,dye*half3(.94,1.27,1.16),pastel);
 }
 half3 ink=lerp(base*dye,base*.73,sun*.44)*_CBEdge.rgb;
 // Keep light-facing silhouette highlights. Internal intersections stay tinted.
 float rim=coverage.y*smoothstep(.30,.86,sun);
 if(zone==3)ink=lerp(ink,lerp(base,half3(.82,.92,1),.56),rim);
 else ink=lerp(ink,base*.90,rim*.55);
 #ifdef CB_EF43
 // Multiply the visible texel in display space. A neutral fibre retains
 // its local hue, warmer pigments pick up an umber key instead of cyan.
 half warm=smoothstep(.025,.26,base.r-base.b);
 half3 key=lerp(half3(.59,.564,.595),half3(.625,.485,.383),warm);
 if(zone<=2)key=half3(.617,.396,.338);
 else if(zone==3){
  half rose=smoothstep(.048,.24,base.r-base.g)*smoothstep(-.12,.12,base.b-base.g);
  key=lerp(key,half3(.602,.432,.512),rose);
 }else key=lerp(key,_CBStrokeTint.rgb,.46);
 half3 localDye=lerp(half3(.49,.46,.48),key,saturate(_CBStrokeTune.z));
 half shadow=1-smoothstep(.05,.36,dot(base,half3(.24,.66,.10)));
 half weight=lerp(.95,1.09,sun)+.13*shadow-.058*silhouette;
 ink=base*saturate(localDye*weight)*_CBEdge.rgb;
 #else
 #ifdef CB_EF42
 if(_CBStrokeTune.w<.99){
  half Y=dot(base,half3(.24,.66,.10));
  if(zone==3){
   half3 shadowDye=lerp(base*.48,half3(.30,.365,.48)*Y,smoothstep(.38,.86,Y));
   half3 coloured=lerp(shadowDye,base*dye,.43);
   half3 lit=lerp(coloured,base,.11+.16*sun);
   ink=lerp(lit,coloured*.88,silhouette)*_CBEdge.rgb;
  }else if(zone<=2){
   half3 skinInk=lerp(base*dye,half3(.545,.337,.276)*Y,.53);
   ink=lerp(skinInk,base,.045+.115*sun)*(1-.08*silhouette)*_CBEdge.rgb;
  }else if(zone<7){
   ink=base*dye*_CBEdge.rgb*(.93+.18*sun);
  }
 }
 #endif
 #endif
 ink=lerp(ink,_CBInkFixed.rgb,_CBInkFixed.w);
 #ifndef UNITY_COLORSPACE_GAMMA
 ink=GammaToLinearSpace(saturate(ink));
 #endif
 half alpha=saturate(edge*_CBInkScale.y*_CBStrokeStyle.y*_CBStrokeTune.y*(1-.26*sun)*saturate(_CBTint.a));
 #ifdef CB_EF42
 alpha*=saturate(_EF42Mix.x);
  #ifdef CB_EF43
  if(zone==3&&_CBFeatureRole>5.5){
   float near43=1-smoothstep(.0035,.011,pixel);
   alpha*=1-.74*near43*CBInkEnd(i);
  }
  #endif
 #endif
 if(_CBFeatureRole>5.5)alpha*=1-CBFeatureRead(i.pos);
 #ifdef CB_EF42
 half ambient42=(.213*contact42+.83*pile42)*(1-alpha)*_EF42Mix.x;
 half4 result=half4(ink*alpha+lerp(half3(.235,.156,.113),min(half3(.19,.18,.226),base*.46),step(.001,pile42))*ambient42,alpha+ambient42);
 #else
 half4 result=half4(ink*alpha,alpha);
 #endif
 return CBSceneInk(result,i.wp,mul((float3x3)UNITY_MATRIX_I_V,i.normal));
}
#endif
