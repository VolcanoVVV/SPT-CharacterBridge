// Endfield 2.5. Inputs in display space. The Bridge owns final exposure and visibility.
#ifndef CB_EF25_INCLUDED
#define CB_EF25_INCLUDED
#ifdef CB_STUDIO_SCENE
 #include "Assets/CBStyles/LightRig.cginc"
 #include "Assets/CBStyles/SceneResponse.cginc"
#endif
float4 _EF25ChartST;
#ifdef CB_EF41
#ifdef CB_EF42
float4 _EF42Mix;
#endif
float4 _EF41Mix,_EF41Source;
#endif
#ifdef CB_EF31
float4 _EF31Detail;
float _EF31NoseHeight,_EF31Fibre;
#endif
float4 _EF25Layout; // region, finish, chart mode (1 UV, 2 frontal), cast atlas
float4 _EF25Tune;   // overall, skin, fibre, surface
float4 _EF25Look;   // eyes, colour, transmission, contact
float4 _EF25Anchor; // centre of eyes / half distance
UNITY_DECLARE_TEX2D(_EF25Chart);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF25Cast);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF25Color);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF25Silk);
float3 E25U(float3 v){return v*rsqrt(max(1e-7,dot(v,v)));}
float E25Y(float3 v){return dot(v,float3(.24,.68,.08));}
float E25Day(){
 #ifdef CB_STUDIO_SCENE
 if(_CBRigAxis.w>.5)return .83;
 if(_CBSceneState.x>.0001)return saturate(_CBSceneState.y);
 #ifndef EF25_PRIVATE
 if(_CBEnvSky.w>0)return saturate(_CBEnvSun.w*.81+.45*E25Y(_CBEnvSky.rgb));
 #endif
 #endif
 return .78;
}
float3 E25Incident(float3 original,float3 wp,out float beam){
 beam=0;
 #ifdef CB_STUDIO_SCENE
 if(_CBRigAxis.w>.5)return E25U(_CBRigAxis.xyz);
 if(_CBSceneState.x>0){
  float3 key=E25U(_CBSceneAxis.xyz);
  float strength=.085+.55*_CBSceneSun.w;
  float3 primary=key;
  // Same shortlist and cones as the scene response. Change orientation only.
  UNITY_BRANCH if(_CBSceneState.z>.5){
   [unroll]for(int j=0;j<4;j++){
    if(j>=_CBSceneState.z)break;
    float3 v=_CBLampPos[j].xyz-wp;
    float d2=dot(v,v);
    float3 dir=E25U(v);
    float f=saturate(1-d2*_CBLampPos[j].w);
    float4 axis=_CBLampAxis[j];
    float cone=axis.w<0?1:smoothstep(axis.w,lerp(axis.w,1,.60),-dot(dir,axis.xyz));
    float w=cone*f*f*_CBLampRGB[j].w*E25Y(_CBLampRGB[j].rgb)/(1+6*d2*_CBLampPos[j].w);
    beam=max(beam,w);
    if(w>strength){primary=dir;strength=w;}
   }
  }
  key=E25U(lerp(key,primary,smoothstep(.09,.76,strength)*smoothstep(-.98,-.65,dot(key,primary))));
  if(dot(key,key)>.1)return key;
 }
 #endif
 return original;
}
float3 E25Light(float3 original,float3 wp){
 float beam;
 return E25Incident(original,wp,beam);
}
float3 E25Tone(float3 rgb){
 float m=saturate(_EF25Tune.x*_EF25Look.y);
 if(m<.001||_EF25Layout.x<.5||_EF25Layout.x==5||_EF25Layout.x==9)return rgb;
 float3 v=saturate(rgb)*15;
 float z=floor(v.b);
 float2 uv=(float2(v.r+z*16,v.g)+.5)/float2(256,16);
 float3 a=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Color,_EF25Chart,uv,0).rgb;
 float3 b=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Color,_EF25Chart,uv+float2(min(1,15-z)/16,0),0).rgb;
 float day=E25Day();
 float3 g=lerp(a,b,frac(v.b))-saturate(rgb);
 float y=saturate(E25Y(rgb));
 float3 ambient=lerp(float3(-.033,-.012,.035),float3(.012,.005,-.008),day);
 float3 c=rgb+(g+ambient*4*y*(1-y))*m;
 float3 hot=max(0,c-.82);
 return max(0,c-m*hot*hot/(.14+hot));
}
// Convert a small corneal offset into atlas coordinates using the local UV Jacobian.
#ifndef EF25_PRIVATE
float3 E25Refract(float3 c,VOut i,float3 v,float3 right,float3 up){
 if(_EF25Anchor.w<.0001||_EF25Layout.x!=4||_EF25Tune.x<=0)return c;
 float2 p=(i.rest.xy-_EF25Anchor.xy)/_EF25Anchor.w;
 p.x-=sign(p.x);
 float edge=1-smoothstep(.08,.31,length(p));
 float2 delta=float2(dot(v,right),dot(v,up))*.019*edge;
 float2 a=ddx(p),b=ddy(p);
 float det=a.x*b.y-a.y*b.x;
 float2 weights=float2(delta.x*b.y-delta.y*b.x,delta.y*a.x-delta.x*a.y)*sign(det)/max(1e-7,abs(det));
 float2 uv=i.uv.xy;
 float2 shift=clamp(ddx(uv)*weights.x+ddy(uv)*weights.y,-.009,.009);
 float3 offset=toPaint(tex2D(_MainTex,uv+shift).rgb*_Color.rgb);
 float3 origin=toPaint(tex2D(_MainTex,uv).rgb*_Color.rgb);
 return c+clamp(offset-origin,-.18,.18)*edge*_EF25Look.x*_EF25Tune.x;
}
#endif
float3 E25Eye(float3 paint,float3 rest,float3 view,float3 n,float3 key,float3 right,float3 up){
 if(_EF25Anchor.w<.0001||_EF25Layout.x!=4||_EF25Tune.x<=0)return paint;
 float3 p=(rest-_EF25Anchor.xyz)/_EF25Anchor.w;
 float2 q=float2(abs(p.x)-1,p.y)*float2(2.86,2.9);
 q.x*=sign(p.x);
 float valid=1-smoothstep(.77,1.34,length(q));
 float3 front=E25U(cross(right,up));
 float2 look=clamp(float2(dot(view,right),dot(view,up)),-.72,.72);
 float2 uv=q+.11*look;
 float3 ball=E25U(front+right*uv.x*.54+up*uv.y*.54);
 float3 h=E25U(key+view);
 float glint=pow(saturate(dot(ball,h)),132);
 float2 reflected=uv-float2(dot(h,right),dot(h,up))*.95;
 float sparkle=exp2(-42*dot(reflected,reflected));
 float lid=smoothstep(.0,.72,q.y);
 #ifdef CB_EF42
 // A broad curved upper-lid response; preserve the authored catch light.
 float arc=q.y+.26*q.x*q.x;
 lid=lerp(lid,smoothstep(-.20,.86,arc)*.71*(1-smoothstep(.73,.96,E25Y(paint))),_EF42Mix.z);
 #endif
 float vivid=saturate(4*(max(paint.r,max(paint.g,paint.b))-min(paint.r,min(paint.g,paint.b))));
 float3 c=paint*(1-lid*.145)+float3(.067,.102,.145)*vivid*(1-smoothstep(-.62,.13,q.y));
 c+=(.14*glint+.08*sparkle)*(.42+.58*E25Day())*(1-saturate(paint));
 return lerp(paint,c,valid*saturate(_EF25Look.x*_EF25Tune.x));
}
float3 E25Water(float3 paint,float3 n,float3 v,float3 l,float wet){
 float k=_EF25Layout.x;
 if(k==0||k==4||k==5||k==9||_EF25Layout.y==9||wet<=0)return paint;
 float m=saturate(wet*_EF25Tune.x);
 float f=_EF25Layout.y;
 float coat=k==3?.8:k==8?.47:k<=2?.36:f==7?.35:f==1?.52:1;
 float3 h=E25U(l+v);
 float glint=pow(saturate(dot(n,h)),48)*.082;
 float edge=pow(1-saturate(abs(dot(n,v))),3)*.042;
 return paint*(1-.04*m*coat)+m*coat*(glint+edge)*(.37+.63*E25Day())*float3(.86,.93,1);
}
float3 E25Surface(float3 c,float3 albedo,float3 n,float3 l,float3 v,float3 bitan,float3 tangent,float3 rest,
 float2 uv,float2 side,float3 surface,float2 detail,float wet){
 float k=_EF25Layout.x;
 if(k<.5||k==4||k==5||k==9||_EF25Tune.x<=0)return c;
 float3 h=E25U(v+l);
 float day=E25Day();
 float nl=dot(n,l),nv=saturate(abs(dot(n,v))),nh=saturate(dot(n,h)),edge=1-nv;
 float wrap=saturate(.54+.46*nl);
 float power=.42+.58*day;
 float4 data=float4(.5,1,.66,.92);
 float3 p=(rest-_EF25Anchor.xyz)/max(_EF25Anchor.w,.0001);
 float2 coord=_EF25Layout.z>1.5?saturate(p.xy/6+.5):uv*_EF25ChartST.xy+_EF25ChartST.zw;
 UNITY_BRANCH if(_EF25Layout.z>.5)data=UNITY_SAMPLE_TEX2D(_EF25Chart,coord);
 float3 outC=c;
 UNITY_BRANCH if(k==1||k==2){
  float skin=smoothstep(.19,.61,albedo.r);
  float face=k==1?1:0;
  float thin=face>.5?smoothstep(1.55,2.47,abs(p.x))*(1-smoothstep(.22,1.1,abs(p.y))):saturate((_EF25Layout.z>.5?data.a:0)*.83+edge*.37);
  float profile=smoothstep(-.76,.5,nl);
  float back=saturate(-dot(v,l))*thin;
  float3 scatter=float3(.083,.028,.018)*(profile*(1-wrap)+back*.78)*power*_EF25Look.z;
  float3 color=c*lerp(float3(.937,.911,.924),float3(1.022,1.016,1.005),wrap)+scatter;
  color+=float3(1,.91,.88)*(.026*pow(nh,19)+.019*edge*edge)*power;
  if(face>.5&&_EF25Anchor.w>.0001){
   float sideAmt=smoothstep(.01,.8,abs(side.x));
   float front=smoothstep(-.22,.55,side.y);
   float nose=_EF25Layout.z>.5?data.b:0,cheek=_EF25Layout.z>.5?data.a:0;
   #ifdef CB_EF31
   // 3.1 assigns local detail to one stage. This is also the fallback for
   // authored UV charts, whose blue channel may have unrelated content.
   if(_EF25Layout.z>1.5)nose*=1-_EF31Detail.x;
   #endif
   float bridge=saturate(.5+.5*p.x*side.x*6);
   color+=float3(.068,.056,.047)*nose*bridge*front;
   color*=1-float3(.052,.096,.102)*nose*(1-bridge)*(.32+.68*sideAmt);
   color+=float3(.035,.026,.022)*cheek*saturate(.55+.48*sign(p.x)*side.x)*front;
   float jaw=(1-smoothstep(-2.32,-1.20,p.y))*smoothstep(.4,1.56,p.z);
   color*=1-float3(.025,.045,.052)*jaw;
   if(_EF25Layout.w>.5){
    float4 cast=UNITY_SAMPLE_TEX2D_SAMPLER(_EF25Cast,_EF25Chart,coord);
    float cover=lerp(cast.b,lerp(cast.r,cast.g,step(0,side.x)),sideAmt);
    float occ=(.083*cast.a+.134*cover*front)*smoothstep(-.13,.49,p.y);
    #ifdef CB_EF41
    // Projected atlas stores left, right, forward and near-contact visibility.
    // Sample above the receiver to carry the footprint below the actual tips.
    UNITY_BRANCH if(_EF41Mix.w>0&&_EF25Layout.z>1.5){
     float facing=smoothstep(-.48,.45,side.y);
     float2 shift=float2(.055*side.x,.116+.033*(1-front))/6;
     float4 cast2=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Cast,_EF25Chart,saturate(coord+shift),0);
     float dir=lerp(cast2.r,cast2.g,smoothstep(-.43,.43,side.x));
     float hit=lerp(cast2.b,dir,sideAmt);
     float influence=smoothstep(-.43,.12,p.y)*(1-smoothstep(1.48,2.13,abs(p.x)));
     float penumbra=lerp(cast.a,cast2.a,.64)*.096+(.138*hit+.046*cover)*facing;
     float shadow=penumbra*influence*(.58+.42*day);
     #ifdef CB_EF42
     // The central lobe preserves the gaps between locks. Mix the side atlas
     // only at grazing incidence so a lock cannot cast two strong shadows.
     float2 tipOffset=float2(.084*side.x,.149+.044*(1-front))/6.;
     float4 tight=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Cast,_EF25Chart,saturate(coord+tipOffset),0);
     float sideMask=lerp(tight.r,tight.g,smoothstep(-.48,.48,side.x));
     float drop=lerp(tight.b,sideMask,.57*sideAmt);
     float edgeShadow=smoothstep(.18,.72,drop);
     float contact=.076*edgeShadow+.022*hit+.032*tight.a;
     float shadow42=contact*influence*(.62+.38*facing)*(.61+.39*day);
     shadow=lerp(shadow,shadow42,_EF42Mix.z);
     #endif
     occ=lerp(occ,shadow,_EF41Mix.w);
    }
    #endif
    color*=1-float3(.71,1,1.08)*occ*_EF25Look.w;
   }
  }
  color*=1-.038*smoothstep(.77,1,E25Y(color));
  outC=lerp(c,color,skin*_EF25Tune.y);
 }else if(k==3||k==8){
  float fur=k==8?1:0;
  float2 flow=_EF25Layout.z>.5?data.rg*2-1:float2(0,1);
  float3 t=dot(flow,flow)<.08?bitan:flow.x*tangent+flow.y*bitan;
  float root=_EF25Layout.z>.5?data.b:.5;
  float ao=_EF25Layout.z>.5?data.a:1;
  float fibre=dot(E25U(t+n*.07*detail.y),h);
  float width=min(.18,.62*fwidth(fibre));
  float gate=smoothstep(-.25,.78,nl)*smoothstep(.04,.5,nv);
  float3 ribbon=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF25Silk,_EF25Chart,
    float2((.5+255*saturate(.5+.5*fibre))/256,(.5+31*root)/32),0).rgb;
  float3 spec=ribbon.r*float3(.113,.094,.079)*(.057/(.057+width))+
    ribbon.g*float3(.041,.057,.09)+ribbon.b*float3(.024,.032,.038);
  float shade=(.082+.068*fur)*root*(1-.48*wrap)+.21*(1-ao);
  float3 hair=c*(1-shade*float3(.85,.97,1.03))+spec*gate*(1-.68*fur)*power;
  hair+=float3(.032,.043,.061)*edge*edge*(.45+fur)*power*(1-root);
  hair*=1+fur*.087*(2*wrap-1);
  hair*=1-.034*smoothstep(.66,1,E25Y(hair));
  outC=lerp(c,hair,_EF25Tune.z);
 }else{
  // finish: 0 atlas, 1 textile, 2 leather, 3 metal, 4 polymer, 5 hosiery,
  // 6 satin, 7 rubber, 8 fur, 9 transparent (bypass), 10 emissive.
  float f=_EF25Layout.y;
  if(f==9)return c;
  float metal=f==3?1:f==0?saturate(surface.x):0;
  float rough=f==2?.41:f==3?.29:f==4?.37:f==5?.53:f==6?.34:f==7?.82:f==1?.76:surface.y;
  float ao=saturate(surface.z*lerp(1,data.g,.46));
  float r=clamp(rough+.08*(.6-data.b)-.19*wet,.2,.93);
  float a2=r*r*r*r;
  float d=nh*nh*(a2-1)+1;
  float dist=a2/max(.0003,3.14159*d*d);
  float fres=pow(1-saturate(dot(v,h)),5);
  float3 F=lerp(.043.xxx,albedo,metal);
  F+=(1-F)*fres;
  float geom=(r+1)*(r+1)*.125;
  float vis=.25/max(.06,lerp(nv,1,geom)*lerp(saturate(nl),1,geom));
  float3 ggx=F*dist*vis*saturate(nl);ggx=ggx/(1+ggx*3);
  float T=dot(E25U(bitan),h);
  float silk=exp2(-31*T*T)*wrap;
  float sheen=f==6?.16*silk:f==5?.076*silk+.041*edge:f==7?.013*edge:f==2?.073*pow(nh,12):.039*edge*edge;
  float3 bounce=lerp(float3(.063,.078,.109),float3(.12,.125,.138),day)*metal*(.3+.7*edge);
  float3 mat=c*(.925+.085*wrap)*lerp(.84,1,ao)+power*(ggx*.72+bounce+sheen*(1-metal));
  mat*=1-.06*wet*(1-metal);
  if(f==5)mat=lerp(mat,albedo*float3(1.05,.96,.94),.12*nv);
  if(f==10)mat=max(c,mat);
  outC=lerp(c,mat,_EF25Tune.w);
 }
 return max(0,lerp(c,outC,saturate(_EF25Tune.x)));
}
#endif
