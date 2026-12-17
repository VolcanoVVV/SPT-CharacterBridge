Shader "Hidden/CharacterBridge/ActionCard" {
 Properties {
  _MainTex ("Albedo",2D)="white"{}
  _Tint ("Tint",Color)=(1,1,1,1)
  _Frame ("Frame",Vector)=(0,0,0,1)
  _White ("Silhouette",Float)=0
 }
 SubShader {
  Pass {
   Cull Off ZWrite On ZTest LEqual Blend Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 4.5
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float4 _Frame;
   half4 _Tint;
   half _White;
   struct Out { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 normal:TEXCOORD1; };
   struct Influence {float4 weights; uint4 ids;};
   StructuredBuffer<Influence> _Weights;
   StructuredBuffer<float4x4> _Bones;
   Out vert(appdata_base v,uint id:SV_VertexID){
    Out o;
    Influence b=_Weights[id];
    float4x4 skin=_Bones[b.ids.x]*b.weights.x+_Bones[b.ids.y]*b.weights.y+
                   _Bones[b.ids.z]*b.weights.z+_Bones[b.ids.w]*b.weights.w;
    float3 p=(mul(skin,v.vertex).xyz-_Frame.xyz)*_Frame.w;
    // Front of the exported character faces +Z. Output straight to the offscreen texture.
    o.pos=float4(-p.x,p.y,.5-p.z*.08,1);
    #if UNITY_UV_STARTS_AT_TOP
     o.pos.y=-o.pos.y;
    #endif
    #if defined(UNITY_REVERSED_Z)
     o.pos.z=1-o.pos.z;
    #endif
    o.uv=v.texcoord.xy;
    o.normal=mul((float3x3)skin,v.normal);
    return o;
   }
   half4 frag(Out i):SV_Target{
    half4 c=tex2D(_MainTex,i.uv)*_Tint;
    clip(c.a-.35);
    half l=saturate(dot(normalize(i.normal),half3(.41,.6,.68)));
    half3 color=c.rgb*(.68+.43*smoothstep(.12,.34,l));
    return half4(lerp(color,half3(1,1,1),_White),1);
   }
   ENDCG
  }
 }
}
