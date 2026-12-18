using UnityEngine;
namespace com.volcano.characterbridge {
public sealed partial class Portrait {
 public EyeLight EyeSample(SkinnedMeshRenderer skin){
  return skin&&tracked.TryGetValue(skin,out var entry)&&entry.scene!=null?entry.scene.optic:EyeLight.Studio;
 }
 // Reuse the existing per-surface light shortlist, cone tests and sunlight
 // occlusion. No scene searches, screen readbacks or changes to sensor passes.
 static EyeLight SampleEyes(Surface s,Camera cam,Vector3 key,float level,Color tint,float beam){
  var right=s.head?s.head.TransformDirection(s.headRight).normalized:s.skin.transform.right;
  var up=s.head?s.head.TransformDirection(s.headUp).normalized:s.skin.transform.up;
  var forward=Vector3.Cross(right,up).normalized;
  var origin=s.head?s.head.position:s.skin.bounds.center;
  var view=cam.orthographic?-cam.transform.forward:(cam.transform.position-origin).normalized;
  float front=Mathf.Clamp01(Vector3.Dot(forward,key));
  var half=(key+view).normalized;
  float peak=Mathf.Max(.001f,tint.maxColorComponent);
  return new EyeLight{
    level=Mathf.Clamp01(level*(.65f+.35f*front)),beam=Mathf.Clamp01(beam*front),
    view=Vector2.ClampMagnitude(new Vector2(Vector3.Dot(view,right),Vector3.Dot(view,up)),1f),
    direction=new Vector2(Vector3.Dot(half,right),Vector3.Dot(half,up)),
    color=peak>.01f?tint/peak:Color.white};
 }
}
}
