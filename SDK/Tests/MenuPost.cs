using UnityEngine;
[ExecuteAlways] public class MenuPost:MonoBehaviour{
 public int count,aa;
 void OnRenderImage(RenderTexture src,RenderTexture dst){
  count++;aa=src.antiAliasing;var old=RenderTexture.active;
  Graphics.Blit(src,dst);RenderTexture.active=old;
 }
}
