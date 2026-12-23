Shader "CharacterBridge/Host" {
 Properties {
  [HideInInspector] _CBMmd ("PMX surface",Vector)=(0,1,.35,1)
  [HideInInspector] _CBTint ("PMX morph tint",Vector)=(1,1,1,1)
  [HideInInspector] _CBMmdWeather ("PMX weather",Float)=0
  [HideInInspector] _CBRainCull ("Cull",Float)=0
  [HideInInspector] _CBRainZWrite ("Depth",Float)=1
  [HideInInspector] _CBRainDst ("Destination",Float)=0
  _Region ("CharacterBridge slot",Float)=0
  _MainTex ("Lit", 2D)="white"{}
  _Shade ("Shade", 2D)="white"{}
  _Color ("Tint", Color)=(1,1,1,1)
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  Cull [_CBRainCull]
  Pass {
   ZWrite [_CBRainZWrite]
   Blend One [_CBRainDst]
   Tags {"LightMode"="ForwardBase"}
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #pragma only_renderers d3d11
   #pragma multi_compile_fwdbase
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   #include "Lighting.cginc"
   #include "AutoLight.cginc"
   sampler2D _MainTex,_Shade;
   #include "MmdSurface.cginc"
   half4 _Color;float _Region,_CBPortraitGlass;
   struct vary {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half3 n:TEXCOORD1;float3 wp:TEXCOORD2;SHADOW_COORDS(3) UNITY_FOG_COORDS(4)};
   vary vert(appdata_base v){
    vary o; o.pos=UnityObjectToClipPos(v.vertex);o.n=UnityObjectToWorldNormal(v.normal);
    o.uv=v.texcoord.xy;o.wp=mul(unity_ObjectToWorld,v.vertex).xyz;
    TRANSFER_SHADOW(o)
    UNITY_TRANSFER_FOG(o,o.pos);
    return o;
   }
   half4 frag(vary i):SV_Target{
    
    if(_CBMmd.x>=3 && _CBPortraitGlass>.5)discard;
    half3 n=normalize(i.n);
    half d=dot(n,normalize(UnityWorldSpaceLightDir(i.wp)+float3(0,.0001,0)));
    half shadow=SHADOW_ATTENUATION(i);
    half ramp=smoothstep(-.20,.15,d)*shadow;
    half3 base=lerp(tex2D(_Shade,i.uv).rgb,tex2D(_MainTex,i.uv).rgb,.20+.80*ramp);
    half3 ambient=max(ShadeSH9(half4(n,1)),half3(.05,.05,.06));
    half4 c=half4(base*_Color.rgb*min(1.28,ambient*.83+_LightColor0.rgb*(.15+.68*ramp)),1);
    UNITY_APPLY_FOG(i.fogCoord,c);
    CBMmdClip(i.uv);
    return c*CBMmdOpacity(i.uv,n,normalize(UnityWorldSpaceViewDir(i.wp)),1);
   }
   ENDCG
  }
  Pass {
   Name "ShadowCaster"
   Tags {"LightMode"="ShadowCaster"}
   ZWrite On
   CGPROGRAM
   #pragma vertex vs
   #pragma fragment ps
   #pragma multi_compile_shadowcaster
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   #include "MmdSurface.cginc"
   struct data { V2F_SHADOW_CASTER; float2 uv:TEXCOORD1; };
   data vs(appdata_base v) { data o; o.uv=v.texcoord.xy; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) return o; }
   float4 ps(data i):SV_Target { if(_CBMmd.x>=3)discard; CBMmdClip(i.uv); SHADOW_CASTER_FRAGMENT(i) }
   ENDCG
  }
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  Pass {
   Cull Off
   CGPROGRAM
   #pragma vertex vs
   #pragma fragment ps
   #include "UnityCG.cginc"
   struct pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
   sampler2D _MainTex; half4 _Color;float _Region;
   pixel vs(appdata_base v) {pixel o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord; return o;}
   half4 ps(pixel i):SV_Target {return half4(tex2D(_MainTex,i.uv).rgb*_Color.rgb,1);}
   ENDCG
  }
 }
 Fallback Off
}
