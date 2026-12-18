Shader "Hidden/CharacterBridge/Gear1" {
 Properties {
  _GBBase("Albedo",2D)="white"{}
  _GBNormal("Normal",2D)="bump"{}
  _GBSpec("Gloss",2D)="gray"{}
  _GBPaint("Tint",Vector)=(1,1,1,1)
  _GBProps("Metal, smoothness, normal gain, spec",Vector)=(0,.4,1,0)
  _GBType("Textile, timber, polymer, normal UV",Vector)=(0,0,0,1)
 }
 SubShader {
  // Only shade samples that survived the original opaque camera pass.
  Cull Back ZTest Equal ZWrite Off ColorMask RGB
  CGINCLUDE
  #include "UnityCG.cginc"
  sampler2D _GBBase,_GBSpec,_GBNormal;
  float4 _GBBase_ST,_GBNormal_ST,_GBSpec_ST,_GBPaint,_GBProps,_GBType;
  float4 _CBGearKey,_CBGearSky,_CBGearStyle,_CBGearTone,_CBGearEdge,_CBGearControl,_CBGearDye;
  struct io {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 n:TEXCOORD1; float3 v:TEXCOORD2; float4 t:TEXCOORD3;};
  io vert(appdata_full i){
   io o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.texcoord.xy;
   o.n=UnityObjectToWorldNormal(i.normal);
   o.v=lerp(UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,i.vertex).xyz),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w);
   o.t=float4(mul((float3x3)unity_ObjectToWorld,i.tangent.xyz),i.tangent.w*unity_WorldTransformParams.w);return o;
  }
  float3 unit(float3 x){return x*rsqrt(max(1e-8,dot(x,x)));}
  float3 display(float3 c){
   #if !defined(UNITY_COLORSPACE_GAMMA)
    return LinearToGammaSpace(max(0,c));
   #else
    return c;
   #endif
  }
  float3 outputSpace(float3 c){
   #if !defined(UNITY_COLORSPACE_GAMMA)
    return GammaToLinearSpace(saturate(c));
   #else
    return saturate(c);
   #endif
  }
  float3 baseColor(float2 uv){
   float3 rgb=display(tex2D(_GBBase,TRANSFORM_TEX(uv,_GBBase)).rgb*_GBPaint.rgb);
   float lum=dot(rgb,float3(.24,.68,.08));
   return lerp(lum,rgb,_CBGearTone.w);
  }
  half4 lift(io i):SV_Target {
   float3 c=baseColor(i.uv);
   float wrap=saturate(.62+.38*dot(unit(i.n),_CBGearKey.xyz));
   float3 add=(.046+.36*c)*(1-saturate(c))*(.64+.36*wrap)*_CBGearSky.rgb;
   return half4(outputSpace(add*_CBGearTone.y*_CBGearTone.x*_CBGearKey.w)*_CBGearControl.x,0);
  }
  half4 grade(io i,bool fine){
   float3 c=baseColor(i.uv);
   float3 v=unit(i.v),ng=unit(i.n),n=ng,l=_CBGearKey.xyz;
   float metal=_GBProps.x,cloth=_GBType.x;
   float gloss=_GBProps.y;
   if(fine){
    if(_GBProps.z>0&&abs(i.t.w)>.5){
     float3 t=unit(i.t.xyz-ng*dot(i.t.xyz,ng));
     float3 d=UnpackNormal(tex2D(_GBNormal,TRANSFORM_TEX(i.uv,_GBNormal)*_GBType.w));
     n=unit(ng+(t*d.x+cross(ng,t)*i.t.w*d.y)*_GBProps.z*_CBGearTone.w*(1-.30*saturate((_CBGearControl.y-.42)*1.92)));
    }
    if(_GBProps.w>0){
     float3 sm=tex2D(_GBSpec,TRANSFORM_TEX(i.uv,_GBSpec)).rgb;
     gloss*=.6+.85*saturate(max(sm.r,max(sm.g,sm.b))*_GBProps.w);
    }
   }
   float N=dot(n,l),x=saturate(N*.5+.5);
   float shift=_CBGearStyle.x,soft=_CBGearStyle.y;
   float w=max(soft,fwidth(x)*.65);
   float band=smoothstep(shift-w,shift+w,x)*.78+.22*smoothstep(.76-w,.76+w,x);
   float toon=_CBGearControl.y;
   float key=lerp(x,band,toon);
   float lum=saturate(dot(c,float3(.24,.68,.08)));
   float3 chroma=lerp(float3(1,1,1),_CBGearDye.rgb,_CBGearDye.w*(1-.42*metal));
   float stylized=saturate((toon-.42)*1.92);
   float3 paper=c*(.68+.46*key);
   // Compress fine value noise in the most graphic preset without flattening shadows.
   float roll=smoothstep(.08,.64,lum);
   paper*=1+stylized*(.075-.135*roll);
   if(fine&&stylized>.5){
    float3 low=display(tex2Dbias(_GBBase,float4(TRANSFORM_TEX(i.uv,_GBBase),0,1.35)).rgb*_GBPaint.rgb);
    float local=dot(low,float3(.24,.68,.08));
    paper*=1+.45*stylized*clamp((local-lum)/max(.12,lum),-.36,.36);
   }
   paper*=lerp(1,.76+.38*band,stylized);
   paper*=lerp(1,float3(.925,.97,1.035),metal);
   // Lift the toe while retaining weave and engraved detail. Leave white paint headroom.
   float toe=(.044+.21*sqrt(lum))*(1-lum)*_CBGearTone.y;
   paper+=toe*(.59+.47*key+.21*metal);
   paper+=float3(.025,.042,.068)*metal*(.42+.58*key)*_CBGearTone.y;
   paper+=float3(.008,.017,.028)*cloth*(1-key);
   paper*=chroma*lerp(float3(1,1,1),_CBGearSky.rgb,.84);
   paper*=lerp(float3(1-.55*_CBGearStyle.w,1-.33*_CBGearStyle.w,1+.28*_CBGearStyle.w),1,key);
   paper+=float3(.067,.024,.004)*_GBType.y*key*lum;
   float3 h=unit(v+l);
   float ndh=saturate(dot(n,h));
   float spec=pow(ndh,lerp(12,64,saturate(gloss)));
   float ribbon=smoothstep(.74,.81,ndh)*(1-smoothstep(.83,.89,ndh));
   float shine=lerp(spec,.78*smoothstep(.22,.45,spec)+.22*ribbon,toon);
   float edge=1-saturate(dot(v,ng));
   float rim=pow(edge,3)*(.22+.78*x);
   float3 r=reflect(-v,n);
   float sky=smoothstep(-.12,.18,r.y);
   float sweep=1-smoothstep(.055,.13+soft,abs(r.y-.48));
   float hardGlint=lerp(.055*sky+.089*sweep,.032*sky+.183*sweep,stylized);
   float3 refl=((.035+.32*metal+.038*_GBType.z)*gloss*shine+
     float3(.79,.88,1)*metal*hardGlint*(.44+.56*key)*(.52+.48*gloss))*_CBGearTone.z;
   refl+=rim*_CBGearEdge.x*_CBGearStyle.z*(.14+.12*metal+.04*cloth);
   paper+=refl*_CBGearSky.rgb;
   if(fine){
    float f=saturate(dot(v,ng));
    float thin=max(.012,min(.16,fwidth(f)*.85))*_CBGearEdge.y;
    float stroke=1-smoothstep(thin*.25,thin+.022,f);
    float crease=smoothstep(.17,.68,length(fwidth(ng)))*saturate(_CBGearEdge.y);
    stroke=max(stroke,crease*(.49+.38*stylized));
    paper=lerp(paper,paper*float3(.31,.32,.39),saturate(stroke*_CBGearEdge.z*(1+.42*stylized))*step(.001,thin));
   }
   float3 shade=max(0,paper)*_CBGearKey.w*_CBGearTone.x;
   shade-=max(shade-.83,0)*.43;
   return half4(outputSpace(shade),saturate(_CBGearControl.x));
  }
  half4 full(io i):SV_Target{return grade(i,true);}
  half4 farview(io i):SV_Target{return grade(i,false);}
  ENDCG
  Pass {
   Name "FILL"
   Blend One One
   CGPROGRAM
   #pragma target 4.0
   #pragma vertex vert
   #pragma fragment lift
   ENDCG
  }
  Pass {
   Name "PAINT"
   Blend SrcAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 4.0
   #pragma vertex vert
   #pragma fragment full
   ENDCG
  }
  Pass {
   Name "DISTANT"
   Blend SrcAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 4.0
   #pragma vertex vert
   #pragma fragment farview
   ENDCG
  }
 }
 Fallback Off
}
