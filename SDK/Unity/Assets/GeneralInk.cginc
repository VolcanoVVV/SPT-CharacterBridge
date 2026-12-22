// Adapt the shared stroke kernel to the client brush. The blit material
// owns _MainTex, so never use that binding for a skinned draw.
#define _MainTex _CBStrokeAtlas
#define _CBMmd _CBBrushMmd
#define _CBTint _CBBrushTint
#define _CBEdge _CBBrushEdge
#define _CBStrokeStyle _CBBrushStyle
#define _CBStrokeTint _CBBrushDye
#define _CBStrokeTune _CBBrushTune
#define _CBVeilUV _CBBrushVeil
#define _CBFeatureRole _CBBrushRole
#define _CBFeatureHair _CBBrushHair
#include "Assets/ArtInk.cginc"
float4 _CBPenST;
InkPixel GeneralVertex(InkInput v){
 v.uv=v.uv*_CBPenST.xy+_CBPenST.zw;
 return InkVertex(v);
}
#ifdef CB_INK_TRACE
float4 _CBBrushOrbit;
float3 _CBFaceAxisX,_CBFaceAxisY;
// Use the same slope rejection, signed IDs and eight-tap rings as ArtInk.
// Subtract the exterior hit from the combined hit before scaling folds.
float2 GeneralRing(int2 p,float z,float2 slope,float pixel,int r,float2 radii){
 float2 hits=InkRing(p,z,slope,pixel,r);
 return float2(hits.y,max(0,hits.x-hits.y))*saturate(radii-(r-1));
}
half4 GeneralTrace(InkPixel i):SV_Target{
 half4 tex=InkBase(i.uv);
 if(_CBVeilUV.z>_CBVeilUV.x&&all(i.uv>=_CBVeilUV.xy)&&all(i.uv<=_CBVeilUV.zw))discard;
 float z=i.depthWidth.x;
 float d=max(.001,z+_CBInkFrame.z);
 float pixel=2*lerp(d,1.,unity_OrthoParams.w)/max(.001,abs(UNITY_MATRIX_P._m11)*_CBInkFrame.y);
 float2 slope=clamp(float2(ddx(z),ddy(z)),-3*pixel,3*pixel);
 float2 dx=ddx(i.uv),dy=ddy(i.uv);
 float3 n=normalize(i.normal+1e-6);
 float3 L=mul((float3x3)UNITY_MATRIX_V,_CBSelfLight);
 if(dot(L,L)<.01)L=float3(-.4,.8,.45);
 float sun=smoothstep(-.58,.86,dot(n,L))*_CBInkScale.z*_CBStrokeStyle.z;
 float width=_CBStrokeTint.w*i.depthWidth.y*_CBEdge.w*_CBInkScale.x*(1-.18*sun);
 float2 radii=min(float2(1,_CBBrushTune.x)*width,min(3.,.0038/pixel));
 int2 p=int2(i.pos.xy);
 // Co-planar cutout overlays may both pass ZTest Equal. Only the visible
 // guide owner may trace. Otherwise every point on the underlayer sees an
 // apparent material seam even in the middle of a smooth shoulder.
 // Hair shares one seam group, but point ownership stays per slot.
 // Half the owner spacing matches GeneralBrush.GuideIndex.
 float ownerTolerance=_CBStrokeStyle.x==3 ? (0.5/1024.) : .49;
 if(abs(_CBInkBuffer.Load(int3(p,0)).y-_CBInkIndex)>ownerTolerance||max(radii.x,radii.y)<.008)discard;
 float2 edges=GeneralRing(p,z,slope,pixel,1,radii);
 UNITY_BRANCH if(max(radii.x,radii.y)>1)edges=max(edges,GeneralRing(p,z,slope,pixel,2,radii));
 UNITY_BRANCH if(max(radii.x,radii.y)>2)edges=max(edges,GeneralRing(p,z,slope,pixel,3,radii));
 float zone=_CBStrokeStyle.x;
 float edge=max(edges.x,edges.y*_CBBrushTune.y);
 UNITY_BRANCH if(zone>=4&&zone<=6&&_CBBrushTune.z>0){
  float3 lum=float3(.26,.62,.12);
  float mid=dot(tex.rgb,lum);
  float high=max(max(dot(tex2Dgrad(_MainTex,i.uv+dx,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dx,dx,dy).rgb,lum)),
                 max(dot(tex2Dgrad(_MainTex,i.uv+dy,dx,dy).rgb,lum),dot(tex2Dgrad(_MainTex,i.uv-dy,dx,dy).rgb,lum)));
  edge=max(edge,_CBBrushTune.z*smoothstep(.14,.4,high-mid)*smoothstep(.08,.28,mid)*saturate(width)*.35);
 }
 clip(edge-.004);
 // Independent eye layers have negative guide IDs. This second guard
 // covers a recessed socket modelled into a single face/skin submesh.
 UNITY_BRANCH if(_CBBrushOrbit.w>.001 && _CBStrokeStyle.x<=2){
  float3 delta=(i.wp-_CBBrushOrbit.xyz)/_CBBrushOrbit.w;
  float2 q=float2(abs(dot(delta,_CBFaceAxisX))-1,dot(delta,_CBFaceAxisY));
  float depth=abs(dot(delta,cross(_CBFaceAxisX,_CBFaceAxisY)));
  float gate=smoothstep(.86,1.12,length(q*float2(1.34,2.12)));
  // Limit the mask in depth so the back of the head remains inked.
  edge*=max(gate,smoothstep(1.08,1.48,depth));
 }
 half3 base=saturate(tex.rgb*_CBTint.rgb);
 #ifndef UNITY_COLORSPACE_GAMMA
 base=LinearToGammaSpace(base);
 #endif
 half3 dye=_CBStrokeTint.rgb;
 if(zone==3){
  half pastel=smoothstep(.52,.88,min(base.r,base.b))*smoothstep(.04,.19,base.r-base.g);
  dye=lerp(dye,dye*half3(.94,1.27,1.16),pastel);
 }
 half3 ink=lerp(base*saturate(dye),base*.73,sun*.44)*_CBEdge.rgb;
 float rim=edges.x*smoothstep(.30,.86,sun);
 if(zone==3)ink=lerp(ink,lerp(base,half3(.82,.92,1),.56),rim);
 else ink=lerp(ink,base*.90,rim*.55);
 ink=lerp(ink,_CBInkFixed.rgb,_CBInkFixed.w);
 #ifndef UNITY_COLORSPACE_GAMMA
 ink=GammaToLinearSpace(saturate(ink));
 #endif
 half alpha=saturate(edge*_CBInkScale.y*_CBStrokeStyle.y*(1-.26*sun)*saturate(_CBTint.a));
 if(_CBFeatureRole>5.5)alpha*=1-CBFeatureRead(i.pos);
 return CBSceneInk(half4(ink*alpha,alpha),i.wp,mul((float3x3)UNITY_MATRIX_I_V,i.normal));
}
#endif
