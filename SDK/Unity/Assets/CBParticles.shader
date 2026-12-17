Shader "Hidden/CharacterBridge/LocalParticles" {
 Properties {
  _StageColor("星点颜色", Color)=(1,1,1,1)
  _StageShape("半径大小速度", Vector)=(.12,.009,.4,0)
  _StageTime("时间", Float)=0
  _StageOpacity("强度", Float)=1
 }
 SubShader {
  Tags {"Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass {
   ZWrite Off ZTest LEqual Cull Off Blend One One ColorMask RGB
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float4 _StageShape,_StageColor;
   float _StageTime,_StageOpacity;
   struct Output{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float intensity:TEXCOORD1;};
   Output vert(float4 seed:POSITION,float2 corner:TEXCOORD0){
    float age=frac(seed.z+_StageTime*_StageShape.z*(.75+.5*seed.y));
    float angle=6.2831853*(seed.x+.24*age);
    float3 p=float3(cos(angle)*seed.y,age*2-1,sin(angle)*seed.y)*_StageShape.x;
    float4 view=mul(UNITY_MATRIX_MV,float4(p,1));
    Output o;o.uv=corner*2-1;
    view.xy+=o.uv*_StageShape.y*(.5+seed.x);
    o.pos=mul(UNITY_MATRIX_P,view);
    o.intensity=sin(age*3.14159265)*_StageOpacity;
    return o;
   }
   float4 frag(Output i):SV_Target{
    float2 d=abs(i.uv);
    float halo=exp2(-8*dot(d,d));
    float crossLight=exp2(-25*min(d.x,d.y))*saturate(1-max(d.x,d.y));
    return float4(_StageColor.rgb*i.intensity*(halo+.42*crossLight),0);
   }
   ENDCG
  }
 }
}
