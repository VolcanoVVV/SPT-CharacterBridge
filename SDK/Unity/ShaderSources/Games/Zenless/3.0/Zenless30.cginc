// CharacterBridge Zenless 3.0. Only the versioned PMX pair includes this file.
// The working colour space here is the same display space as PmxFinish.
#ifndef CB_ZENLESS_30
#define CB_ZENLESS_30
SamplerState z30_linear_repeat_sampler;
float4 _Z30Mix, _Z30Look, _Z30Layer;
Texture2D _Z30M, _Z30N, _Z30A, _Z30Face, _Z30Eyes, _Z30Caps, _Z30Lut;

float Z30Luma(float3 c){return dot(c,float3(.24,.66,.10));}
float3 Z30Safe(float3 v){return v*rsqrt(max(dot(v,v),1e-8));}
// Endpoints address texel centres. Clamp B at the last slice.
float3 Z30Display(float3 c){
    float3 q=saturate(c)*15;
    float slice=min(floor(q.z),14.);
    float2 uv=(q.xy+float2(16*slice,0)+.5)/float2(256,16);
    float3 a=_Z30Lut.SampleLevel(sampler_View,uv,0).rgb;
    float3 b=_Z30Lut.SampleLevel(sampler_View,uv+float2(.0625,0),0).rgb;
    return lerp(c,lerp(a,b,q.z-slice),_Z30Mix.w);
}
float3 Z30Key(float3 l,float3 v,float3 n){
    // Keep the side of the scene key, lift the terminator under overhead light.
    float horizon=1-abs(l.y);
    float3 fill=Z30Safe(float3(v.x,.32,v.z));
    float3 key=Z30Safe(l+fill*lerp(.18,.065,horizon));
    return Z30Safe(lerp(l,key,_Z30Mix.x));
}
float3 Z30Eye(VOut i,float3 source,float3 paint,float3 n,float3 l,float3 v){
    float3 c=CBZenEyeColor(source,paint);
    if(_CBZenEye<1.5||_CBZenEye>2.5)return c;
    float lum=saturate(Z30Luma(source));
    float u=_Z30Layer.w>.5?source.r:lum;
    float3 lut=_Z30Eyes.SampleLevel(sampler_View,float2((255*u+.5)/256,.5),0).rgb;
    float3 iris=_Z30Layer.w>.5?lut:c*lut/max(.045,lum);
    float spark=pow(saturate(dot(n,Z30Safe(v+l))),96)*smoothstep(.1,.67,lum);
    // Retain separate, authored catchlights and dark outlines.
    return saturate(lerp(c,iris,_Z30Look.w*smoothstep(.015,.12,lum))+
                    float3(.078,.09,.101)*spark*_Z30Look.z);
}
float3 Z30Face(VOut i,float3 dye,float3 n,float3 l,float3 v){
    float3 old=ZFace(i,dye,l,v,dot(n,l));
    float4 anchor=CBZenFrame();
    if(anchor.w<.0001||dot(_CBFaceAxisX,_CBFaceAxisX)<.01)return old;
    float3 p=(i.rest.xyz-anchor.xyz)/anchor.w;
    float3 light=ZHead(l);
    float2 dir=light.xz*rsqrt(max(.0001,dot(light.xz,light.xz)));
    float2 coord=p.xy/7+.5;
    float4 field=_Z30Face.SampleLevel(sampler_View,saturate(coord),0);
    float2 pair=field.rg;
    if(_Z30Layer.z>.5)pair=_CBZenSDF.Sample(sampler_View,i.uv.xy).rg;
    float edge=lerp(pair.x,pair.y,smoothstep(-.13,.13,dir.x));
    float sun=ZBand(.5+.5*dir.y+.09*light.y-edge,0,.067);
    float side=smoothstep(.03,.32,length(light.xz));
    float weight=side*smoothstep(-.35,.75,p.z);
    float3 tint=lerp(float3(.825,.735,.798),float3(1.085,1.071,1.045),sun);
    float2 nose=(p.xy-_CBZenTip.xy+light.xy*.085)*float2(1.2,.76);
    tint-=float3(.038,.078,.086)*exp2(-dot(nose,nose)*95)*_CBZenTip.w;
    // Project the baked front hair silhouette against the head plane.
    float2 probe=coord+light.xy*lerp(.028,.048,saturate(1-light.z));
    float cast=_Z30Face.SampleLevel(sampler_View,saturate(probe),0).b;
    cast*=smoothstep(-.52,.32,light.z)*smoothstep(-.45,.32,p.y)*_Z30Look.x;
    float3 result=lerp(old,dye*tint,.47*weight);
    return result*(1-float3(.078,.121,.115)*cast);
}
// Seven diffuse plateaus, anti-aliased at the six transitions.
float Z30Steps(float x){
    return .09*ZBand(x,-.67,.10)+.14*ZBand(x,-.38,.08)+.30*ZBand(x,-.09,.06)
          +.26*ZBand(x,.065,.054)+.13*ZBand(x,.32,.08)+.08*ZBand(x,.68,.12);
}
float3 Z30Surface(VOut i,float3 paint,float3 n,float3 v,float3 l,int kind,float3 base,float3 d){
    float2 uv=i.uv.xy;
    float bias=0;
    UNITY_BRANCH if(_Z30Layer.x>0){
        float3 data=_Z30N.SampleGrad(sampler_View,frac(uv),ddx(uv),ddy(uv)).rgb;
        float2 xy=(data.xy*2-1)*_Z30Layer.x;
        n=Z30Safe(n*sqrt(max(.001,1-dot(xy,xy)))+i.t*xy.x+i.b*xy.y);
        bias=(data.b-.5)*.58;
    }
    float3 m=_Z30M.SampleGrad(sampler_View,frac(uv),ddx(uv),ddy(uv)).rgb;
    float region=min(4.,floor(saturate(m.r)*5));
    float3 aux=float3(0,.51,1);
    UNITY_BRANCH if(_Z30Layer.y>.5)aux=_Z30A.SampleGrad(sampler_View,frac(uv),ddx(uv),ddy(uv)).rgb;
    float metal=m.g, gloss=m.b, rough=aux.g;
    float bend=aux.r;
    if(_Z30Layer.y>1.5){
        // Sheer layout. R modulates transmitted shading; PMX owns coverage.
        gloss*=lerp(1,.56,aux.r);
        metal=max(metal,aux.g*.45);
        bend=0;rough=.61;
    }
    float nv=saturate(abs(dot(n,v))), nl=dot(n,l);
    float tone=Z30Steps(nl+bias);
    float3 shadow=region<1?float3(.72,.645,.719):
                  region<2?float3(.675,.692,.793):
                  region<3?float3(.643,.639,.727):
                  region<4?float3(.532,.558,.666):float3(.66,.599,.744);
    float3 band=base*lerp(shadow,float3(1.025,1.014,1.006),tone);
    float3 legacy=CBZenless(i,paint,n,v,l,kind);
    float weight=kind==2?.30:lerp(.43,.21,metal);
    float3 color=lerp(legacy,band,saturate(weight*_Z30Mix.x));
    float3 h=Z30Safe(l+v);
    float nh=saturate(dot(n,h));
    if(kind==4){
        float ear=exp2(-12*nl*nl)*saturate(i.pm.y*96);
        color=lerp(legacy,base*lerp(float3(.89,.754,.785),float3(1.068,1.042,1.035),tone),.38)+
                        ear*float3(.029,.009,.004)+.018*pow(nh,30);
    }else if(kind==2){
        float4 anchor=CBZenFrame();
        float3 head=ZHead(h);
        float3 pn=(i.rest.xyz-anchor.xyz)/max(.04,_CBZenParams.y);
        float arch=pn.y+.23*pn.x*pn.x-.115*head.x*pn.x-.11*head.y;
        arch+=.018*sin(pn.x*21+pn.z*5)+.009*sin(pn.x*47-pn.z*3);
        float ribbon=ZStrip(arch-.55,.032,.042)+.26*ZStrip(arch-.39,.014,.021);
        ribbon*=smoothstep(.02,.68,dot(Z30Safe(pn+float3(0,.08,.18)),head));
        float tuft=saturate(.31+.69*nh+.72*(Z30Luma(d)-.53));
        float3 shine=lerp(float3(.67,.78,1),float3(1,.92,.75),saturate(.5+d.r-d.b));
        float margin=1-.8*smoothstep(.53,1,Z30Luma(color));
        color+=margin*shine*(ribbon*tuft*.14+.031*pow(nh,27))*gloss*_Z30Mix.y*step(.001,anchor.w);
    }else{
        float3 vn=mul((float3x3)UNITY_MATRIX_V,n);
        float2 coord=saturate(.5+.47*vn.xy*(1-.37*bend));
        float2 atlas=float2(coord.x,(region+clamp(coord.y,.012,.988))*.2);
        float3 cap=_Z30Caps.SampleLevel(sampler_View,atlas,0).rgb;
        float peak=pow(nh,lerp(96,10,rough));
        float spec=ZBand(peak,.61,.12)*.17+peak*.064;
        float3 metalTint=lerp(1.,saturate(base*1.55+.15),metal);
        float power=gloss*_CBZenResponse.y*_Z30Mix.z*(.38+.62*tone);
        color+=power*metalTint*(aux.b*cap*(.096+.27*metal)+.78*spec);
    }
    float rim=(kind==4?.23:1)*ZBand(1-nv,.791,.07)*smoothstep(-.5,.83,nl);
    color+=rim*float3(.089,.098,.13)*_Z30Look.y*_CBZenResponse.w;
    float light=smoothstep(.68,1.06,Z30Luma(color));
    color+=.031*light*color*_Z30Look.z;
    // Compress highlights by a common scale to preserve coloured glints.
    float peakValue=max(color.r,max(color.g,color.b));
    float delta=max(0,peakValue-.89);
    return saturate(color*(1-delta*delta/((.11+delta)*max(.001,peakValue))));
}
float3 Z30Paint(VOut i,float3 paint,float3 n,float3 v,float3 key,int kind){
    float3 d=toPaint(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb)*_CBTint.rgb;
    float3 base=lerp(paint,d,.82)*_CBZenResponse.x;
    float3 l=Z30Key(key,v,n);
    float3 result=base;
    if(kind==1)result=Z30Face(i,base,n,l,v);
    else if(kind==3)result=Z30Eye(i,d,paint,n,l,v);
    else result=Z30Surface(i,paint,n,v,l,kind,base,d);
    return result;
}
#endif
