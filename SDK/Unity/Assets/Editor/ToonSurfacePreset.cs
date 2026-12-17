using System;
using UnityEngine;
using UnityEditor;

[Serializable]
public sealed class SurfaceResponse {
 [Range(0,1.7f)] public float edge=1;
 [Range(0,2)] public float ink=1;
 [Range(.03f,.6f)] public float band=.245f;
 [Range(0,1)] public float contour=.18f;
 [Range(1,22)] public float fiberPower=7;
 [Range(0,2)] public float sheen=1;
 [Range(0,.6f)] public float wetDark=.155f;
 [Range(0,1)] public float wetSpec=.19f,wetRim=.06f;
 [Range(6,96)] public float glint=38;
 [Range(0,1)] public float filmSpec=.52f;
 [Range(0,1)] public float silk,threadDetail=.32f,tension;
 [Range(-1,1)] public float anisotropy=.70f;
 public bool impactDrops;
 [Range(.1f,2)] public float dropNormal=1;
 [Range(.1f,1.6f)] public float dropSeconds=.65f;
 [Range(0,1)] public float sideCoverage=.46f;
 public void Apply(Material m){
  if(m.HasProperty("_CBSilk"))m.SetVector("_CBSilk",new Vector4(silk,anisotropy,threadDetail,tension));
  if(m.HasProperty("_CBRainCap"))m.SetVector("_CBRainCap",new Vector4(impactDrops?1:0,dropNormal,dropSeconds,sideCoverage));
  m.SetFloat("_ToneEdge",edge);m.SetFloat("_ToneInk",ink);m.SetFloat("_Band",band);
  m.SetFloat("_FiberContour",contour);m.SetFloat("_FiberPower",fiberPower);m.SetFloat("_FiberShine",sheen);
  m.SetFloat("_RainTint",wetDark);m.SetFloat("_RainSpec",wetSpec);m.SetFloat("_RainRim",wetRim);
  m.SetFloat("_Glint",glint);m.SetFloat("_FilmSpec",filmSpec);
 }
}
[CreateAssetMenu(menuName="CharacterBridge/卡通材质预设")]
public sealed class ToonSurfacePreset:ScriptableObject {
 public SurfaceResponse values=new SurfaceResponse();
}
