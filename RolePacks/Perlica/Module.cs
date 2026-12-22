using System.Collections.Generic;
using UnityEngine;
namespace CharacterBridge {
public sealed class PerlicaModule : RoleModule {
 public override float MotionGain(MotionNode node)=>(node.bone.Contains("_L_")?-1:1)*(node.bone.EndsWith("_02")?.56f:1);
 public override Mesh PrepareMesh(Mesh source)=>PerlicaCoat.Tailor(source);
 public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> bones)=>PerlicaCloth.Create(rig,bones);
}
}
