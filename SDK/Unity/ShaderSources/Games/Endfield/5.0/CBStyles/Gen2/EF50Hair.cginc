// Separate the broad dye response from the two reflection bands.
// BA are directional data only on explicitly marked split-normal maps.
float3 EF50Normal(float3 n,float3 tangent,float3 bitan,float2 xy,float strength){
 float2 slope=xy*strength;
 return E25U(n*sqrt(max(.025,1-saturate(dot(slope,slope))))+tangent*slope.x+bitan*slope.y);
}
float3 EF50Hair(EF12Input a,EFKey k,float3 specN,float3 tanU,float3 tanV,float vis){
 float2 flow=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Chart,_Shade,a.uv*_EF25ChartST.xy+_EF25ChartST.zw,0).rg*2-1;
 float3 strand=(_EF25Layout.z>.5&&dot(flow,flow)>.06)?flow.x*tanU+flow.y*tanV:tanV;
 strand=E25U(strand-specN*dot(specN,strand));
 float3 h=E25U(k.dir+a.view);
 float3 n=a.n;
 float nl=dot(n,k.dir);
 float4 ramp=EF50Ramp(nl);
 float3 hairP=_EFRegion.y==7?saturate(a.packed.rgb):float3(.15,.33,.6);
 float stroke=_EF40Flags.y>.5?UNITY_SAMPLE_TEX2D_SAMPLER(_EF40Detail,_Shade,a.uv).r:.5;
 float shift=(stroke-.5)*.32*_EFLocks.x+.055*a.normalRG.x;
 float along=dot(strand,h);
 float halfN=dot(specN,h);
 float spread=min(.09,fwidth(along));
 float thin=(along+(.091+shift)*halfN)/(.088+spread);
 float broad=(along+(-.19+.57*shift)*halfN)/(.24+spread);
 float core=exp2(-thin*thin)*(.088/(.088+spread));
 float silk=exp2(-broad*broad)*(1-.65*core);
 float edge=smoothstep(.025,.48,abs(dot(specN,a.view)));
 float3 specColor=lerp(float3(.93,.95,1),a.base,.36);
 if(_EF50Flags.z>.5)specColor*=lerp(1,E40Spec(float2(core,edge)),.54);
 float3 base=a.base*exp2(_EFHair.x)*lerp(.69,1.06,saturate(.58*ramp.a+.42*(nl*.5+.5)));
 base*=lerp(1,clamp(ramp.rgb,.68,1.32),.31);
 float energy=vis*edge*(.24+.76*ramp.a)*(.45+.55*hairP.b)*(1-.49*hairP.g);
 float3 shine=(.22*core*specColor+.104*silk*(.46+.54*a.base))*energy;
 float pale=smoothstep(.45,.87,E25Y(a.base))*(1-saturate(2*(max(a.base.r,a.base.g)-min(a.base.b,a.base.g))));
 float dark=1-smoothstep(.16,.59,E25Y(a.base));
 float depth=saturate(.56*a.contact.z+.44*hairP.g);
 base*=lerp(1+.073*pale*_EF43Hair.x,.63-.20*depth,dark);
 base*=lerp(.79,1,vis);
 float weight=_EF50Mix.y*_EFHair.z*_EF25Tune.z;
 return base+shine*weight*(.82+.31*_EF43Hair.y);
}
