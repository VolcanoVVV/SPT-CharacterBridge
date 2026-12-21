// Zenless paint-space finish. Called from PmxFinish before the shared morph,
// wet-surface, environmental light and contour stages. No role-specific UVs.
#ifndef CB_ZENLESS_INCLUDED
#define CB_ZENLESS_INCLUDED
// 0 general, 1 sclera, 2 iris, 3 authored highlight.
float _CBZenEye;
float3 CBZenEyeColor(float3 tex,float3 painted) {
    float value=dot(tex,float3(.23,.68,.09));
    if(_CBZenEye<1.5) {
        // Preserve baked warm whites and the lid gradient without adding grey fill.
        return lerp(tex,float3(.982,.98,.99),.18)*float3(1.,1.006,1.02);
    }
    if(_CBZenEye<2.5) {
        float3 color=lerp(painted,tex,.86);
        return saturate(lerp(value.xxx,color,1.11)*(.94+.115*smoothstep(.14,.68,value)));
    }
    return lerp(painted,tex,.92);
}
#ifdef CB_PAINT_CAPTURE
float3 CBZenExpose(float3 color) {
    // Roll off the brightest channel, retaining the ratios between channels.
    float peak=max(color.r,max(color.g,color.b));
    float knee=.817;
    float excess=max(0.,peak-knee);
    float shoulder=knee+.164*(1.-exp2(-excess*7.9));
    float roll=min(1.,shoulder/max(.0001,peak));
    if(_CBZenEye>.5 && _CBZenEye<1.5) {
        float white=.82+.123*(1.-exp2(-max(0.,peak-.82)*10.8));
        roll=min(1.,white/max(.0001,peak));
    }
    if(_CBZenEye>2.5)roll=1.;
    return color*roll;
}
#endif
float ZBand(float d,float center,float penumbra) {
    float w=max(penumbra,min(.18,fwidth(d)*.7));
    return smoothstep(center-w,center+w,d);
}
// UV5 stores the bind position in metres. Anchor.w is half the eye spacing.
// Keep this frame independent of animated eyeballs, UV seams and jaw normals.
float4 CBZenFrame() {
    return _CBWaveAnchor.w>.0001 ? _CBWaveAnchor : _CBFaceEyes;
}
float CBZenFaceRamp(float3 rest,float3 key,float raw) {
    // Forward pass or a rig without an eye pair.
    float ramp=lerp(.71,.99,smoothstep(-.45,.42,raw));
    #ifdef CB_PAINT_CAPTURE
    float4 frame=CBZenFrame();
    float3 fwd=cross(_CBFaceAxisX,_CBFaceAxisY);
    if(frame.w>.0001 && dot(fwd,fwd)>.0001) {
        float3 x=normalize(_CBFaceAxisX);
        float3 z=normalize(fwd);
        float3 L=mul(float3x3(x,cross(z,x),z),key);
        float2 p=(rest.xy-frame.xy)/max(frame.w,.0001);
        float jaw=smoothstep(.6,2.5,-p.y);
        float u=clamp(p.x/(1.9-.32*jaw),-1.28,1.28);
        // A single curved terminator across both cheeks, with a broad sky fill
        // when the projected key approaches the pole.
        float field=L.z*(1.-.26*u*u)+L.x*u+L.y*clamp(.11*p.y,-.29,.15);
        float face=ZBand(field,.06,.20);
        ramp=lerp(.86,lerp(.45,.99,face),smoothstep(.06,.32,length(L.xz)));
    }
    #endif
    return ramp;
}
float CBZenFaceContact(float3 rest) {
    float4 frame=CBZenFrame();
    if(frame.w<=.0001)return 1.;
    float below=(frame.y-rest.y)/max(frame.w,.0001);
    return lerp(1.,.18,smoothstep(.04,.88,below));
}
// Zenless 2.0. All colours below are authored in paint space.
// x finish, y crown height (m), z material mask, w signed face map.
// response = base value, specular, lobe width, edge. Rig = fill, box, rim, warmth.
float4 _CBZenTip,_CBZenParams,_CBZenResponse,_CBZenRig;
Texture2D _CBZenMask, _CBZenSDF;
// sampler_View is bilinear clamp. Reuse the LUT sampler on D3D11.
float3 ZHead(float3 d) {
    float3 x=CBWaveUnit(_CBFaceAxisX,float3(1,0,0));
    float3 z=CBWaveUnit(cross(x,_CBFaceAxisY),float3(0,0,1));
    return mul(float3x3(x,cross(z,x),z),d);
}
float ZStrip(float d,float w,float feather) {
    return 1.-smoothstep(w,w+max(feather,.65*fwidth(d)),abs(d));
}
float CBZenSkinContact(float3 n,float3 lightDir) {
    // Near a grazing terminator the shadow map sees the faceted receiver.
    return lerp(.24,.77,smoothstep(-.21,.58,dot(n,lightDir)));
}
float3 ZFace(VOut i,float3 color,float3 key,float3 view,float raw) {
    float4 frame=CBZenFrame();
    float face=CBZenFaceRamp(i.rest.xyz,key,raw);
    float3 tint=float3(1.,1.,1.);
    float3 L=ZHead(key);
    float3 V=ZHead(view);
    float3 p=(i.rest.xyz-frame.xyz)/max(frame.w,.0001);
    float front=smoothstep(.15,1.25,p.z);
    #ifdef CB_PAINT_CAPTURE
    if(frame.w>.0001 && dot(_CBFaceAxisX,_CBFaceAxisX)>.01) {
        // Optional authored distance threshold. Use a continuous neutral band
        // around a centred light so mirrored UVs never snap at the pole.
        if(_CBZenParams.w>.5) {
            float2 uv=i.uv.xy;
            float a=_CBZenSDF.Sample(sampler_View,uv).r;
            float b=_CBZenSDF.Sample(sampler_View,float2(1-uv.x,uv.y)).r;
            float threshold=lerp(a,b,smoothstep(-.12,.12,L.x));
            float field=.5+.5*L.z-threshold;
            float sdf=ZBand(field,0,.068);
            face=lerp(face,lerp(.47,.99,sdf),front*smoothstep(.08,.44,abs(L.x)));
        }
        // Narrow signed-distance accents anchored between the two eyes.
        float2 q=float2(abs(p.x)-1.,p.y+.33);
        float cheek=exp2(-dot(q*q,float2(3.1,6.2)))*front;
        float2 nose=p.xy-_CBZenTip.xy+float2(.041*L.x,.027);
        float tip=length(nose*float2(1.,.65))-.078;
        float noseShadow=(1-smoothstep(-.014,.034+fwidth(tip),tip))*_CBZenTip.w*smoothstep(_CBZenTip.z-.28,_CBZenTip.z-.08,p.z)*smoothstep(.25,.91,V.z);
        tint-=cheek*float3(.006,.044,.034)*_CBZenRig.w;
        tint-=noseShadow*float3(.062,.105,.101)*(.65+.35*saturate(L.y));
    }
    #endif
    float3 shade=lerp(float3(.864,.742,.782),float3(1.069,1.081,1.063),face);
    return color*shade*tint*lerp(.988,1.,i.pm.x)+float3(.013,.011,.009)*_CBZenRig.x;
}
float3 ZHair(VOut i,float3 color,float3 n,float3 key,float3 view,float nh,float nl,float nv) {
    float4 anchor=CBZenFrame();
    float3 L=ZHead(key),V=ZHead(view);
    float3 p=(i.rest.xyz-anchor.xyz)/max(.055,_CBZenParams.y);
    // Form one crown arc in bind space. Local strand/tangent variation only
    // breaks its edges, never the overall position of the highlight.
    float height=p.y+.23*p.x*p.x+.11*p.z;
    float phase=p.x*39.+p.z*21.+1.75*sin(p.x*5.9);
    float wave=.022*sin(.41*phase)+.011*sin(1.12*phase+1.25)+.004*sin(phase*2.18);
    float axis=dot(float3(.18,0,.16),float3(L.x,0,V.x));
    float band=height-.476-.12*L.y+.10*V.y-axis*p.x+wave;
    float brush=dot(normalize(i.b+i.t*.11+1e-5),normalize(key+view+1e-5));
    float streak=ZStrip(band,.020+.014*sin(phase*.75),.013)*(.83+.17*sin(phase*.44));
    float sheen=ZStrip(band+.008*brush,.071,.116);
    float bounce=ZStrip(band+.14,.009,.029)*ZStrip(brush,.12,.21);
    float power=saturate(.29+.72*nl+.3*nh)*smoothstep(.04,.55,nv);
    float cap=smoothstep(.02,.87,height);
    float sky=smoothstep(-.47,.84,nl);
    float weight=step(.0001,anchor.w);
    cap=lerp(saturate(.5+.5*n.y),cap,weight);
    float3 pigment=lerp(float3(.874,.824,.817),float3(.889,.949,.842),cap);
    // Blue, silver and dark dyes retain their hue.
    float gold=smoothstep(.012,.17,color.r-color.b);
    pigment=lerp(lerp(float3(.82,.856,.951),float3(.977,1.008,1.036),cap),pigment,gold);
    float3 tone=lerp(float3(.79,.756,.816),float3(1.015,1.006,.989),.72*sky+.28*ZBand(nl,.04,.14));
    float3 glint=lerp(float3(.75,.93,1.),float3(.90,1.,.627),gold);
    float spec=lerp(ZStrip(brush-.1,.068,.077)*.11,.099*streak+.064*sheen+.031*bounce,weight);
    return color*pigment*tone*lerp(.917,1.,i.pm.x)+glint*(spec*power*_CBZenResponse.y*_CBZenRig.y);
}
// Portrait soft boxes are expressed in view coordinates; the game key steers
// them. Two different lobe widths keep the leather dye under its clear coat.
float3 ZFinish(float3 albedo,float3 n,float3 v,float3 key,float nh,float nl,float nv,float ao,int kind,float3 mask){
    float3 N=mul((float3x3)UNITY_MATRIX_V,n);
    float3 K=mul((float3x3)UNITY_MATRIX_V,key);
    float3 R=mul((float3x3)UNITY_MATRIX_V,reflect(-v,n));
    int finish=(int)_CBZenParams.x;
    float w=clamp(_CBZenResponse.z*lerp(.52,1.,mask.r),.25,2.);
    float env=_CBZenRig.y*_CBZenResponse.y*mask.g;
    float sky=smoothstep(-.5,.85,nl);
    float keySide=K.x*.23;
    float rx=R.x+keySide;
    float broad=ZStrip(rx-.43,.138*w,.402*w)*smoothstep(-.29,.71,R.z)*(.78+.22*sky);
    float strip=ZStrip(rx+.66,.036*w,.136*w)*smoothstep(-.1,.36,R.z);
    float edge=smoothstep(.63,.95,abs(R.x))*smoothstep(-.62,.15,R.z);
    float falloff=saturate(.45+.25*sky+.23*nv+.12*R.y);
    float top=smoothstep(-.36,.97,N.y);
    float form=lerp(smoothstep(-.62,.97,nl),ZBand(nl,.02,.126),.32);
    float3 cool=float3(.61,.778,1.);
    float3 warm=lerp(float3(.78,.82,.913),float3(1.,.72,.566),saturate(_CBZenRig.w));
    float3 tone=lerp(float3(.644,.685,.802),float3(1.003,1.008,1.02),form);
    float3 base=albedo*ao;
    float3 c=base*tone;
    if(finish==1||finish==5) {
        float patent=finish==5?1.:0.;
        float coat=ZStrip(rx-.27,.019*w,.075*w)*ZStrip(R.y-.33,.21,.36);
        float fres=1.-nv;
        float3 dye=lerp(float3(.368,.412,.556),float3(.657,.69,.788),.43*form+.57*top);
        float3 reflection=broad*lerp(warm,float3(.88,.944,1.),patent*.69)*lerp(.33,.21,patent);
        // A narrow strip light over the clear coat on patent straps and gloves.
        float brightPanel=ZStrip(rx+.49,.088*w,.047*w)*smoothstep(-.16,.55,R.z);
        float panelFalloff=.35+.65*ZBand(.54*R.y+.29*R.x+.3*N.y,-.09,.23);
        reflection+=patent*brightPanel*panelFalloff*float3(.456,.508,.594)*mask.b;
        reflection+=cool*(.133*strip+.061*edge+.132*fres*fres);
        float flare=ZBand(nh,.954,.026)*.122+coat*.085;
        c=base*dye+env*(reflection*falloff+flare*mask.b)*lerp(1.,1.27,patent);
    } else if(finish==2) {
        // Saturated satin, narrow champagne-coloured fold reflections.
        float foldHighlight=ZStrip(rx-.19,.053*w,.122*w);
        float3 glint=lerp(float3(.75,.85,1.),float3(1.,.919,.59),smoothstep(.05,.24,base.r-base.b));
        c=base*lerp(float3(.50,.514,.565),float3(.818,.862,.872),form);
        c+=glint*(.26*foldHighlight+.095*broad+.109*ZBand(nh,.94,.054))*env*falloff;
    } else if(finish==3) {
        float diffuse=smoothstep(-.47,1.08,.70*nl+.48*N.y+.28*nv);
        float3 fabric=lerp(float3(.739,.706,.872),float3(1.057,1.106,1.133),diffuse);
        c=base*fabric+env*float3(.792,.88,1.)*(.069*pow(nh,9)+.019*top);
    } else if(finish==4) {
        c=base*lerp(float3(.695,.721,.824),float3(.931,.976,1.053),form);
        c+=env*cool*(.026*broad+.088*pow(nh,21)+.072*strip*top);
    } else if(finish==6||kind==5) {
        c=base*tone+env*(cool*(.054*broad+.064*pow(nh,14))+.058*warm*ZBand(nh,.958,.026));
    } else if(finish==8) {
        c=base*lerp(float3(.633,.624,.747),float3(1.013,.982,.964),sky);
        c+=env*(.22*pow(nh,12)+.21*ZBand(nh,.935,.028)+cool*.13*edge);
    } else if(finish==7||kind==6) {
        float horizon=ZBand(R.y+K.y*.22,.11,.047);
        float flash=ZStrip(R.y-.39,.068*w,.09*w);
        float3 metal=lerp(cool,float3(1.,.80,.47),saturate(4.*(albedo.r-albedo.b)));
        c=base*lerp(float3(.361,.409,.523),float3(.856,.916,.978),horizon);
        c+=env*(metal*(.152*strip+.148*edge+.222*flash)+.332*mask.b*ZBand(nh,.918,.026));
    } else c+=env*(.023*ZBand(nh,.91,.035));
    return c;
}
float3 CBZenless(VOut i,float3 paint,float3 n,float3 v,float3 key,int kind) {
    float3 h=normalize(key+v+1e-5);
    float raw=dot(n,key),nh=saturate(dot(n,h)),nv=saturate(abs(dot(n,v)));
    float3 tex=toPaint(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb)*_CBTint.rgb;
    float3 albedo=lerp(paint,tex,.72);
    float lum=dot(albedo,float3(.23,.68,.09));
    albedo=max(0,lerp(lum.xxx,albedo,1.06))*_CBZenResponse.x;
    float3 mask=1.;
    UNITY_BRANCH if(_CBZenParams.z>.5)mask=_CBZenMask.Sample(sampler_View,i.uv.xy).rgb;
    float3 result=albedo;
    float ao=lerp(.922,1.,saturate(i.pm.x));
    float rim=(1-ZBand(nv,.245,.119))*smoothstep(-.58,.6,raw);
    float3 edge=lerp(float3(.54,.712,1.),float3(1.,.858,.677),saturate(.5+.55*n.y));
    if(kind==1) {
        result=ZFace(i,albedo,key,v,raw);
        rim*=.10;
    } else if(kind==2) {
        result=ZHair(i,albedo,n,key,v,nh,raw,nv);
    } else if(kind==3) {
        result=albedo+float3(.034,.04,.045)*ZBand(nh,.972,.009);
        rim=0;
    } else if(kind==4) {
        float diffuse=.77*smoothstep(-.61,.91,raw)+.23*ZBand(raw,-.04,.145);
        float scatter=exp2(-6.*raw*raw)*(.74+.26*saturate(i.pm.y*120.));
        float3 skin=lerp(float3(.899,.749,.774),float3(1.068,1.095,1.084),diffuse);
        result=albedo*skin*lerp(ao,1.,.44)+float3(.042,.011,.004)*scatter*_CBZenRig.w;
        result+=float3(.038,.03,.017)*pow(nh,16)*_CBZenResponse.y;
        rim*=.45;
    } else {
        result=ZFinish(albedo,n,v,key,nh,raw,nv,ao,kind,mask);
    }
    // Coloured contour with a soft inner shoulder. Suppress extra light on the face.
    float horizon=(1.-smoothstep(.12,.48,nv))*smoothstep(-.18,.81,raw);
    float3 tint=lerp(edge,float3(.88,.94,1.),.31);
    float amount=(.092+.069*lum)*rim+(kind>3?.092:0.)*horizon;
    // Independent frontal bounce. Fade it with the painted dye in the shadows.
    if(kind>1&&kind!=3)result*=1.+.085*(_CBZenRig.x-1.)*(1.-saturate(raw))*(.42+.58*nv);
    result+=tint*amount*_CBZenRig.z*_CBZenResponse.w;
    return saturate(result);
}
#endif

