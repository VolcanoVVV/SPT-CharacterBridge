#if UNITY_EDITOR
using UnityEngine;
using CharacterBridge;
[ExecuteAlways]
public class OrbitWitness:MonoBehaviour {
 public Vector3 preCull,preRender,image;
 public int images;
 public static bool Stage(DanceOrbit orbit,Camera cam,Vector3 pivot,float dt,float weight,int mask=0)=>orbit.Stage(cam,pivot,mask,dt,weight,1);
 void OnPreCull(){preCull=transform.position;}
 void OnPreRender(){preRender=transform.position;}
 void OnRenderImage(RenderTexture src,RenderTexture dst){images++;image=transform.position;Graphics.Blit(src,dst);}
}
#endif
