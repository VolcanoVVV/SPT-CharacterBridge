using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
// One small mesh per configured emitter. The shader expands the quads per camera.
// Nothing is instantiated, allocated or uploaded when an inactive action is sampled.
internal sealed class PmxParticles : IDisposable {
 readonly GameObject node;
 readonly Mesh mesh;
 readonly Material material;
 readonly MeshRenderer renderer;
 readonly PmxPerformance.Emitter spec;
 readonly SkinnedMeshRenderer skin;
 static readonly int Clock=Shader.PropertyToID("_StageTime");
 static readonly int Strength=Shader.PropertyToID("_StageOpacity");
 public PmxParticles(PmxPerformance.Emitter row,Shader shader,SkinnedMeshRenderer owner){
  spec=row;skin=owner;
  var parent=skin.bones.First(t=>t.name==spec.anchor);
  var v=new Vector3[row.count*4];var uv=new Vector2[v.Length];var tris=new int[row.count*6];
  var random=new System.Random(row.seed);
  for(int i=0;i<row.count;i++){
   var seed=new Vector3((float)random.NextDouble(),(float)random.NextDouble(),(float)random.NextDouble());
   for(int j=0;j<4;j++){v[i*4+j]=seed;uv[i*4+j]=new Vector2(j%2,j/2);}
   int a=4*i,k=6*i;tris[k]=a;tris[k+1]=a+1;tris[k+2]=a+2;tris[k+3]=a+2;tris[k+4]=a+1;tris[k+5]=a+3;
  }
  mesh=new Mesh{name="CB particles",hideFlags=HideFlags.HideAndDontSave,vertices=v,uv=uv,triangles=tris};
  mesh.bounds=new Bounds(Vector3.zero,Vector3.one*(4*row.radius+4*row.size+.1f));
  mesh.UploadMeshData(true);
  material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  material.SetColor("_StageColor",new Color(row.color[0],row.color[1],row.color[2],1));
  material.SetVector("_StageShape",new Vector4(row.radius,row.size,row.speed,0));
  node=new GameObject("CB local particles"){hideFlags=HideFlags.HideAndDontSave,layer=owner.gameObject.layer};
  node.transform.SetParent(parent,false);
  node.transform.localPosition=new Vector3(row.offset[0],row.offset[1],row.offset[2]);
  node.AddComponent<MeshFilter>().sharedMesh=mesh;
  renderer=node.AddComponent<MeshRenderer>();renderer.enabled=false;
  renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
  renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
  renderer.sharedMaterial=material;
 }
 public void Hide(){if(renderer)renderer.enabled=false;}
 public void Sample(int action,float clock,float elapsed,float gain){
  if(!renderer)return;
  bool visible=(spec.action<0||spec.action==action)&&gain>.001f&&skin.enabled&&!skin.forceRenderingOff&&skin.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
  renderer.enabled=visible;
  if(!visible)return;
  node.layer=skin.gameObject.layer;
  material.SetFloat(Clock,spec.action>0?elapsed:clock);
  material.SetFloat(Strength,gain);
 }
 static void Free(Object o){if(!o)return;if(Application.isPlaying)Object.Destroy(o);else Object.DestroyImmediate(o);}
 public void Dispose(){Hide();Free(node);Free(material);Free(mesh);}
}
}
