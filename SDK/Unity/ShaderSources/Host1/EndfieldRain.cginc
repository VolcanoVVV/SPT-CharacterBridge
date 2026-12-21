// Adapted from chris0214/Arknights-Endfield-MME-Shader (MIT), endfield_cloth.hlsl
// f9e90932a25678101e3e28a8d91663fa0706a4ed, lines 1012-1084.
// Copyright (c) 2026 克里斯提亚娜. See EndfieldRain-LICENSE.txt.
// The shape, coverage and phase here are procedural; no MME textures required.
float4 _CBRainCap; // enable, normal strength, lifetime in seconds, side coverage
float2 CBImpact(float2 pos,float px,float time,float2 light,float wet,float4 response,float up){
 float2 grid=pos*56;
 float3 seed=CBHash(floor(grid)+float2(3,91));
 float2 q=frac(grid)-.5-(seed.xy-.5)*.48;
 q.y*=.76+.24*seed.x;
 float radius=.077+.105*seed.x*seed.x;
 float2 xy=q/radius;
 float r=length(xy);
 float aa=clamp(px*22.5/radius,.04,.96);
 float speed=.24+.13*seed.y;
 float age=frac(time*speed-seed.z);
 float life=max(.001,_CBRainCap.z*speed);
 float cap=1-smoothstep(.18*life,life,age);
 float trace=saturate(1-(age-life)/min(2*life,1-life));
 float incidence=lerp(saturate((up-.5)*5+.5),1,_CBRainCap.w);
 float coverage=(1-smoothstep(1-aa,1+aa,r))*saturate(incidence*wet*response.x*2.05);
 float2 bend=xy*saturate((.45+.55*cap)*_CBRainCap.y);
 float z=sqrt(saturate(1-dot(bend,bend)));
 float glint=pow(saturate(dot(bend,light)*.56+z*.82849),min(64,3/(aa*aa)));
 float arc=saturate(-dot(xy,light))*smoothstep(.28,.88,r);
 return coverage*float2(.105*trace*(.48+.52*r)+.24*cap*r,cap*(glint*1.38+arc*.49)+.026*trace);
}
float2 CBImpactLayer(float3 p,float px,float time,float2 l,float wet,float4 response,float3 w,float up){
 return CBImpact(p.xy,px,time,l,wet,response,up)*w.z+
        CBImpact(p.zy,px,time,l*float2(-1,1),wet,response,up)*w.x+
        CBImpact(p.xz,px,time,l,wet,response,up)*w.y;
}
