// Coordinates are measured in bind-space half eye separations. R/G encode
// signed distance thresholds for light arriving from -X / +X, B hair, A cheek.
float4 _Z40Shape, _Z40Detail;
float _Z40Region;
bool Z40EyeSlot(){return _CBZenEye>.5 || _Z40Region==3;}
bool Z40Receiver(){return _Z40Region==1 || Z40EyeSlot();}
float Z40Edge(float d,float w){
 float aa=max(w,.65*fwidth(d));
 return smoothstep(-aa,aa,d);
}
float3 Z40Skin(VOut i,float3 pigment,float3 key){
 float4 anchor=CBZenFrame();
 if(anchor.w<.0001)return pigment;
 float2 p=(i.rest.xy-anchor.xy)/anchor.w;
 float2 uv=saturate(p/7+.5);
 float4 mask=_Z30Face.SampleLevel(sampler_View,uv,0);
 float2 pair=mask.rg;
 if(_Z30Layer.z>.5)pair=_CBZenSDF.Sample(sampler_View,i.uv.xy).rg;
 float3 l=ZHead(key);
 // No division at the poles, no sign jump across the bridge or back seam.
 float side=smoothstep(-.19,.19,l.x);
 float cutoff=lerp(pair.x,pair.y,side);
 float pole=1-smoothstep(.03,.43,length(l.xz));
 float front=.5+.5*l.z;
 float threshold=lerp(front,.77,pole) + _Z40Shape.z*l.y*clamp(p.y+.76,-1,1);
 float distanceToLight=threshold-lerp(cutoff,.53,pole);
 float lit=Z40Edge(distanceToLight,_Z40Shape.x);
 // Oblique light leaves a triangular island of warm skin beneath the far eye.
 float oblique=smoothstep(.27,.84,abs(l.x))*(1-smoothstep(.35,.94,-l.z));
 float farEye=smoothstep(.06,.45,-p.x*l.x);
 float pocket=mask.a*oblique*farEye*_Z40Detail.x;
 lit=lerp(lit,1,pocket);
 float2 tip=_CBZenTip.w>.5?_CBZenTip.xy:float2(0,-.91);
 #ifdef CB_REST_MODE
 // Light shapes a small lobe inside a fixed, depth-tested tip footprint.
 // The cheek chart and fringe are addressed in the same undeformed frame.
 float2 tipDelta=p-tip;
 float2 nose=(tipDelta+float2(.036*l.x,.031*l.y))*float2(1.1,.76);
 #else
 float2 nose=(p-tip+float2(.071*l.x,.062*l.y))*float2(1.1,.76);
 #endif
 float spot=1-Z40Edge(length(nose)-.085,.034);
 #ifdef CB_REST_MODE
 float tipDepth=(i.rest.z-anchor.z)/anchor.w;
 float gate=1-smoothstep(.105,.17,length(tipDelta*float2(1,.78)));
 if(_CBZenTip.w>.5)gate*=smoothstep(_CBZenTip.z-.32,_CBZenTip.z-.11,tipDepth);
 spot*=gate;
 #endif
 float bridge=smoothstep(.12,.87,length(l.xy));
 float noseShadow=spot*(.48+.52*bridge)*_Z40Detail.y;
 // Baked silhouette is local to this face. Sample toward the source.
 float2 castUV=uv+l.xy*(.023+.017*saturate(1-l.z));
 #ifdef CB_REST_MODE
 // Limit the travel of the projected fringe to its brow neighbourhood.
 castUV=uv+clamp(castUV-uv,-.026,.026);
 #endif
 float cast=_Z30Face.SampleLevel(sampler_View,saturate(castUV),0).b;
 cast*=smoothstep(-.66,.14,p.y)*smoothstep(-.55,.38,l.z)*_Z40Detail.z;
 // A single shadow budget, including bangs and nose. Never multiply three shadows.
 float shadow=max(1-lit,max(noseShadow,cast));
 float3 tint=lerp(float3(1.025,1.005,.99),float3(.837,.755,.797),shadow*_Z40Shape.y);
 float edge=smoothstep(1.37,1.95,abs(p.x)+.155*max(0,-p.y));
 float rim=edge*smoothstep(.12,.92,-l.z)*(.57+.43*tanh(2.6*p.x*l.x))*_Z40Detail.w;
 tint=lerp(tint,float3(1.055,1.015,.992),rim);
 return pigment*tint;
}
