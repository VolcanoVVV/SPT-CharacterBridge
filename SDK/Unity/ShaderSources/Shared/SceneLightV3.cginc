// Shared Lighting 3.0. Linear radiance in, multiplicative transmission out.
// Keep the exact V2 path when the client does not bind this contract.
float4 _CBLight3;  // adapted diffuse, amount, enclosure, active
float4 _CBTint3;
float3 CBAdaptiveLight(float3 legacy,float3 local,float3 incident,float ground,
                       float3 normal,float direct,float face,float4 part){
 float level=_CBLight3.x;
 float3 hue=clamp(_CBTint3.rgb,.73,1.28);
 // Apply gentle form shading to clothing and hair. The face module has
 // already painted the nose and cheek; it owns the terminator.
 float shape=1+(1-face)*(.075*normal.y+.14*(direct-.5)*saturate(_CBSceneSun.w*4));
 // Balance the studio paint gain and V2 material contrast lost in shade.
 // Preserve the floor, pure black dyes, chroma and local shadow boundaries.
 float recovery=smoothstep(.14,.53,level);
 float compensate=lerp(.195+.10*saturate(part.y),-.078,saturate(part.x));
 float gain=min(.965,level*(1+compensate*recovery))*shape;
 float3 fill=gain*gain*hue;
 // Preserve brighter incident light and keep beam response local. Attenuate
 // incremental highlights in proportion to the remaining linear headroom.
 float3 diffuse=max(fill,incident*incident);
 float3 mapped=(diffuse+local*(1-saturate(diffuse)*.82))*ground;
 // Keep a smooth identity near zero scene mix without raising the black floor
 // at the normal setting. Equalize in scene-linear space before display transfer.
 float a=smoothstep(0.,.58,_CBSceneState.x);
 return lerp(legacy,lerp(float3(1,1,1),mapped,a),saturate(_CBLight3.y));
}
