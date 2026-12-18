// CharacterBridge material contract. Share the shade sampler on D3D11.
UNITY_DECLARE_TEX2D(_Shade);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CBPacked);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CBEmission);
UNITY_DECLARE_TEX2D_NOSAMPLER(_CBRamp);
float4 _CBLightShape;    // band, threshold, continuous light, wrap
float4 _CBFinishShape;   // specular strength, exponent, rim, anisotropy
float4 _CBChroma;        // saturation, contrast, gain, emission
float4 _CBShadowColor;   // RGB paint-space multiplier, shade contribution
float4 _CBMapOptions;    // channel layout, emission, ramp, normal Y sign
float4 _CBPart;          // face, hair, metal, skin
float4 _CBPaintMode;     // technique and eye flag, also used by standard Wave materials
#ifdef CB_EF40
float4 _EF40Mix,_EF40Flags;
#endif
struct CBStudioData {
 #ifdef CB_DIRECTED_PAINT
 half4 mask;
 #endif
 half3 albedo, shade, emission;
 #ifdef CB_EF_STYLE
 half4 field;
 #endif
 half ao, roughness, metal, gloss, ink;
};
CBStudioData CBDecodeStudio(float2 uv) {
 CBStudioData s;
 s.albedo=toPaint(tex2D(_MainTex,uv).rgb*_Color.rgb);
 s.shade=toPaint(UNITY_SAMPLE_TEX2D(_Shade,uv).rgb*_Color.rgb);
 s.ink=smoothstep(.10,.78,tex2D(_Ink,uv).r);
 s.ao=1;s.roughness=lerp(.60,.24,_CBPart.z);s.metal=_CBPart.z;s.gloss=1;
 s.emission=0;
 #ifdef CB_DIRECTED_PAINT
 s.mask=half4(.25,.75,.5,1);
 #endif
 #ifdef CB_EF_STYLE
 s.field=0;
 #endif
 if(_CBMapOptions.x>.5){
  half4 p=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,uv);
  #ifdef CB_DIRECTED_PAINT
  s.mask=p;
  #endif
  if(_CBMapOptions.x<1.5){s.ao=p.r;s.roughness=p.g;s.metal=p.b;} // ORM
  else if(_CBMapOptions.x<2.5){s.ao=p.b;s.roughness=p.r;s.metal=p.g;} // RMA
  else if(_CBMapOptions.x<3.5){s.metal=p.r;s.ao=p.g;s.roughness=1-p.a;
   #ifdef CB_EF40
   s.field=p;s.ao=lerp(p.g,lerp(1,p.b,.57),_EF40Mix.x*_EF40Flags.x);
   #endif
  } // mask
  else if(_CBMapOptions.x<4.5){s.gloss=p.r;s.ao=p.g;s.roughness=1-p.b;} // toon
  else if(_CBMapOptions.x<5.5)s.ao=p.r;
  #ifdef CB_EF_STYLE
  else s.field=p;
  #endif
 }
 if(_CBMapOptions.y>.5)s.emission=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBEmission,_Shade,uv).rgb);
 return s;
}
