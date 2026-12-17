// Generic painted iris. Custom UV layouts and refraction live in private shaders.
half3 CBIris(VOut i,out half3 worldNormal){
 worldNormal=normalize(i.normal);
 return toPaint(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb);
}
