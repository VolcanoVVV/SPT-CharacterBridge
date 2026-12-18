// Premultiplied coverage-aware edge resolve. Never manufacture coverage
// outside a character or sample the underlying game framebuffer.
half4 portrait=tex2D(_MainTex,i.uv);
UNITY_BRANCH if(portrait.a>.002){
 float2 dx=float2(_MainTex_TexelSize.x,0);
 float2 dy=float2(0,_MainTex_TexelSize.y);
 half4 l=tex2D(_MainTex,i.uv-dx),r=tex2D(_MainTex,i.uv+dx);
 half4 u=tex2D(_MainTex,i.uv+dy),d=tex2D(_MainTex,i.uv-dy);
 half3 lum=half3(.22,.68,.10);
 half2 gradient=abs(half2(dot(r.rgb-l.rgb,lum),dot(u.rgb-d.rgb,lum)));
 half weight=smoothstep(.042,.21,max(gradient.x,gradient.y));
 half4 pair=lerp(l+r,u+d,saturate(.5+4*(gradient.x-gradient.y)));
 half3 local=pair.rgb*(portrait.a/max(.001,pair.a));
 portrait.rgb=lerp(portrait.rgb,local,.29*weight*saturate(pair.a*.65));
}
