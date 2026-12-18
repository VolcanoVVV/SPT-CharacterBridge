using System;
using UnityEngine;
using System.IO;
using System.Linq;
using com.volcano.characterbridge;

// Offscreen smoke test for the same wheel layout on a hidden desktop.
public sealed class WheelOutput:WheelPainter {
 protected override Matrix4x4 Matrix {get;set;}
 static Material paint;

 static int calls;
 public static void Check(string folder,WheelState demo,WheelState pages,Shader shader,Shader blurShader){
  var path=Environment.GetEnvironmentVariable("CB_WHEEL_BACKDROP");
  var bg=new Texture2D(128,128,TextureFormat.RGBA32,false,true);
  if(File.Exists(path))bg.LoadImage(File.ReadAllBytes(path));
  else{
   for(int x=0;x<128;x++)for(int y=0;y<128;y++)bg.SetPixel(x,y,(x+y)%2==0?Color.gray:Color.black);
   bg.Apply();
  }
  var scene=new RenderTexture(1920,1080,24);
  var go=new GameObject("Blur test");var cam=go.AddComponent<Camera>();cam.enabled=false;cam.cullingMask=0;
  cam.targetTexture=scene;cam.backgroundColor=Color.gray;cam.clearFlags=CameraClearFlags.SolidColor;
  using(var blur=new LibraryBlur(blurShader)){
   blur.Attach(cam);blur.Attach(cam);cam.Render();
   if(cam.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.AfterEverything).Length!=1)throw new Exception("Blur attach");
   float aspect=(float)bg.width/bg.height;
   var crop=new Vector2(1,Mathf.Min(1,aspect*1080f/1920));
   Graphics.Blit(bg,scene,crop,(Vector2.one-crop)*.5f);
   blur.Sample(scene);
   if(blur.Image.width!=960||blur.Image.height!=540||cam.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.AfterEverything).Length!=0)throw new Exception("Blur resolve");
   Image(folder,demo,shader,false,bg,null,"Wheel");
   Image(folder,demo,shader,false,bg,null,"Stop");
   Image(folder,demo,shader,true,bg,blur.Image,"Editor");
   Image(folder,pages,shader,true,bg,blur.Image,"Grid");
   blur.Clear();if(blur.Image)throw new Exception("Blur leak");
   Debug.Log("PF GAUSSIAN PASS 1920x1080 to 960x540, single camera hook, scaled source, release");
  }
  cam.targetTexture=null;scene.Release();UnityEngine.Object.Destroy(go);UnityEngine.Object.Destroy(scene);UnityEngine.Object.Destroy(bg);
 }
 public static void Image(string folder,WheelState wheel,Shader shader,bool edit,Texture scene,Texture blur,string title){
  const int w=1920,h=1080;
  var old=RenderTexture.active;
  var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
  var tex=new Texture2D(w,h,TextureFormat.RGB24,false,true);
  paint=new Material(shader);
  calls=0;
  using(var painter=new WheelOutput()){

   painter.Backdrop=blur;
   wheel.Show(0);if(edit)wheel.ToggleEdit(.1f);
   wheel.Size(w,h);
   wheel.Point(edit?wheel.Row(1).center:title=="Stop"?wheel.center:wheel.center+wheel.Direction(0)*200*wheel.scale,.2f,edit,edit);
   Graphics.SetRenderTarget(target);
   GL.PushMatrix();GL.LoadPixelMatrix(0,w,h,0);
   for(int pass=0;pass<3;pass++){
    GL.Clear(true,true,new Color(.13f,.205f,.29f,1));
    painter.Matrix=Matrix4x4.identity;painter.alpha=1;
    painter.Pic(scene,w/2,h/2,w,w*scene.height/(float)scene.width,Color.white);
    painter.Paint(wheel,.5f+pass*.05f,title=="Stop"?1:0,"N",w,h);
   }
   GL.PopMatrix();
   tex.ReadPixels(new Rect(0,0,w,h),0,0);tex.Apply();
   if(calls<60||tex.GetPixels32().Count(c=>c.g>180)<1000)throw new Exception("Wheel pixels");
   File.WriteAllBytes(Path.Combine(folder,"Research064",title+".png"),tex.EncodeToPNG());
   Debug.Log("PF WHEEL OFFSCREEN edit="+edit+" calls="+calls+" font="+painter.font.name);
  }
  RenderTexture.active=old;RenderTexture.ReleaseTemporary(target);
  UnityEngine.Object.Destroy(tex);UnityEngine.Object.Destroy(paint);
 }
 void Vert(float x,float y,Vector2 uv){
  GL.TexCoord(uv);GL.Vertex(Matrix.MultiplyPoint3x4(new Vector3(x,y,0)));
 }
 static void Begin(Texture tex,Color c,bool glyph=false){
  paint.SetFloat("_Glyph",glyph?1:0);
  paint.mainTexture=tex;paint.SetPass(0);GL.Begin(GL.QUADS);GL.Color(c);calls++;
 }
 protected override void Pic(Texture tex,float x,float y,float w,float h,Color color){
  var r=new Rect(x-w*.5f,y-h*.5f,w,h);color.a*=alpha;
  Begin(tex,color);Vert(r.x,r.y,Vector2.up);Vert(r.xMax,r.y,Vector2.one);
  Vert(r.xMax,r.yMax,Vector2.right);Vert(r.x,r.yMax,Vector2.zero);GL.End();
 }
 protected override void Text(string text,float x,float y,float w,float size,Color c,bool bold,TextAnchor a){
  c.a*=alpha;
  var style=bold?FontStyle.Bold:FontStyle.Normal;
  int n=(int)size;
  font.RequestCharactersInTexture(text,n,style);
  float width=0;
  foreach(char k in text)if(font.GetCharacterInfo(k,out var g,n,style))width+=g.advance;
  x-=a==TextAnchor.MiddleLeft?w/2:width/2;y+=size*.35f;
  Begin(font.material.mainTexture,c,true);
  foreach(char k in text){
   if(!font.GetCharacterInfo(k,out var g,n,style))continue;
   Vert(x+g.minX,y-g.maxY,g.uvTopLeft);Vert(x+g.maxX,y-g.maxY,g.uvTopRight);
   Vert(x+g.maxX,y-g.minY,g.uvBottomRight);Vert(x+g.minX,y-g.minY,g.uvBottomLeft);
   x+=g.advance;
  }
  GL.End();
 }
}