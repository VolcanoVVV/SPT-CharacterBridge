#ifndef CB_WAVE_FACE
#define CB_WAVE_FACE
// All lengths below are in half eye separations. The origin and scale come
// from the bind pose, or from a material override on rigs without eye joints.
// Pass 1 is skin, 2 the whites of the eyes. No UV or mesh normal seam.
float4 _CBWaveAnchor, _CBWaveShape, _CBWaveLobes, _CBWaveKey;
float4 _CBFaceEyes;
float3 _CBFaceAxisX,_CBFaceAxisY;
float CBWaveBlob(float2 p,float2 radius,float feather){
 float d=length(p/radius);
 return 1-smoothstep(1-feather,1+feather,d);
}
// Express both the key and the camera in the same animated head frame.
// Pole directions must not pick a new shadow side on each frame.
float3 CBWaveUnit(float3 a,float3 fallback){
 float length2=dot(a,a);
 return length2>.000001?a*rsqrt(max(length2,.000001)):fallback;
}
float3 CBWaveEval(VOut i,float3 base,float3 light,float occ,float4 frame){
 float3 p=(i.rest.xyz-frame.xyz)/max(frame.w,.0001);
 float3 xAxis=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 zAxis=CBWaveUnit(cross(xAxis,up),UnityObjectToWorldDir(float3(0,0,1)));
 float3 yAxis=CBWaveUnit(cross(zAxis,xAxis),up);
 float3x3 axes=float3x3(xAxis,yAxis,zAxis);
 float3 V=CBWaveUnit(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w),zAxis);
 float3 view=mul(axes,V);
 float3 L=mul(axes,CBWaveUnit(light,CBWaveUnit(zAxis+.45*yAxis,zAxis)));
 float yaw=radians(_CBWaveKey.y),elev=radians(_CBWaveKey.z);
 float3 key=mul(axes,mul(float3(sin(yaw)*cos(elev),sin(elev),cos(yaw)*cos(elev)),(float3x3)UNITY_MATRIX_V));
 // An opposing pair can cancel. Retain only the soft fill around that zero.
 float directed=saturate(_CBWaveKey.x);
 #ifdef CB_WAVE25
 directed=lerp(directed,1,saturate(_CB25Art.z));
 #endif
 float3 combined=lerp(L,key,directed);
 float confidence=smoothstep(.025,.19,length(combined));
 L=CBWaveUnit(combined,L);
 float h=length(L.xz);
 float side=L.x/max(h,.08),front=L.z/max(h,.08);
 float signSide=side*rsqrt(side*side+.003);
 float s=abs(side);
 float aa=clamp(max(fwidth(p.x),fwidth(p.y)),.001,.23);
 float fade=1-smoothstep(.065,.22,aa);
 float y=p.y;
 float x=p.x*signSide;
 float2 nose=p.xy-float2(0,_CBWaveShape.w);
 float ny=nose.y;
 // Project the cheek onto a rounded head. Keep a monotone terminator
 // across each scanline, including the far cheek and the narrower jaw.
 float jaw=smoothstep(.72,2.30,-y);
 float temple=1.29-.39*jaw;
 float orbit=exp2(-6.5*(y-.13)*(y-.13));
 float bridge=exp2(-23*(ny-.20)*(ny-.20));
 float chin=exp2(-13*(ny+.44)*(ny+.44));
 float shape=.15*orbit-.19*bridge+.085*chin-.10*smoothstep(.26,1.14,y);
 float u=p.x/temple;
 float curvature=rsqrt(1+.42*u*u);
 float lateral=side*p.x*(1+.13*jaw);
 float field=curvature*(lateral+front*temple)+s*(shape+.04)+_CBWaveKey.w;
 float soft=max(.018,_CBWaveShape.z)+aa*.72;
 float broad=.5-.5*clamp(field,-1,1);
 float shade=lerp(1-smoothstep(-soft,soft,field),broad,.15);
 #if defined(CB_GAME_WutheringWaves) || defined(CB_GAME_Snowbreak)
 // Optional authored angular field on face UVs, before nose, cheek and eyelid detailing.
 if(_CBWaveShape.x<1.5 && (abs(_CBMapOptions.x-6)<.5 || _CBMapOptions.x>8.5)){
  shade=1-CB2FaceMap(i.uv.xy,side,front,1-shade);
 }
 #endif
 float top=smoothstep(.65,.982,L.y);
 float upper=smoothstep(-.57,.32,y+.13*cos(2.25*p.x));
 float below=smoothstep(.74,.982,-L.y);
 shade=lerp(shade,.12+.70*upper,top);
 shade=lerp(shade,.19+.62*smoothstep(-1.26,.43,y-.12*u*u),below);
 float pole=max(top,below);
 float litSide=x;
 float gate=smoothstep(.14,.46,s)*(1-pole)*confidence;
 // At grazing/back angles give the cheeks a wide continuous return.
 // No rectangular attenuation based on bind-space X or Z.
 float perimeter=smoothstep(.72,2.02,abs(p.x)+.22*jaw);
 float wrap=saturate(.53+.47*signSide*p.x);
 float reverse=(1-smoothstep(-.87,-.22,front))*(1-pole);
 shade*=1-reverse*(.065+.24*perimeter*(.36+.64*wrap));
 shade=lerp(.38,shade,confidence);
 // Inverted triangular strip on the shaded cheek, rounded at the tip.
 float2 q=float2(x+.958,y+.51);
 q.y+=q.x*.095;
 float width=.322*sqrt(saturate((q.y+.22)*2.56));
 float d=max(abs(q.x)-width,max(q.y-.147+.53*q.x*q.x,-q.y-.215));
 float window=(1-smoothstep(-.041-aa,.041+aa,d))*smoothstep(-.43,.03,front)*(1-smoothstep(.34,.77,front));
 shade*=1-saturate(window*gate*_CBWaveLobes.y);
 float lid=y-.072+1.06*pow(abs(abs(p.x)-1),2);
 float lash=smoothstep(-.047-aa,.031+aa,lid);
 float3 white=base*(1-saturate(shade)*float3(.119,.168,.163));
 white*=1-lash*float3(.158,.214,.219)*_CBWaveLobes.w;

 // Nose switches from a narrow warm wedge to a lit island in back light.
 float narrow=1-.48*smoothstep(.20,.75,abs(view.x));
 float radius=(.115-.054*smoothstep(-.05,.25,ny))*narrow;
 float nx=nose.x-signSide*radius*.69;
 float island=CBWaveBlob(float2(nx,ny-.074),float2(radius,.194),.14+aa*3);
 float wedge=CBWaveBlob(float2(nose.x+signSide*radius*.90,ny-.060),float2(radius,.203),.22+aa*3);
 float tip=smoothstep(-1.,-.31,front)*(1-smoothstep(.19,.72,front));
 float rearTip=.53*reverse*(1-smoothstep(.05,.54,s));
 float noseLight=island*max(tip*gate,rearTip*confidence);
 float noseShade=wedge*(.12+.78*gate)*smoothstep(-.14,.43,front);
 #if defined(CB_WAVE_DETAIL_MAP) || defined(CB_WAVE25)
 // Optional BA detail coverage. RG remains the directional face field.
 // Angular response may swap sides, but never translate a lobe off its island.
 float2 detail=0;
 bool mappedDetail=_CBWaveShape.x<1.5 && _CBMapOptions.x>9.5;
 #ifdef CB_WAVE25
 mappedDetail=mappedDetail && _CB25Layout.y>.5;
 #endif
 UNITY_BRANCH if(mappedDetail){
  detail=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,i.uv.xy).ba;
  float lateralUV=p.x*.178*signSide;
  float sideMask=smoothstep(-.009,.010,lateralUV);
  float profile=1-smoothstep(.54,.86,abs(view.x));
  float weight=detail.x*profile;
  noseShade=weight*(1-.93*sideMask)*(.12+.78*gate)*smoothstep(-.14,.43,front);
  noseLight=weight*lerp(1,sideMask,smoothstep(.08,.4,s))*max(tip*gate,rearTip*confidence);
 }
 #endif
 shade=lerp(shade,max(shade,noseShade),saturate(_CBWaveLobes.x));
 shade*=1-saturate(noseLight*_CBWaveLobes.x);
 // Preserve painted blush. Limit real geometry shadows to the upper face
 // so the sockets never print a second dark outline beside the nose.
 #ifdef CB_WAVE25
 occ=CB25Fringe(occ,i.uv.xy,side,front,L.y,y,aa);
 #endif
 float hair=saturate(occ*2.65)*smoothstep(-.01,.61,y)*_CBWaveLobes.z;
 float3 c=base*float3(1.0,.982,.956);
 c*=1-float3(.098,.158,.147)*shade;
 c*=1-float3(.104,.177,.154)*hair*(1-.61*shade);
 float2 cheek=float2(litSide-1.48-.13*view.x*signSide,y+.68+.06*view.y);
 float rim=CBWaveBlob(cheek,float2(.081,.116),.24+aa*4)
   *(1-CBWaveBlob(cheek-float2(.025,-.018),float2(.073,.103),.33+aa*4));
 #if defined(CB_WAVE_DETAIL_MAP) || defined(CB_WAVE25)
 if(mappedDetail){
  float visible=smoothstep(.24,.78,view.z)*smoothstep(-.03,.14,p.x*.178*signSide);
  rim=detail.y*visible*.76;
 }
 #endif
 c+=float3(.012,.023,.025)*saturate(noseLight*_CBWaveLobes.x)*fade;
 c+=float3(.046,.093,.097)*rim*fade*gate*_CBWaveLobes.w*(1-shade);
 // Apply the large-scale field to the entire assigned skin material.
 // Confine painted details to the facial features by their own local lobes.
 float recess=smoothstep(.62,2.45,-p.z);
 float3 returnLight=base*float3(.936,.896,.922);
 float3 face=lerp(c,returnLight,recess*.64);
 float3 target=_CBWaveShape.x>1.5?white:face;
 return lerp(base,target,saturate(_CBWaveShape.y));
}
float3 CBWaveFace(VOut i,float3 base,float3 light,float occ){
 float4 frame=_CBWaveAnchor.w>.0001?_CBWaveAnchor:_CBFaceEyes;
 // A local material may override the bind frame. Only repair an extreme
 // scale mismatch, and only when the current draw supplies both eye bones.
 // The portrait renderer clears the globally bound frame after each draw group.
 #if defined(CB_PAINT_CAPTURE)
 if(_CBFaceEyes.w>.0001 && (frame.w<.60*_CBFaceEyes.w || frame.w>1.67*_CBFaceEyes.w)){
  frame.w=_CBFaceEyes.w;
 }
 #endif
 float3 color=base;
 UNITY_BRANCH if(_CBWaveShape.x>.5 && _CBWaveShape.y>0 && frame.w>.0001){
  #ifdef CB_WAVE25
  light=CB25Dir(light);
  #endif
  color=CBWaveEval(i,base,light,occ,frame);
 }
 return color;
}
#endif
