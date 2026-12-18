// EF 3.0. Local, display-referred material terms. Bridge input is per draw.
// The anisotropic lobe adapts LightningHair from Endfield_Character_Rendering.
// MIT License
//
// Copyright (c) 2025 TheOnlyProblem
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.
#ifndef CB_EF30_INCLUDED
#define CB_EF30_INCLUDED
float4 _EF30Light, _EF30Material;
float4 _CB30ProbeX,_CB30ProbeY,_CB30ProbeZ;
float4 _CB30Flex[4];
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF30Diffusion);
float E30Hermite(float d,float w){return smoothstep(-w,w,d);}
float E30FaceField(float2 pair,float2 light,float feather){
 float travel=atan2(abs(light.x),light.y+.0001)*.31830989;
 float threshold=lerp(pair.g,pair.r,smoothstep(-.09,.09,light.x));
 return E30Hermite(travel-threshold,feather+min(.065,fwidth(threshold)*.5));
}
// The face chart uses a stable eye-centred projection. Sample the authored
// SDF separately from the nose/cheek masks, preserve asymmetry at yaw.
float3 E30Face(EF12Input a,float3 c){
 if(_EF25Anchor.w<.001||_EF25Layout.z<1.5)return c;
 float3 p=(a.bindPos-_EF25Anchor.xyz)/_EF25Anchor.w;
 float4 field=UNITY_SAMPLE_TEX2D(_EF25Chart,saturate(.5+p.xy/6));
 float valid=smoothstep(.68,.97,field.r+field.g)*(1-smoothstep(2.4,2.95,max(abs(p.x),abs(p.y))));
 float front=smoothstep(-.25,.55,a.headLight.y);
 float right=a.headLight.x;
 float nose=field.b;
 #ifdef CB_EF31
 float dy=p.y-_EF31NoseHeight;
 float px=p.x+right*.026;
 float width=.126-.044*smoothstep(.00,.29,dy);
 float2 bridgePos=float2(px/width,(dy-.051)/.193);
 float gate=(1-smoothstep(.13,.205,abs(p.x)))*(1-smoothstep(.19,.31,abs(dy-.05)));
 float tip=(1-smoothstep(.44,1.27,length(bridgePos)))*gate;
 float strength=lerp(.38,.92,smoothstep(.085,.93,abs(right)));
 nose=lerp(nose,tip*strength*lerp(.88,1,field.b),_EF31Detail.x);
 #endif
 float cheek=field.a;
 float local=E30FaceField(field.rg,a.headLight,.071);
 #ifdef CB_EF31
 // Smooth the central plane where geometric SDF thresholds describe
 // separate eyelids, the nose ridge or a cheek highlight.
 float mid=(1-smoothstep(.75,1.55,abs(p.x)))*(1-smoothstep(.7,1.46,abs(p.y+.47)));
 local=lerp(local,EF31Field(local,a.bindPos,a.headLight,0,.26),mid);
 #endif
 float shape=lerp(.42,1,saturate(abs(right)));
 float side=saturate(.5+.51*sign(p.x)*right);
 float3 result=c*(1-float3(.056,.084,.094)*valid*local*shape);
 float plane=saturate(.40+3.6*right*p.x);
 result*=1-nose*(1-plane)*float3(.056,.121,.137);
 result+=nose*plane*front*float3(.041,.035,.025);
 result+=cheek*float3(.022,.004,-.002)*lerp(.44,1,side);
 // Keep the lip response on warm, pigmented paint below the eyes.
 float mouth=(1-smoothstep(.25,.70,abs(p.x)))*smoothstep(.73,1.22,-p.y)*(1-smoothstep(1.65,2.19,-p.y));
 float dye=smoothstep(.126,.29,a.base.r-a.base.g);
 float glint=pow(saturate(dot(a.n,E25U(a.light+a.view))),15);
 result+=mouth*dye*(float3(.025,-.016,-.009)+float3(.048,.029,.028)*glint);
 float jaw=smoothstep(1.45,2.42,-p.y);
 result*=1-jaw*float3(.039,.065,.074)*(1-.38*front);
 return max(0,lerp(c,result,_EF30Light.y*_EF25Tune.x*_EF25Tune.y));
}
float3 E30Eye(float3 c,float3 rest,float3 v,float3 key,float3 r,float3 u){
 if(_EF25Anchor.w<.001)return c;
 float2 p=(rest.xy-_EF25Anchor.xy)/_EF25Anchor.w;
 float2 q=float2(p.x-sign(p.x),p.y)*2.86;
 float radius=dot(q,q);
 float mask=1-smoothstep(.69,1.37,radius);
 float3 h=E25U(v+key);
 float2 offset=float2(dot(h,r),dot(h,u));
 float2 d=q-clamp(offset,-.70,.70)*.67;
 float aa=min(.13,length(fwidth(q)));
 float core=1-smoothstep(.036,.084+aa,length(d));
 float halo=exp2(-11*dot(d,d));
 float upper=smoothstep(-.34,.62,q.y);
 float3 glass=c*(1-.14*upper-.062*smoothstep(.29,1,radius));
 float3 reflected=float3(.79,.93,1)*(.30*core+.099*halo);
 glass+=reflected*(.34+.66*E25Day())*saturate(1.18-c);
 float3 hot=max(0,glass-.79);
 glass=min(.79,glass)+hot/(1+hot*2.4);
 return lerp(c,glass,saturate(_EF30Light.y*mask*_EF25Look.x*_EF25Tune.x));
}
float3 E30Diffuse(EF12Input a,float3 c,float3 wp){
 float skin=smoothstep(.012,.074,a.base.r-a.base.b)*smoothstep(.15,.54,a.base.r);
 float delta=length(fwidth(wp));
 float curvature=saturate(.027*length(fwidth(a.n))/max(.00012,delta));
 float thin=(1-smoothstep(.004,.056,a.contact.y))*step(.0001,a.contact.y);
 float t=saturate(.23+.56*curvature+.26*thin);
 float nl=clamp(dot(a.n,a.light),-1,1);
 float2 uv=(float2((.5+.5*nl)*127,t*31)+.5)/float2(128,32);
 float3 scatter=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF30Diffusion,_EF25Chart,uv,0).rgb-.50196078;
 float3 outC=c+a.base*scatter*float3(.36,.28,.24)*(.44+.56*E25Day());
 float heat=saturate(-1-a.contact.w);
 #ifdef CB_PAINT_CAPTURE
 UNITY_BRANCH if(_EF25Layout.x==2&&heat>.001){
  float flex=0;
  [unroll]for(int j=0;j<4;j++){
   float3 off=wp-_CB30Flex[j].xyz;
   flex=max(flex,_CB30Flex[j].w*(1-smoothstep(.004,.026,dot(off,off))));
  }
  outC*=1+heat*flex*float3(.005,-.030,-.036);
 }
 #endif
 return max(0,lerp(c,outC,_EF30Light.w*skin*E28Weight()));
}
float3 E30Bounce(float3 c,float3 n,float3 albedo,float ao){
 #ifdef CB_STUDIO_SCENE
 float mix=saturate(_CBSceneState.x)*(1-saturate(_CBSceneState.w))*(1-saturate(_CBRigAxis.w));
 if(mix>.001&&_EF25Layout.x>0&&_EF25Layout.x!=9){
  float3 directional=_CB30ProbeX.rgb*n.x+_CB30ProbeY.rgb*n.y+_CB30ProbeZ.rgb*n.z;
  float3 hemi=max(0,lerp(_CBSceneFloor.rgb,_CBSceneSky.rgb,saturate(.46+.45*n.y)));
  float3 radiance=max(0,hemi+.57*directional);
  float energy=E25Y(radiance);
  float dark=1-smoothstep(.08,.68,energy);
  float3 chroma=clamp((radiance-energy)/(.16+energy),-.65,.65);
  float present=smoothstep(.009,.102,energy);
  float3 softReturn=albedo*.081*sqrt(radiance)*dark;
  float3 light=c*(.132*chroma+.135*directional+.18*dark*present)+softReturn;
  c+=light*mix*_EF30Light.x*lerp(.39,1,saturate(ao))*_EF25Tune.x;
 }
 #endif
 return max(c,0);
}
// Continuous value noise in bind-space, band limited by the pixel footprint.
// This keeps fleece independent of UV packing and avoids periodic striping.
float E30Grain(float2 p){
 float2 b=floor(p),f=frac(p);f=f*f*(3-2*f);
 float4 x=b.x+float4(0,1,0,1),y=b.y+float4(0,0,1,1);
 float4 r=frac(x*.1031+y*.1117);
 r*=r+33.33;r=frac((r+x*.1073)*(y*.0749+r));
 return lerp(lerp(r.x,r.y,f.x),lerp(r.z,r.w,f.x),f.y)-.5;
}
float3 E30Fibre(EF12Input a,float3 c,float3 t,float3 h,float valley,float power,float fur,float specGain){
 float view=saturate(abs(dot(a.n,a.view)));
 float occ=saturate(valley*.7+a.contact.z*.53);
 float angle=dot(t,h);
 float width=min(.44,fwidth(angle));
 float2 shift=angle+float2(-.076,.22)+.073*a.normalRG.x;
 // Adapted longitudinal half-vector response with two shifted lobes
 // and derivative broadening. Use local chart / flow semantics, not URP masks.
 float2 sine=sqrt(saturate(1-shift*shift));
 float2 bands=pow(sine,float2(105,24)/(1+width*12));
 float gate=smoothstep(.05,.67,view)*smoothstep(-.4,.67,dot(a.light,a.n))*(1-.8*occ);
 float tip=smoothstep(.57,1,a.contact.w);
 float fibre=a.uv.x*292+a.normalRG.x*2;
 float fade=1-smoothstep(.18,.78,fwidth(fibre));
 float split=.5+.5*sin(fibre*6.283185);
 float breakup=lerp(.75,.46+.54*split,fade);
 // Compute derivatives before control flow and assign a single defined
 // return value. Tail and head vertices may share the same draw.
 #ifdef CB_EF31
 float2 furUV=float2(215,64)*a.uv;
 float grainFade=1-smoothstep(.53,1.5,fwidth(furUV.x));
 float2 strandUV=float2(185*a.uv.x+1.8*a.normalRG.x,12*a.uv.y);
 float span=max(fwidth(strandUV.x),fwidth(strandUV.y));
 #endif
 float3 result=c;
 if(fur>.5){
  float grazing=pow(1-view,2.4);
  float back=saturate(dot(-a.light,a.view));
  float2 lock=(a.bindPos.xy+float2(.67,-.34)*a.bindPos.z)*float2(560,275);
  float footprint=max(fwidth(lock.x),fwidth(lock.y));
  float nap=E30Grain(lock)*(1-smoothstep(.45,1.37,footprint));
  float clump=E30Grain(lock*.37+5.1)*(1-smoothstep(1.2,3.2,footprint));
  float3 coat=c*(1-.128*occ-.042*(1-tip)+.047*nap+.028*clump);
  coat+=power*(.19*grazing+.087*back*tip+.061*bands.y)*(.96-.72*occ)*float3(.89,.94,1);
  result=lerp(c,coat,_EF30Material.z);
 }else{
 float3 glints=bands.x*float3(.101,.092,.084)+bands.y*float3(.036,.042,.057);
 float3 hair=c*(1-.087*occ);
 #ifdef CB_EF31
 if(_EF31Fibre>.5&&a.contact.y<-.5){
  float grain=E30Grain(furUV)*grainFade;
  float soft=pow(1-view,2.4);
  hair=lerp(hair,hair*(1+.086*grain)+(.062*soft+.021*bands.y)*power*(1-.7*occ),saturate(_EF31Detail.w*_EF30Material.z));
  glints*=1-.61*_EF31Detail.w;
 }
 #endif
 #ifdef CB_EF31
 float variation=E30Grain(strandUV)*(1-smoothstep(.21,1.22,span));
 float fine=smoothstep(.68,.998,a.contact.w)*_EF31Detail.y;
 float backLight=saturate(dot(-a.light,a.view));
 float3 through=lerp(float3(1,.83,.72),float3(.88,.91,1),smoothstep(.34,.74,E25Y(a.base)));
 hair+=fine*(1-.78*occ)*power*through*(.012+.034*backLight+.028*variation)*_EF25Look.z;
 glints*=1-fine*(.26-.35*variation);
 #endif
 hair+=glints*gate*breakup*power*_EFHair.z*specGain;
 hair+=power*tip*(1-occ)*float3(.031,.023,.019)*(.5+.5*breakup);
 result=lerp(c,hair,_EF30Light.z);
 }
 return max(0,result);
}
float3 E30BRDF(EF12Input a,float3 c,float3 env,float r,float metal,float f,float vis,float power,float specGain){
 float3 h=E25U(a.light+a.view);
 float nv=saturate(abs(dot(a.n,a.view))),nl=saturate(dot(a.n,a.light));
 float nh=saturate(dot(a.n,h)),vh=saturate(dot(a.view,h));
 float fres=.04+.96*pow(1-vh,5);
 float smooth=1-smoothstep(.26,.68,r);
 float coat=f==2?.42:f==4?.57:f==7?.065:f==6?.18:f==0?.36*smooth:0;
 float cloth=f==1?1:f==6?.62:f==0?smoothstep(.47,.83,r):0;
 float fibre=dot(E25U(a.strand),h);
 float grazing=pow(1-nv,3);
 float3 direct=pow(nh,86)*nl*float3(.61,.64,.68);
 float3 layer=c*(1-fres*coat);
 float3 multi=metal*env*(.055+.142*r)*(.49+.51*a.base);
 float3 clear=coat*(direct+env*(.09+.21*grazing));
 float3 sheen=cloth*(.043*grazing+.024*exp2(-22*fibre*fibre)*nl)*(.42+.58*a.base);
 layer+=((clear+multi)*specGain+sheen)*vis*power;
 return max(0,lerp(c,layer,_EF30Material.x));
}
float3 E30Tone(float3 c){
 float w=saturate(_EF25Tune.x*_EFGrade.x)*_EF30Material.w;
 float y=E25Y(c);
 float3 hi=max(0,c-.81);
 float3 roll=min(.81,c)+hi/(1+hi*2.2);
 // Preserve the calibrated hue on diffuse skin; compress luminance before chroma.
 float skin=(_EF25Layout.x==1||_EF25Layout.x==2)?1:0;
 float lumaShoulder=max(0,y-.87);
 // Bounded slope keeps the response monotonic even at high StudioGain.
 float3 soft=c/(1+lumaShoulder*min(lumaShoulder,.26));
 float3 curve=lerp(roll,soft,.92*skin)+.022*c*(1-saturate(y))*(1-saturate(y));
 return max(0,lerp(c,curve,w));
}
#endif
