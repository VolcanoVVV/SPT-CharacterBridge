Shader "Hidden/CharacterBridge/EdgeResolve" {
 Properties {
  _MainTex ("Portrait",2D)="black"{}
  _Destination ("Destination factor",Float)=10
  _CBInkControl ("Light response, local AA",Vector)=(.8,.65,0,0)
  _WriteMask ("Channels",Float)=15
  _Dye ("Dye",Vector)=(.53,.39,.52,1)
  _Settings ("Strength, radius, fixed color",Vector)=(.8,1,0,0)
 }
 SubShader {
  CGINCLUDE
  #include "UnityCG.cginc"
  // Inset from the four edges in normalized texture coordinates. Clip the
  // original blit before rasterization, preserving UVs, gradients and depth.
  // The zero vector is the unrestricted blit, including private prefilters.
  float4 _CBResolveInsets, _MainTex_TexelSize;
  // At 5420x2464 the clipped triangles change sub-texel interpolation
  // enough to shift some channels by one code value. Keep the original
  // triangle on wide targets, reject pixels before the first sample.
  bool WideResolve() {return max(_MainTex_TexelSize.z,_MainTex_TexelSize.w)>4096.;}
  void ClipWide(float2 uv) {
   UNITY_BRANCH if(WideResolve() && any(_CBResolveInsets))
    clip(float4(uv,1.0-uv)-_CBResolveInsets);
  }
  v2f_img ResolveVertex(appdata_img v, out float4 distances : SV_ClipDistance0) {
   v2f_img o=vert_img(v);
   distances=1;
   if(!WideResolve() && any(_CBResolveInsets))
    distances=float4(v.texcoord.xy,1.0-v.texcoord.xy)-_CBResolveInsets;
   return o;
  }
  ENDCG
  Pass {
   Name "EdgeResolve"
   Cull Off ZTest Always ZWrite Off ColorMask [_WriteMask]
   Blend One [_Destination]
   CGPROGRAM
   #pragma target 4.0
   #pragma vertex ResolveVertex
   #pragma fragment resolve
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 _Settings,_Dye,_CBInkControl;
   float4 _CBInkEyeDiscs[16];
   float _CBInkEyeCount;
   half4 resolve(v2f_img i):SV_Target{
    float2 uv=i.uv;
    ClipWide(uv);
    half4 src=tex2D(_MainTex,uv);
    // Inside-only silhouette. Transparent background and coverage stay untouched.
    UNITY_BRANCH if(src.a<.012 || _Settings.x<=0 || _Settings.y<=0)return src;
    float2 texel=abs(_MainTex_TexelSize.xy);
    float radius=clamp((min(_Settings.y,1.)+.31*max(0.,_Settings.y-1.))*_MainTex_TexelSize.w/1080.,.35,6.);
    float2 d=texel*radius;
    half4 a=tex2Dlod(_MainTex,float4(uv+float2(d.x,0),0,0));
    half4 b=tex2Dlod(_MainTex,float4(uv-float2(d.x,0),0,0));
    half4 c=tex2Dlod(_MainTex,float4(uv+float2(0,d.y),0,0));
    half4 e=tex2Dlod(_MainTex,float4(uv-float2(0,d.y),0,0));
    // Stroke only on the covered side. A short, contrast-limited filter softens
    // jagged internal lines without transferring color across transparent pixels.
    half lo=min(min(a.a,b.a),min(c.a,e.a));

    half mask=smoothstep(.06,.97,saturate(1-lo/max(src.a,.05)))*saturate(src.a*3)*saturate(_Settings.y*2);
    UNITY_BRANCH if(lo>.98 && src.a>.98){
     half3 L=half3(.25,.62,.13);
     half h=dot(src.rgb,L);
     half4 v=half4(dot(a.rgb,L),dot(b.rgb,L),dot(c.rgb,L),dot(e.rgb,L));
     half upper=max(max(v.x,v.y),max(v.z,v.w)),lower=min(min(v.x,v.y),min(v.z,v.w));
     half range=max(h,upper)-min(h,lower);
     half edge=smoothstep(.052,.235,range);
     UNITY_BRANCH if(edge>.001 && _CBInkControl.y>0){
      float2 along=float2(v.z-v.w,v.y-v.x);
      // Opposite gradients cancel on a fine line. Follow its less curved axis.
      half2 curvature=abs(float2(v.x+v.y,v.z+v.w)-2*h);
      if(dot(along,along)<.15*range*range)
       along=curvature.x<curvature.y?float2(1,0):float2(0,1);
      along*=rsqrt(max(dot(along,along),.0001));
      float2 stepUV=along*texel*.91;
      half4 u=tex2Dlod(_MainTex,float4(uv+stepUV,0,0));
      half4 t=tex2Dlod(_MainTex,float4(uv-stepUV,0,0));
      half3 pairMean=(u.rgb+t.rgb)*.5;
      half curve=saturate(3*abs(dot(pairMean,L)-h)/max(.04,range));
      half aa=.71*_CBInkControl.y*_Settings.x*edge*curve*step(.985,min(u.a,t.a));
      // Limit the correction in linear light to retain lashes and isolated highlights.
      src.rgb+=clamp(pairMean-src.rgb,-.13,.13)*aa;
     }
     // Optional dark-side accent. Require a coherent directional step.
     half impulse=max(v.x+v.y,v.z+v.w)-2*h;
     half grad=max(abs(v.x-v.y),abs(v.z-v.w));
     mask=_Settings.w*.32*smoothstep(.12,.34,impulse)*smoothstep(.15,.39,grad)*saturate(_Settings.y);
     UNITY_BRANCH if(mask>.001){
      if(_CBInkEyeCount<0)mask=0;
      [loop] for(int j=0;j<(int)_CBInkEyeCount;j++){
       float4 eye=_CBInkEyeDiscs[j];
       float2 q=(uv-eye.xy)*eye.zw;
       mask*=smoothstep(.76,1.,dot(q,q));
      }
     }
    }
    UNITY_BRANCH if(mask<.001)return src;
    half3 base=src.rgb/max(src.a,.012);
    float2 inward=float2(a.a-b.a,c.a-e.a);
    float2 stepIn=inward*rsqrt(max(dot(inward,inward),.01));
    half4 inside=tex2Dlod(_MainTex,float4(uv+stepIn*texel*(radius+.85),0,0));
    // Borrow the adjacent shade on antialiased or authored ink pixels only.
    half mixIn=.78*saturate((inside.a-src.a)*2)*smoothstep(.35,.92,inside.a);
    half3 local=lerp(base,inside.rgb/max(.012,inside.a),mixIn);
    half3 dye=_Dye.rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
     dye=GammaToLinearSpace(dye);
    #endif
    // Preserve a readable core on pale borders without expanding alpha.
    half3 albedo=local;
    #ifndef UNITY_COLORSPACE_GAMMA
     albedo=LinearToGammaSpace(local);
    #endif
    half energy=dot(albedo,half3(.25,.62,.13));
    half3 pitched=lerp(albedo,albedo*albedo,.42);
    half3 strokeRGB=pitched*lerp(half3(.68,.68,.68),_Dye.rgb,.48);
    strokeRGB=lerp(strokeRGB,albedo*.69,smoothstep(.59,.92,energy)*.52);
    #ifndef UNITY_COLORSPACE_GAMMA
     strokeRGB=GammaToLinearSpace(strokeRGB);
    #endif
    // Do not turn a pre-painted dark outline into a second black stroke.
    mask*=lerp(lerp(.48,1.,smoothstep(.07,.35,energy)),1.,_Settings.z);
    half3 ink=lerp(strokeRGB,dye,_Settings.z);
    return half4(lerp(src.rgb,ink*src.a,mask*_Settings.x),src.a);
   }
   ENDCG
  }
  Pass {
   Name "FoldInk"
   Cull Front ZTest LEqual ZWrite Off ColorMask RGB
   Blend DstAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vertexInk
   #pragma fragment fragmentInk
   #include "UnityCG.cginc"
   float4 _CBStrokeViewport,_CBStrokeColor,_Settings,_Dye,_CBInkControl;
   float4 _CBPen; // material width, opacity, atlas availability, alpha cutoff
   float4 _CBPenST,_CBPenTint,_CBInkSocket;
   float4 _CBSelfOptions;
   float3 _CBSelfLight;
   sampler2D _CBStrokeAtlas;
   float _CBRestMode;
   struct Source {float4 pos:POSITION; float3 n:NORMAL; float4 tangent:TANGENT; float2 uv:TEXCOORD0; float3 rest:TEXCOORD4;float4 fixedRest:COLOR;float4 guide:TEXCOORD5;};
   struct Stroke {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float strength:TEXCOORD1; float2 light:TEXCOORD2; float3 rest:TEXCOORD3;};
   Stroke vertexInk(Source s){
    Stroke o;
    float3 normal=s.n;
    float width=1;
    if(_CBStrokeViewport.w>0){
     float3 guideNormal=s.tangent.xyz*s.guide.x+cross(s.n,s.tangent.xyz)*s.tangent.w*s.guide.y+s.n*s.guide.z;
     normal=dot(guideNormal,guideNormal)>.1?guideNormal:normal;
     width=clamp(s.guide.w,0,2);
    }
    float3 viewN=mul((float3x3)UNITY_MATRIX_IT_MV,normal);
    float4 p=UnityObjectToClipPos(s.pos);
    float2 viewport=_CBStrokeViewport.xy;
    float2 axis=viewN.xy*float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11)*viewport;
    axis*=rsqrt(max(.00001,dot(axis,axis)));
    float limit=.0038*abs(UNITY_MATRIX_P._m11)*viewport.y/max(.001,p.w);
    float size=min(limit,_CBStrokeViewport.z*width*_CBPen.x);
    p.xy+=axis*size*(2/viewport)*p.w;
    #if defined(UNITY_REVERSED_Z)
     p.z-=.0000005*p.w;
    #else
     p.z+=.0000005*p.w;
    #endif
    o.pos=p;o.rest=_CBRestMode==2?s.fixedRest.xyz:s.rest;o.uv=s.uv*_CBPenST.xy+_CBPenST.zw;
    o.strength=smoothstep(.09,.85,size);
    float3 N=normalize(viewN+float3(0,0,1e-6));
    float3 key=_CBSelfOptions.x>0?mul((float3x3)UNITY_MATRIX_V,_CBSelfLight):float3(-.38,.83,.41);
    float exposure=smoothstep(-.68,.83,dot(N.xy,key.xy));
    o.light=float2(exposure*_CBInkControl.x,1-smoothstep(.52,.98,abs(N.z)));
    return o;
   }
   half4 fragmentInk(Stroke i):SV_Target{
    half4 tex=tex2D(_CBStrokeAtlas,i.uv);
    clip(tex.a-_CBPen.w);
    if(_CBInkSocket.w>.001){
     float3 q=(i.rest-_CBInkSocket.xyz)/_CBInkSocket.w;
     float2 orbit=float2((abs(q.x)-1)*1.35,q.y*2.18);
     i.strength*=max(smoothstep(.89,1.14,length(orbit)),smoothstep(1.1,1.45,abs(q.z)));
    }
    half3 base=saturate(tex.rgb*_CBPenTint.rgb);
    #ifndef UNITY_COLORSPACE_GAMMA
     base=LinearToGammaSpace(base);
    #endif
    half lum=dot(base,half3(.25,.62,.13));
    half3 tinted=lerp(base,base*base,.53)*lerp(half3(.66,.66,.66),_Dye.rgb,.4);
    half3 strokeRGB=lerp(tinted,base*.81,.48*i.light.x);
    half a=_CBStrokeColor.a*_CBPen.y*i.strength*i.light.y*lerp(1,.62,i.light.x*smoothstep(.21,.74,lum));
    #ifndef UNITY_COLORSPACE_GAMMA
     strokeRGB=GammaToLinearSpace(strokeRGB);
    #endif
    half exposure=_CBPenTint.a;
    #ifndef UNITY_COLORSPACE_GAMMA
     exposure*=exposure;
    #endif
    return half4(lerp(strokeRGB,_CBStrokeColor.rgb,max(_Settings.z,1-_CBPen.z))*a*exposure,a);
   }
   ENDCG
  }
  // The first two passes remain the compatibility path. These are drawn
  // against the actor's depth only, never as a full-screen post effect.
  Pass {
   Name "GeneralInkGuide"
   Cull Off ZTest Equal ZWrite Off
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex GeneralVertex
   #pragma fragment InkGuide
   #include "GeneralInk.cginc"
   ENDCG
  }
  Pass {
   Name "GeneralInkTrace"
   Cull Off ZTest Equal ZWrite Off ColorMask RGB
   Blend DstAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex GeneralVertex
   #pragma fragment GeneralTrace
   #define CB_INK_TRACE 1
   #include "GeneralInk.cginc"
   ENDCG
  }
  // Passes 0..3 retain their indices. This pass is only for verified
  // unfiltered premultiplied sources. Never bypass a custom final filter.
  Pass {
   Name "LocalPortrait"
   Cull Off ZTest Always ZWrite Off ColorMask [_WriteMask]
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 4.0
   #pragma vertex ResolveVertex
   #pragma fragment LocalComposite
   sampler2D _MainTex;
   half4 LocalComposite(v2f_img i):SV_Target {
    ClipWide(i.uv);
    return tex2D(_MainTex,i.uv);
   }
   ENDCG
  }
 }
 Fallback Off
}
