// Use the atlas' point sampler for categorical data, the metal map's
// interpolating sampler for continuous maps. Keep D3D11 below 16 samplers.
UNITY_DECLARE_TEX2D(_SurfaceAtlas);
UNITY_DECLARE_TEX2D_NOSAMPLER(_SurfaceTable);
UNITY_DECLARE_TEX2D_NOSAMPLER(_SurfaceORM);
UNITY_DECLARE_TEX2D_NOSAMPLER(_SurfaceDetail);
float _RunoffLength,_SurfaceDebug;
float4 _SurfaceOptions;
struct CBRegion {
 float id,mix,ao,edge,sky,rough,metal,coat,pearl,aniso,grain;
 float4 rain;
};
CBRegion CBResolve(VOut i){
 CBRegion s=(CBRegion)0;
 UNITY_BRANCH if(_SurfaceMix>0 && i.uv.z==0 && _RainMaterial!=6){
  float2 uv=i.uv.xy;
  float4 data=UNITY_SAMPLE_TEX2D_LOD(_SurfaceAtlas,uv,0);
  if(_SurfaceOptions.x>=0)data=float4(_SurfaceOptions.x/15,1,.5,1);
  s.id=floor(saturate(data.x)*15+.5);
  float u=(s.id+.5)/16;
  float4 f=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_SurfaceTable,_SurfaceAtlas,float2(u,1./6),0);
  float4 style=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_SurfaceTable,_SurfaceAtlas,float2(u,.5),0);
  s.rain=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_SurfaceTable,_SurfaceAtlas,float2(u,5./6),0);
  s.mix=_SurfaceMix*style.x;
  s.ao=lerp(.58,1,data.y);
  s.edge=saturate((data.z-.53)*2.6)*style.w;
  s.sky=data.w;
  s.rough=f.r;
  s.metal=f.g;
  s.coat=f.b;
  s.pearl=f.a;
  s.aniso=style.y;
  s.grain=style.z;
  UNITY_BRANCH if(_SurfaceOptions.y>.5){
   float3 orm=UNITY_SAMPLE_TEX2D_SAMPLER(_SurfaceORM,_MetalMap,uv).rgb;
   s.ao*=orm.x;s.rough=orm.y;s.metal=orm.z;
  }
  s.rough=clamp(s.rough-.15*s.edge,.095,.96);
 }
 return s;
}
float3 CBIDColor(float id){
 return .54+.40*cos(id*2.39996+float3(0,2.094,4.188));
}
// Elliptic GGX with Smith masking. Widths vary inversely to preserve area.
float3 CBSurfaceSpec(float3 n,float3 t,float3 b,float3 v,float3 l,CBRegion s,float3 f0,float shadow){
 float3 h=CBUnit(v+l);
 float nl=saturate(dot(n,l)),nv=max(.03,saturate(dot(n,v)));
 float nh=saturate(dot(n,h));
 float stretch=exp2(s.aniso*1.55);
 float2 a=max(.072,s.rough*s.rough)*float2(stretch,1/stretch);
 float2 hp=float2(dot(t,h),dot(b,h))/a;
 float2 vp=float2(dot(t,v),dot(b,v))*a;
 float2 lp=float2(dot(t,l),dot(b,l))*a;
 float d=dot(hp,hp)+nh*nh;
 float D=1/max(.0001,UNITY_PI*a.x*a.y*d*d);
 float G=.5/max(.001,nl*sqrt(dot(vp,vp)+nv*nv)+nv*sqrt(dot(lp,lp)+nl*nl));
 float3 F=f0+(1-f0)*CBPower5(1-saturate(dot(v,h)));
 float3 direct=F*D*G*nl*(1-shadow);
 float3 r=reflect(-v,n);
 float3 env=CBEnvironment(r,s.rough,l);
 // A second broad reflection gives curved, dark fabrics a readable contour.
 float sky=smoothstep(-.34,.58,r.y);
 float panel=dot(r,CBUnit(float3(-.48,.18,.86)));
 float width=.14+.64*s.rough;
 float window=smoothstep(1-width,1,panel);
 env+=float3(.59,.76,.97)*(.1+.29*sky+1.17*window)*(.46+.54*s.sky);
 float3 indirect=env*lerp(f0,max(f0,1-s.rough),CBPower5(1-nv))*s.ao;
 return direct*max(float3(.74,.79,.87),_LightColor0.rgb)+indirect/(1+dot(a,a)*.5);
}
float3 CBHybrid(float3 paint,VOut i,inout half3 normal,float3 v,float shadow,CBRegion s){
 UNITY_BRANCH if(s.mix>0){
  float3 n=normal;
  float3 tangent=i.t-n*dot(i.t,n);
  if(dot(tangent,tangent)<1e-6)tangent=cross(n,abs(n.y)<.9?float3(0,1,0):float3(1,0,0));
  float3 t=CBUnit(tangent);
  float3 b=cross(n,t)*(dot(cross(n,t),i.b)<0?-1:1);
  float2 detailUV=i.uv.xy*_SurfaceOptions.w;
  float2 phase=detailUV*43.9823;
  float2 relief=sin(phase+1.3*sin(phase.yx))*(1-smoothstep(.48,2.95,fwidth(phase)));
  float2 slope=relief*(.16*s.grain);
  UNITY_BRANCH if(_SurfaceOptions.z>0)
   slope+=(UNITY_SAMPLE_TEX2D_SAMPLER(_SurfaceDetail,_MetalMap,detailUV).rg*2-1)*_SurfaceOptions.z;
  n=CBUnit(n+t*slope.x+b*slope.y);
  normal=CBUnit(lerp(normal,n,s.mix));
  float3 key=CBKey();
  float3 base=GammaToLinearSpace(saturate(paint));
  float3 tint=GammaToLinearSpace(saturate(toPaint(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb)));
  float3 f0=lerp(.038,lerp(base,tint,.68),s.metal);
  float angle=1-saturate(dot(n,v));
  float3 spectral=.52+.48*cos(6.2831853*(angle*1.52+float3(.08,.41,.74)));
  f0=lerp(f0,.042+.34*spectral,s.pearl);
  float3 spec=CBSurfaceSpec(n,t,b,v,key,s,f0,shadow);
  float3 body=base*(1-.64*s.metal)*s.ao*(1+.045*relief.x*s.grain);
  body+=spec*(1+.56*s.edge);
  UNITY_BRANCH if(s.coat>.01){
   float grazing;
   float3 coat=CBLobe(n,v,key,.18,.04,shadow,grazing);
   body=body*(1-s.coat*(.04+.96*grazing))+coat*s.coat*s.ao;
  }
  if(s.id==14)body+=tint*.65;
  // Soft shoulder on reflections before returning to the character paint LUT.
  body=max(body,0);
  body/=1+max(0,body-.55);
  paint=lerp(paint,LinearToGammaSpace(body),s.mix);
 }
 return paint;
}
// Long rivulets. The phase controls how far each front has travelled;
// the damp wake narrows and fades before the next cycle.
float CBChannel(inout CBWaterShape d,float x,float width,float gate,float3 side,float px){
 float u=clamp(x/max(.00001,width),-1,1);
 float mask=(1-smoothstep(max(0,width-.58*px),width+.58*px,abs(x)))*gate;
 CBAccumulate(d,side*u*.54,mask*.87,.72,width*.37,abs(u));
 d.trail=max(d.trail,mask);
 return mask;
}
float CBRivulet(inout CBWaterShape d,float3 p,float3 down,float3 face,float px,float time,float amount,float size){
 float3 local=p/.143+float3(.17,.73,.49);
 float4 seed=CBRand(floor(local)+71);
 float3 q=frac(local)-.5;
 float3 delta=(q-(seed.xyz-.5)*.44)*.179;
 float3 side=CBUnit(cross(face,down));
 float y=dot(delta,down),x=dot(delta,side);
 float border=max(max(abs(q.x),abs(q.y)),abs(q.z));
 float gate=(1-smoothstep(.405,.498,border))*(1-smoothstep(.032,.078,abs(dot(delta,face))));
 gate*=smoothstep(seed.w*.81,seed.w*.81+.19,saturate(amount));
 float phase=frac(time*(.052+.048*seed.y)+seed.x);
 float head=.134*(smoothstep(.04,.78,phase)-.5);
 float age=head-y;
 float wet=gate*smoothstep(0,.12,phase)*(1-smoothstep(.74,1,phase));
 float width=size*(.00115+.00125*seed.x);
 float twist=.0025*sin(99*y+seed.z*41)+.0012*sin(242*y+seed.y*35)+.00038*sin(637*y);
 x+=twist;
 width*=.95+.19*sin(y*209)+.12*sin(y*427);
 float tail=wet*smoothstep(-.002,.001,age)*(1-smoothstep(.055,.132,age));
 float w=width*lerp(1,.36,saturate(age*8));
 float core=CBChannel(d,x,w,tail,side,px);
 float branch=smoothstep(.005,.024,age)*(1-smoothstep(.024,.057,age))*smoothstep(.32,.84,seed.z);
 CBChannel(d,x-(age-.005)*(.21+.05*sin(188*y)),w*.54,tail*branch,side,px);
 float2 cap=float2(x,age*.65)/max(.0001,width*1.62);
 float r=length(cap),aa=clamp(px/max(.0001,width*3),.02,.8);
 CBAccumulate(d,(side*cap.x-down*cap.y*.65),wet*(1-smoothstep(1-aa,1+aa,r)),1.12,width*1.4,smoothstep(.63,1,r));
 return max(core,tail*(1-smoothstep(w,4*w,abs(x))));
}
