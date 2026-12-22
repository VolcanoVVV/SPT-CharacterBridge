#ifndef CB_WEATHER_V1
#define CB_WEATHER_V1
// V1 command-buffer inputs. A missing client binding must be an identity.
float4 _CBEnvView1; // version, camera metres, fog blend, distance blend
float4 _CBEnvSky1;  // fog signal, rainfall, snowfall, terrain snow
float4 _CBEnvLand1; // roof, enclosure, actor snow, temperature C
float4 _CBEnvAir1;  // wind X/Z, daylight, winter precipitation mode
float4 _CBEnvTint1; // fog colour in current working space, availability bits
float4 _CBWeatherReduction; // zero-safe suppression for fog, distance, snow; w reserved
#ifndef CB_CUSTOM_WEATHER_STYLE
float3 CBWeatherStyle(float3 response,float3 normal,float4 region){return response;}
#else
float3 CBWeatherStyle(float3 response,float3 normal,float4 region);
#endif
float CBWeatherAvailable(float bit){return fmod(floor(_CBEnvTint1.w/bit),2.0);}
float CBWeatherMask(float3 normal,float4 region){
 // No face/eye or bare-skin frosting. Metals shed some snow.
 return smoothstep(.34,.88,normal.y)*(1-saturate(max(region.x,region.w)))*(1-.45*saturate(region.z));
}
half4 CBWeatherSurface(half4 rgba,float3 n,float4 region,float allowSnow){
 if(_CBEnvView1.x!=1 || rgba.a<.0001)return rgba;
 float3 rgb=rgba.rgb/rgba.a;
 float3 response=saturate(CBWeatherStyle(float3(_CBEnvView1.zw,_CBEnvLand1.z),n,region)*(1-saturate(_CBWeatherReduction.xyz)));
 float farWeight=response.y;
 float luma=dot(max(rgb,0),float3(.2126,.7152,.0722));
 float snow=response.z*CBWeatherMask(n,region)*allowSnow;
 float3 frost=min(1,luma*1.26+min(luma*2,.22))*float3(.90,.95,1);
 rgb=lerp(rgb,frost,.74*snow);
 rgb=lerp(rgb,dot(rgb,float3(.2126,.7152,.0722)).xxx,.18*farWeight);
 // Haze is atmospheric colour, not opacity. Preserve premultiplied coverage.
 rgb=lerp(rgb,_CBEnvTint1.rgb,response.x);
 return half4(rgb*rgba.a,rgba.a);
}
#endif
