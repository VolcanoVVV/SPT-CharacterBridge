using System;
using CharacterBridge;
using UnityEngine;
using UnityEditor;
using System.IO;

public static class InkDistanceRegression {
 static void Near(float a,float b,string label){
  if(!(Math.Abs(a-b)<.0002f))throw new InvalidDataException(label+" "+a+" vs "+b);
 }
 [MenuItem("CharacterBridge/检查工具/距离描边与预览隔离")]
 public static void Check(){
  using(var state=new Portrait.WavePreviewState()){
   var obj=new GameObject("LensCheck"){hideFlags=HideFlags.HideAndDontSave};
   string file=Path.GetTempFileName();
   try{
    var c=obj.AddComponent<Camera>();c.enabled=false;c.fieldOfView=60;
    float G(float z)=>Portrait.InkFactor(c,c.transform.TransformPoint(new Vector3(.55f,0,z)));
    void Read(string text){
     File.WriteAllText(file,"[渲染]\n"+text);
     CBWave25Preview.Read(file,"Check").ApplyLines();
    }
    Portrait.SetInkDistance(false);
    using(var replay=new Portrait.WavePreviewState()){
     Read("刘海透眼强度 = 0.1");
     // The close plateau ends at 4.5% of start. The square-root ramp
     // already applies at 20 cm with the default two-metre transition.
     Near(G(.08f),1.22f,"old config");Near(G(.2f),1.188071f,"close ramp");
     Near(G(2),1,"start");Near(G(7),.5f,"middle");Near(G(14),0,"end");
     c.transform.SetPositionAndRotation(new Vector3(26,31,47),Quaternion.Euler(19,35,-8));
     Near(G(7),.5f,"camera movement");
     for(int i=1;i<=300;i++)if(G(i*.05f)>G((i-1)*.05f)+.0001f)throw new Exception("nonmonotone");
     c.fieldOfView=2*Mathf.Atan(.5f*Mathf.Tan(30*Mathf.Deg2Rad))*Mathf.Rad2Deg;
     Near(G(14),.5f,"FOV");
     c.orthographic=true;c.orthographicSize=7/1.7320508f;
     Near(G(5),.5f,"ortho");Near(G(80),.5f,"ortho far");
     c.orthographic=false;c.fieldOfView=60;
     Read("近景描边倍率 = NaN\n描边渐细起点 = 5\n描边渐细终点 = 2\n远景描边倍率 = 0.35");
     Near(G(.1f),1.22f,"invalid input");Near(G(5),1,"config");Near(G(5.5f),.35f,"clamp");
     Read("描边随距离变化 = false");
     Near(G(30),1,"disabled");
     Portrait.SetInkDistance(true,1.8f);
    }
    Near(G(.1f),1,"scope");
   }finally{UnityEngine.Object.DestroyImmediate(obj);File.Delete(file);}
  }
  Debug.Log("EF43 CONFIG PASS");
 }
}
