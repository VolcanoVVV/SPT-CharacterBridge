Shader "Hidden/CharacterBridge/EyeFilm" {
 Properties {
  _MainTex ("Source", 2D)="white"{}
  [HideInInspector] _CBLidDepth ("Depth comparison", Float)=3
 }
 SubShader {
  Cull Off ZWrite Off ZTest Always
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 _EyeRectA,_EyeRectB; // uv center and inverse half extents
   float4 _EyeSpec; // glint xy, energy, corneal bounce
   float4 _EyeTone; // saturation, contraction, refracted view xy
   float4 _EyeDepth; // iris recess, corneal bend
   float4 _EyeLight;
   float2 domain(float2 uv,float4 rect){
    return rect.z>0?(uv-rect.xy)*rect.zw:float2(10,10);
   }
   float4 frag(v2f_img i):SV_Target {
    float2 uv=i.uv;
    float2 q=domain(uv,_EyeRectA),b=domain(uv,_EyeRectB);
    bool right=dot(b,b)<dot(q,q);
    q=right?b:q;
    float d=dot(q,q);
    float2 center=right?_EyeRectB.xy:_EyeRectA.xy;
    // Resample within the inner disk. Neither the outer iris nor atlas edges move.
    float pupil=(1-smoothstep(.015,.47,d))*_EyeTone.y;
    float2 invRadius=right?_EyeRectB.zw:_EyeRectA.zw;
    float inside=saturate(1-d);
    float2 parallax=_EyeTone.zw*inside*inside*.13*_EyeDepth.x;
    float2 bend=(q*inside*.043-_EyeTone.zw*.032*inside)*_EyeDepth.y;
    float2 delta=(parallax+bend)/max(invRadius,1);
    float4 c=tex2D(_MainTex,uv+(uv-center)*pupil+delta);
    float value=dot(c.rgb,float3(.24,.68,.08));
    c.rgb=lerp(value.xxx,c.rgb,_EyeTone.x);
    float2 p=q-_EyeSpec.xy;
    float rim=smoothstep(.2,.74,d)*(1-smoothstep(.74,.98,d));
    float spec=exp2(-dot(p,p)*216)*_EyeSpec.z;
    float bounce=(.16*rim+exp2(-dot(p,p)*10)*.36)*_EyeSpec.w;
    float lum=spec+bounce;
    c.rgb+=lum*(1-saturate(c.rgb))*_EyeLight.rgb*smoothstep(.01,.15,c.a);
    return saturate(c);
   }
   ENDCG
  }

  // Eye receiver. The character depth is already available here. Restrict
  // coverage to visible fragments of this very submesh, even for mixed faces.
  Pass {
   Name "LidShade"
   ColorMask RGB ZTest [_CBLidDepth] ZWrite Off Cull Off
   Blend DstColor SrcAlpha
   CGPROGRAM
   #include "UnityCG.cginc"
   #pragma target 3.5
   #pragma vertex LidVert
   #pragma fragment LidFrag
   float4x4 _CBLidToBind;
   float4 _CBLidA,_CBLidB,_CBLidShape,_CBLidTone,_CBLidBlend,_CBLidEnv,_CBLidExtra,_CBLidRegion;
   sampler2D _CBLidAtlas;
   struct OutLid {float4 pos:SV_POSITION;float3 eye:TEXCOORD0;float2 uv:TEXCOORD1;float2 mask:TEXCOORD2;};
   float _CBRestMode;
   OutLid LidVert(float4 v:POSITION,float2 uv:TEXCOORD0,float4 rest:TEXCOORD4,float4 fixedRest:COLOR){
    if(_CBRestMode==2)rest=fixedRest;
    OutLid o;
    o.pos=UnityObjectToClipPos(v);
    float3 b=mul(_CBLidToBind,mul(unity_ObjectToWorld,v)).xyz;
    float side=step(.5*(_CBLidA.x+_CBLidB.x),b.x);
    float4 rect=lerp(_CBLidA,_CBLidB,side);
    o.eye=float3((b.xy-rect.xy)/max(rect.zw,.00001),side);
    o.uv=uv;
    float iris=abs(rest.w-2)<.02?1:0;
    float white=abs(rest.w-4)<.02?1:0;
    o.mask=_CBLidRegion.x>2.5?float2(iris,white):(_CBLidRegion.x>1.5?float2(1,0):float2(0,1));
    return o;
   }
   half4 LidFrag(OutLid i):SV_Target{
    clip(max(i.mask.x,i.mask.y)-.995);
    float2 p=i.eye.xy;
    float shut=lerp(_CBLidRegion.y,_CBLidRegion.z,step(.5,i.eye.z));
    float open=1-smoothstep(.26,.96,shut);
    float iris=step(.99,i.mask.x);
    float2 ray=_CBLidEnv.xy;
    float key=_CBLidEnv.z, direct=_CBLidEnv.w;
    float response=_CBLidBlend.w;
    float top=1-2*_CBLidShape.x+_CBLidShape.w;
    top-=min(1.9,p.x*p.x)*_CBLidShape.z;
    top+=response*(-.28*ray.y*key+.12*ray.x*p.x*key+.13*direct);
    top-=shut*.72;
    float aa=max(.007,min(.24,.65*fwidth(p.y)));
    float blur=max(aa,_CBLidShape.y);
    float band=smoothstep(top-blur,top+blur,p.y);
    float border=1-smoothstep(1.22,1.69,abs(p.x));
    float socket=smoothstep(.30,1.05,p.y+.18*p.x*p.x);
    float lash=exp2(-abs(p.y-(top+.18))*8);
    float sphere=smoothstep(.36,1.24,length(p*float2(.83,.85)))*(.55-.24*dot(clamp(p,-1,1),ray)*key);
    float density=band*.79+_CBLidExtra.x*.22*socket+_CBLidExtra.z*.23*lash+_CBLidExtra.y*.24*sphere;
    float3 base=tex2D(_CBLidAtlas,i.uv).rgb;
    float shine=smoothstep(.58,.94,min(base.r,min(base.g,base.b)));
    float keep=1-_CBLidBlend.z*shine*lerp(.18,1.,iris);
    float gain=lerp(_CBLidBlend.y,_CBLidBlend.x,iris);
    float slope=lerp(1.,clamp(1+.27*key*ray.y-.28*direct,.64,1.24),response);
    float amount=saturate(density*gain*slope)*open*border*_CBLidTone.a*keep;
    // Bounded multiplicative finish. Never add a luminous term in darkness.
    float3 attenuation=min(.79,amount*(1-_CBLidTone.rgb));
    float edge=p.y+.72-.17*p.x*p.x-.14*shut;
    float wet=(1-smoothstep(.012+aa,.065+aa,abs(edge)))*(1-smoothstep(.42,1.24,abs(p.x)));
    float sparkle=exp2(-10*(p.x-ray.x*.6)*(p.x-ray.x*.6));
    float reflection=wet*(.025+.17*sparkle)*key*open*_CBLidExtra.w*lerp(1,.68,iris);
    return half4(.8-attenuation,.2+reflection);
   }
   ENDCG
  }
 }
}
