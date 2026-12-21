// Endfield 2.6. Work in the SDK's paint space. Scene response remains downstream.
// x dark pigment density, y reflection level, z grazing light, w shape contrast.
float4 _EF26Light;
#ifdef CB_EF40
 #include "EF40.cginc"
#endif
float E26Rim(float3 n,float3 v,float3 l){
 float edge=1-saturate(abs(dot(n,v)));
 float3 back=E25U(l-v*(1.13*dot(v,l)+.13));
 float flight=smoothstep(-.08,.73,dot(n,back));
 float thin=edge*edge*edge;
 float lineLight=thin*thin*(.05+.74*flight)+thin*(.055+.18*flight);
 // Rim from a narrow rear source on the side opposite the main key.
 float backCard=pow(saturate(dot(n,-back)),3)*smoothstep(.45,.98,edge);
 return (lineLight+backCard*.64)*_EF26Light.z*_EFLight.z;
}
float E26Mix(float k){return saturate(_EF25Tune.x*(k==3||k==8?_EF25Tune.z:_EF25Tune.w));}
#ifdef CB_EF43
// Height in half eye spans, shared by the distance and portrait paths.
float E43CrownHeight(float3 up,float3 h){
 return 2.37+1.88*clamp(dot(up,h),-.42,.88)+_EFLocks.y;
}
#endif
float3 E26Fibre(inout EF12Input a,float3 tangent,float3 bitangent,float4 map,float key,float rim,float power){
 float fur=_EF25Layout.x==8?1:0;
 float3 n=a.n;
 float3 h=E25U(a.view+a.light);
 float2 flow=_EF25Layout.z>.5?map.rg*2-1:float2(0,1);
 float3 t=E25U(dot(flow,flow)>.06?flow.x*tangent+flow.y*bitangent:a.strand);
 float root=_EF25Layout.z>.5?map.b:.5;
 float cavity=_EF25Layout.z>.5?map.a:1;
 float4 p=_EFRegion.y==7?a.packed:float4(.0,.10,.48,.18);
 float y=E25Y(a.base),dark=1-smoothstep(.29,.59,y);
 float3 dye=a.base*exp2(_EFHair.x)*(1+float3(.075,-.008,-.093)*_EFHair.y);
 float valley=saturate(p.g*.60+(1-cavity)*.88+.12*root);
 float depth=saturate((.14+valley*.43+(1-key)*.20)*_EFLocks.w);
 float visibility=lerp(.85,1.0,cavity)*(1-depth*.85);
 float3 darkDye=lerp(float3(.35,.426,.443),float3(.512,.625,.663),key);
 float3 paleDye=lerp(float3(.64,.636,.732),float3(.91,.916,.95),key);
 float3 shade=lerp(paleDye,darkDye,saturate(dark*_EF26Light.x));
 float3 c=dye*shade*lerp(1,visibility,.51+.49*dark);
 // Bind-space cylindrical highlight. Head tilt moves the band, while
 // the baked strand field breaks up its outline independently of screen UV.
 float3 headUp=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 rel=(a.bindPos-_EF25Anchor.xyz)/max(.001,_EF25Anchor.w);
 float crown=smoothstep(.20,.68,rel.y)*(1-smoothstep(2.78,4.3,rel.y));
 float split=a.normalRG.x*_EFRegion.z;
 float width=clamp(_EFHair.w,.28,3);
 float elevation=1.41+1.63*clamp(dot(headUp,h),-.28,.84);
 float along=(rel.y-elevation+.092*rel.x*rel.x+.22*split+.092*(p.b-.5))/width;
 float focus=exp2(-8.7*along*along);
 #ifdef CB_EF43
 // Forward the chart direction already used by this lobe to E41Hair.
 // Keep a.strand untouched when the chart is missing or degenerate.
 float blend43=saturate(_EF43Hair.y*_EF41Mix.z*_EF30Light.z);
 if(fur==0 && _EF41Source.w>.5 && _EF25Anchor.w>.001 && a.contact.y>=0 && blend43>0){
  if(_EF25Layout.z>.5 && dot(flow,flow)>.06 && dot(t,t)>.5)a.strand=t;
  // Reserve a soft base at the same height for the far LOD. The portrait
  // path supplies the fine reflection and fades out with distance.
  float offset=(rel.y-E43CrownHeight(headUp,h)+.031*rel.x*rel.x+.18*split)/width;
  focus=lerp(focus,.32*exp2(-6*offset*offset),dark*blend43);
 }
 #endif
 float nv=saturate(dot(n,a.view));
 float turn=smoothstep(.09,.85,nv);
 float strength=crown*turn*(1-fur)*step(.001,_EF25Anchor.w);
 float side=saturate(.27+.73*turn);
 c*=1-(1-side)*(.30+.53*dark);
 c*=1-.38*dark*(1-smoothstep(-.5,1.24,rel.y))*step(.001,_EF25Anchor.w)*(1-fur);
 c*=1-.175*(1-dark)*(1-turn);
 float pale=smoothstep(.74,.9,y);
 c=lerp(c,lerp(E25Y(c).xxx,c,.69)*1.087,pale);
 // Fleece has a broad, neutral return. It must not inherit the cool hair tint.
 float3 wool=lerp(E25Y(a.base).xxx,a.base,.72)*lerp(float3(.735,.74,.82),float3(1.055,1.056,1.057),key);
 wool*=1-.165*valley;
 c=lerp(c,wool*.97,fur);
 // A broad longitudinal lobe under a narrower break-up band. Attenuate
 // the narrow term as the footprint spans multiple fibres.


 float s=(dot(t,h)+_EFLocks.y+.135*split+(p.b-.5)*.09)/width;
 float aa=min(.32,fwidth(s)*.65);
 float3 band=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Silk,_EF25Chart,
   (float2(255*saturate(.5+.5*s),31*root)+.5)/float2(256,32),0).rgb;
 float breakup=clamp(1+_EFLocks.x*(split*.54-p.g*.28),.32,1.33);
 float gate=smoothstep(.17,.91,dot(n,h))*smoothstep(-.20,.77,dot(n,a.light));
 float shine=(band.r*.153*(.06/(.06+aa))+band.g*.073+band.b*.035)*breakup;
 float3 spec=lerp(float3(.94,.94,1),float3(1,.848,.724),dark);
 c+=spec*((.102+.109*dark)*focus*strength*breakup*power*_EFHair.z*_EF26Light.y);
 c+=spec*(shine*gate*.79*(1-.62*valley)*power*_EFHair.z*_EF26Light.y*(1-.62*fur));
 c+=float3(1,.98,.91)*rim*power*(1-.27*fur)*(1-.3*root);
 c+=float3(.009,.011,.022)*(1-dark)*(1-key)*power;
 c*=lerp(1,1+.24*(key-.56),fur);
 #ifdef CB_EF27
 c=E27Fibre(c,a,a.contact,breakup,valley,power,fur);
 #endif
 #ifdef CB_EF30
 c=E30Fibre(a,c,t,h,valley,power,fur,_EF26Light.y);
 #endif
 #ifdef CB_EF40
 UNITY_BRANCH if(_EF40Mix.z+_EF40Mix.w>0)c=E40Locks(a,c,t,h,valley,power,fur);
 #endif
 return c*lerp(1,breakup,.45);
}
#ifdef CB_EF40
float3 E26Cloth(EF12Input a,float4 map,float key,float rim,float power,float selfVis){
#else
float3 E26Cloth(EF12Input a,float4 map,float key,float rim,float power){
#endif
 float3 n=a.n,l=a.light,v=a.view,h=E25U(l+v);
 float nv=saturate(abs(dot(n,v))),nl=saturate(dot(n,l)),nh=saturate(dot(n,h));
 float f=_EF25Layout.y;
 float y=E25Y(a.base);
 float dark=1-smoothstep(.19,.46,y);
 float sat=max(a.base.r,max(a.base.g,a.base.b))-min(a.base.r,min(a.base.g,a.base.b));
 float neutral=1-smoothstep(.03,.20,sat);
 float metal=f==3?1:f==0?saturate(a.surface.x):0;
 float rough=f==2?.41:f==3?.29:f==4?.37:f==5?.53:f==6?.34:f==7?.82:f==1?.76:a.surface.y;
 // One mask can cover both brushed fasteners and the fabric around them.
 float r=clamp(rough*(1-.29*metal)+.06*(.5-map.b),.22,.92);
 float vis=saturate(a.surface.z*lerp(1,map.g,.38));
 float3 dye=a.base;
 float matte=1-smoothstep(.63,.79,rough);
 float compression=dark*neutral*_EF26Light.x*(1-.49*smoothstep(.12,.30,y));
 compression*=lerp(1.51,.61,matte);
 dye*=max(.185,1-compression*float3(.54,.565,.59));
 dye=lerp(dye,E25Y(dye).xxx,.46*neutral*dark);
 float3 diffuse=dye*lerp(float3(.485,.525,.585),float3(1.12,1.12,1.135),key);
 float carbon=neutral*(1-smoothstep(.12,.22,y));
 float grey=neutral*smoothstep(.18,.34,y)*(1-smoothstep(.54,.8,y));
 diffuse*=1-grey*lerp(.25,.127,matte);
 diffuse*=lerp(1,1.14,matte*neutral*dark*(1-metal));
 diffuse*=1-.13*carbon;
 // Preserve chroma in small safety accents, and reserve white for highlights.
 float signal=smoothstep(.25,.61,sat)*smoothstep(.42,.78,y);
 diffuse=lerp(diffuse,dye*(.79+.47*key),signal);
 diffuse*=lerp(1,float3(1,1,1.002),neutral*(1-dark));
 diffuse*=lerp(.53,1,vis)*(1-.70*metal);
 // Bounded GGX direct term and two analytical studio cards in reflection space.
 float a2=r*r*r*r;
 float d=nh*nh*(a2-1)+1;
 float D=a2/max(.0003,3.14159*d*d);
 float g=(r+1)*(r+1)*.125;
 float V=.25/max(.045,lerp(nv,1,g)*lerp(nl,1,g));
 float3 F=lerp(.042.xxx,lerp(dye,.60.xxx,.26),metal);
 F+=(1-F)*pow(1-saturate(dot(h,v)),5);
 float3 beam=F*D*V*nl;
 beam=beam/(1+beam*1.68);
 float3 refl=reflect(-v,n);
 float cameraUp=dot(refl,UNITY_MATRIX_V[1].xyz);
 float dist=abs(cameraUp-.39);
 float box=1-smoothstep(.10,.14+.41*r+min(.23,fwidth(cameraUp)),dist);
 float bounce=smoothstep(-.67,.88,refl.y);
 float3 sky=lerp(float3(.07,.065,.08),float3(.309,.331,.36),bounce);
 float3 env=sky*(.34+.42*(1-r))+float3(.86,.89,.95)*box*(1-.67*r);
 #ifdef CB_EF27
 env=E27Reflection(env,refl,r,metal,nv,l);
 #endif
 float sheen=f==7?.008:f==2?.058:f==6?.155:f==5?.072:.036;
 float fibre=dot(E25U(a.strand),h);
 float soft=exp2(-21*fibre*fibre)*sheen*key;
 float edge=1-nv;
 float3 dielectric=beam*.60+soft+edge*edge*.043+env*(1-r)*.095;
 float3 conductor=beam*.88+env*lerp(.70.xxx,dye,.33);
 float3 gloss=lerp(dielectric*_EFPbr.x,conductor*_EFPbr.y,metal);
 #ifdef CB_EF40
 UNITY_BRANCH if(_EF40Mix.x>0)E40Material(a,env,dye,r,metal,nv,vis,selfVis,diffuse,gloss);
 #endif
 float3 c=diffuse+gloss*(1-.71*carbon)*power*_EF26Light.y*lerp(.59,1,vis);
 // Matte black fabric retains its black point even under studio fill.
 float soot=(1-metal)*neutral*(1-smoothstep(.205,.328,y))*smoothstep(.53,.74,rough);
 c*=max(.35,1-.39*soot*_EF26Light.x);
 c+=power*carbon*(1-r)*(1-r)*box*.115*_EF26Light.y;
 c+=rim*power*lerp(float3(.77,.88,.96),float3(.98,.98,1),metal);
 if(f==5)c=lerp(c,a.base*float3(1,.92,.88),.12*nv);
 #ifdef CB_EF27
 float contact=E27Cover(a.contact.z)*(.27+.095*(1-key))*(1-.26*metal);
 c*=max(.49,1-contact*float3(1,.966,.915));
 #endif
 #ifdef CB_EF30
 if(f!=10)c=E30BRDF(a,c,env,r,metal,f,vis,power,_EF26Light.y);
 #endif
 if(f==10)c=max(c,a.base);
 return c;
}
#ifdef CB_EF40
float3 E26Surface(inout EF12Input a,float3 tangent,float3 bitangent,float3 color,float selfVis){
#else
float3 E26Surface(EF12Input a,float3 tangent,float3 bitangent,float3 color){
#endif
 float k=_EF25Layout.x;
 float mix=E26Mix(k);
 if(mix<.0001||_EF25Layout.y==9)return color;
 float4 map=float4(.5,1,.5,1);
 if(_EF25Layout.z>.5)map=UNITY_SAMPLE_TEX2D(_EF25Chart,a.uv*_EF25ChartST.xy+_EF25ChartST.zw);
 float nl=dot(a.n,a.light);
 float wrap=smoothstep(-.28,.96,nl);
 float key=saturate(.67+(wrap-.67)*_EF26Light.w*_EFLight.x);
 float rim=E26Rim(a.n,a.view,a.light);
 float power=.45+.55*E25Day();
 float3 c;
 if(k==3||k==8)c=E26Fibre(a,tangent,bitangent,map,key,rim,power);
 #ifdef CB_EF40
 else c=E26Cloth(a,map,key,rim,power,selfVis);
 #else
 else c=E26Cloth(a,map,key,rim,power);
 #endif
 c=lerp(E25Y(c).xxx,c,_EFGrade.w);
 c*=1+float3(.03,.003,-.026)*_EFGrade.z;
 float sky=saturate(a.scene*a.daylight);
 c*=exp2(_EFGrade.y)*a.inkVisibility*(1-.39*a.rigLift);
 if(k==3)c*=lerp(1,1.15,sky*(1-smoothstep(.50,.85,E25Y(c))));
 if(k==6||k==7)c*=1+.029*smoothstep(.59,.9,E25Y(c))*(1-saturate(a.surface.x));
 float3 hot=max(c-.84,0);
 c=min(.84,c)+hot/(1+4.7*hot);
 return max(0,lerp(color,c+a.emission*_EFPbr.z,mix*(1.50-.50*mix)));
}
