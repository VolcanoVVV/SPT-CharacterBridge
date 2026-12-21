// Linear R = last illuminated azimuth / pi. Mirror the symmetric chart at the nose.
float CB2FaceMap(float2 uv,float side,float front,float fallbackLight){
 float reverseU=abs(_CBMapOptions.x-9)<.5?1:0;
 float2 q=float2(lerp(uv.x,1-uv.x,abs(step(side,0)-reverseU)),uv.y);
 float2 pair=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,_CBMapOptions.x>9.5?uv:q).rg;
 float value=_CBMapOptions.x>9.5&&side<0?pair.g:pair.r;
 float angle=acos(clamp(front,-1,1))*.318309886;
 float w=clamp(fwidth(value)*.72+.011,.012,.074);
 float lit=smoothstep(angle-w,angle+w,value);
 return lerp(fallbackLight,lit,smoothstep(.025,.16,abs(side)));
}
