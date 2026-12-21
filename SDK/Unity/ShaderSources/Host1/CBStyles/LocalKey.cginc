#ifndef CB_SCENE_KEY
#define CB_SCENE_KEY
// Supplied by Portrait per draw. Sky.w is zero in menus and after the group.
#ifdef CB_SCENE_DRAFT
// Material-local, editor-only light fixtures. Do not touch global lighting.
float4 _CBLampTest,_CBLampColor,_CBTestSky,_CBTestFloor,_CBTestSun;
#define _CBEnvSky float4(_CBTestSky.rgb,_CBLampTest.w)
#define _CBEnvFloor _CBTestFloor
#define _CBEnvSun _CBTestSun
#define _CBEnvDirection float4(.44,.72,.54,0)
#define _CBEnvBulb float4(_CBLampTest.xyz,.07716)
#define _CBEnvColor _CBLampColor
#define _CBEnvCone float4(0,0,0,-2)
#define _CBEnvLeft float4(0,0,0,0)
#define _CBEnvRight float4(0,0,0,0)
#else
float4 _CBEnvSky,_CBEnvFloor,_CBEnvSun,_CBEnvDirection;
float4 _CBEnvBulb,_CBEnvColor,_CBEnvCone,_CBEnvLeft,_CBEnvRight;
#endif
float CBLocalRay(float3 wp,out float3 l) {
 float3 ray=_CBEnvBulb.xyz-wp;
 float d2=dot(ray,ray);
 l=ray*rsqrt(max(d2,.00001));
 float r=saturate(d2*_CBEnvBulb.w);
 float cone=_CBEnvCone.w<0?1:smoothstep(_CBEnvCone.w,max(_CBEnvCone.w+.00001,lerp(_CBEnvCone.w,1,.55)),dot(-l,_CBEnvCone.xyz));
 return _CBEnvColor.w*cone*(1-r)*(1-r)/(1+4*r);
}
// Blend at the vertex before projecting into the skinned head frame.
// Keep the actual self-shadow map in its own light frame.
float3 CBLocalKey(float3 key,float3 wp,float response){
 float3 result=key;
 UNITY_BRANCH if(_CBEnvSky.w>0&&_CBEnvColor.w>.0001&&response>0){
 float3 ray=0;
 float energy=CBLocalRay(wp,ray)*dot(_CBEnvColor.rgb,float3(.30,.59,.11));
 float fill=.30+.73*_CBEnvSun.w+.44*dot(_CBEnvSky.rgb,float3(.30,.59,.11));
 float influence=saturate(response*_CBEnvSky.w*1.32*energy/(fill+energy));
 // Opposing light is a rim. Do not normalize a near-zero resultant.
 influence*=smoothstep(-.965,-.55,dot(key,ray))*saturate(dot(ray,ray));
 float3 b=lerp(key,ray,influence);
 result=influence>0?b*rsqrt(max(dot(b,b),1e-6)):key;
 }
 return result;
}
#endif
