using UnityEngine;
using System.IO;
using System;

public static class CBRestTests {
 static void Reject(Action fn){
  try{fn();}catch(InvalidDataException){return;}
  throw new Exception("RestV2 accepted invalid data");
 }
 public static void Run(){
  var m=new Mesh{vertices=new[]{Vector3.left,Vector3.up}};
  try{
   Reject(()=>CBRestStream.Bake(m));
   var data=new[]{new Vector4(-.07f,1.6f,.1f,2),new Vector4(.075f,1.58f,.1f,1)};
   m.SetUVs(4,data);
   m.colors=new[]{Color.blue,Color.red};Reject(()=>CBRestStream.Bake(m));
   if(m.colors[0]!=Color.blue)throw new Exception("Authored color lost");
   m.colors=null;CBRestStream.Bake(m);CBRestStream.Bake(m);
   m.colors32=m.colors32;Reject(()=>CBRestStream.Verify(m));
   m.colors=null;data[0].x=float.NaN;m.SetUVs(4,data);Reject(()=>CBRestStream.Bake(m));
   Reject(()=>CBRestStream.Adapt("Unknown.cginc","float4 rest:TEXCOORD4"));
   Debug.Log("REST STREAM PASS");
  }finally{UnityEngine.Object.DestroyImmediate(m);}
  CBGameShaderTests.RestMatrix();
 }
}
