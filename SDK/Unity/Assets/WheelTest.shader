Shader "Hidden/WheelTest" {
Properties { _MainTex("Ink",2D)="white"{} }
SubShader { Pass {
 ZTest Always ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex; float _Glyph;
 struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 col:COLOR; };
 V vert(appdata_full i){V o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.texcoord.xy;o.col=i.color;return o;}
 float4 frag(V p):SV_Target{float4 c=tex2D(_MainTex,p.uv);return p.col*float4(lerp(c.rgb,1,_Glyph),c.a);}
 ENDCG
} }
}