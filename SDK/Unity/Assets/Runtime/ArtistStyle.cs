using System;
using UnityEngine;
namespace CharacterBridge {
[Serializable] public sealed class ArtistStyle {
#if !CB_IL2CPP
 [Range(.5f,1.5f)]
#endif
 public float gain=1;
#if !CB_IL2CPP
 [Range(0,1.3f)]
#endif
 public float hair=.85f,cloth=.8f,ornaments=.95f;
#if !CB_IL2CPP
 [Range(0,1)]
#endif
 public float tissue=.65f;
 [NonSerialized] public RoleSettings role;
 public bool blink=true,ambient=true;
#if !CB_IL2CPP
 [Range(.25f,60)]
#endif
 public float soakSeconds=4;
#if !CB_IL2CPP
 [Range(.25f,180)]
#endif
 public float drySeconds=20;
#if !CB_IL2CPP
 [Range(0,1)]
#endif
 public float rainThreshold=0;
#if !CB_IL2CPP
 [Range(.25f,3)]
#endif
 public float rainPower=1;
 public float Advance(float wet,float rain,float dt){
  float ratio=Mathf.Clamp01((rain-rainThreshold)/Mathf.Max(.001f,1-rainThreshold));
  var target=Mathf.Pow(ratio,rainPower);
  return Mathf.MoveTowards(wet,target,dt/Mathf.Max(.25f,target>wet?soakSeconds:drySeconds));
 }
 public void Validate(){
  if(!(gain>=.5f&&gain<=1.5f&&hair>=0&&hair<=1.3f&&cloth>=0&&cloth<=1.3f&&ornaments>=0&&ornaments<=1.3f&&tissue>=0&&tissue<=1&&soakSeconds>=.25f&&drySeconds>=.25f&&rainThreshold>=0&&rainThreshold<1&&rainPower>=.25f&&rainPower<=3))throw new Exception("Invalid character style");
 }
}
}
