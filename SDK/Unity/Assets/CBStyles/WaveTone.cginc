#ifndef CB_WAVE_TONE
#define CB_WAVE_TONE
// Paint (display) space. x mix, y cool fill, z exposure multiplier, w directional contrast.
// No scene texture fetch, post-processing override, global LUT or actor identifier.
float4 _CBWaveTone;
// Diffuse bounce in paint space. Recover a fraction of the light lost to
// successive tint/exposure stages. Being albedo-relative keeps ink black.
// Leave the local key, specular and any brighter channel untouched.
float3 CBWaveBounce(float3 lit,float3 pigment,float3 irradiance,float amount){
 float3 reflected=max(0,pigment)*max(0,irradiance);
 float3 excess=max(0,reflected-.86);
 reflected-=excess*excess/(.14+excess);
 return lit+saturate(amount)*max(0,reflected-lit);
}
float3 CBToneUnit(float3 v){
 return v*rsqrt(max(1.e-7,dot(v,v)));
}
float3 CBWaveGrade(float3 c, float3 normal, float3 key, float4 part, float protect, float night, float4 wave){
 float3 n=CBToneUnit(normal);
 float nl=dot(n,CBToneUnit(key));
 float face=saturate(part.x), hair=saturate(part.y), metal=saturate(part.z);
 float skin=saturate(face+part.w);
 float y=dot(c,float3(.24,.67,.09));
 float peak=max(c.r,max(c.g,c.b));
 // Retain authored line colour, eye lights, jewellery and saturated emissive details.
 float vivid=smoothstep(.24,.54,peak-min(c.r,min(c.g,c.b)));
 float glint=smoothstep(.81,1.02,y);
 float keep=max(protect,max(vivid*.78,glint*.8));
 float strength=saturate(wave.x)*smoothstep(.028,.23,y)*(1-.79*keep);
 float shade=(1-smoothstep(-.44,.78,nl))*(1-.9*face);
 float cast=saturate(.60+.30*shade+.19*(1-smoothstep(.33,.77,y))+.14*hair);
 float cool=clamp(wave.y,0,1.5)*cast*(1-.70*saturate(night));
 float3 grade=c;
 // Temper the warm shoulder and preserve hue differences, including blush.
 grade=lerp(grade,y.xxx,saturate(cool*(.13+.15*skin)));
 float3 balance=lerp(float3(-.228,-.132,.051),float3(-.177,-.113,.071),skin);
 balance+=hair*float3(-.047,-.015,.045);
 grade*=1+cool*balance*(1-.36*metal);
 grade*=clamp(wave.z,.55,1.35)*(1-.115*shade*clamp(wave.w,0,1.5)*(1-.41*metal));
 return lerp(c,max(0,grade),strength);
}
float3 CBWaveGrade(float3 c, float3 normal, float3 key, float4 part, float protect, float night){
 return CBWaveGrade(c,normal,key,part,protect,night,_CBWaveTone);
}
#endif
