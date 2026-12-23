// Editor-only stand-in for the host's opaque depth-writing dithered lens.
Shader "Transparent/DepthZwriteDithered" {
 Properties {
  _MainTex("Albedo", 2D)="white"{}
  _OpacityScale("Opacity", Float)=.8
  _Tinted("Tinted", Float)=1
  _Color("Tint", Color)=(.2,.8,.6,1)
 }
 SubShader {
  Pass { ZWrite On Color (0,0,0,1) }
 }
}
