using System;
using System.Linq;
using System.IO;
using CharacterBridge;
using CharacterBridge.API;

static void Check(bool condition,string reason){if(!condition)throw new Exception(reason);}
AuthoringTests.Run();
int notified=0,unloaded=0,errors=0;
float current=1;
Workshop.Report=_=>errors++;
Workshop.Loaded+=_=>throw new Exception("test only");
Workshop.Loaded+=_=>notified++;
Workshop.Unloaded+=_=>unloaded++;
var keys=new[]{"strength"};
var role=new RoleInfo("Example","One","1.0.0",1,2,keys);
keys[0]="changed";
Workshop.Attach(role,k=>k=="strength"?current:null,(k,v)=>{
 if(k!="strength"||v<0||v>2)return false;current=v;return true;
});
Check(notified==1&&errors==1&&Workshop.ListRoles().Single().Controls.Single()=="strength","listener isolation");
Check(Workshop.TryWrite("example","strength",1.3f)&&Workshop.TryRead("Example","strength",out float result)&&result==1.3f,"control");
Check(!Workshop.TryWrite("Example","strength",float.NaN)&&!Workshop.TryWrite("Example","strength",3f)&&!Workshop.TryWrite("Other","strength",1f),"invalid input");
Workshop.Clear();
Check(!Workshop.TryRead("Example","strength",out _)&&unloaded==1,"lifetime");
float M(string newer,string older)=>WorkshopMigration.Value(newer,older,.3f,0,2);
Check(M(null,"1.25")==1.25f&&M(null,"-3")==0&&M(null,"9")==2,"legacy");
Check(M("0.6","1.25")==.3f&&M(null,"NaN")==.3f&&M(null,"!")==.3f,"stable wins or invalid");
Console.WriteLine("API and migration PASS");

var actor=new Actor("Example",1,false);
int bad=0,seen=0;
using var broken=Foundation.OnBone("Example",(Actor a,ref BonePose b)=>{bad++;b.X=float.NaN;});
using var valid=Foundation.OnBone("example",(Actor a,ref BonePose b)=>{seen++;b.Y=3;});
var bone=new BonePose("neck");
Check(!Foundation.Pose(new Actor("Other",2,false),ref bone),"role isolation");
Check(Foundation.Pose(actor,ref bone)&&bone.X==0&&bone.Y==3,"candidate rollback");
Check(Foundation.Pose(actor,ref bone)&&bad==1&&seen==2,"quarantine");
valid.Dispose();Check(!Foundation.HasBones("Example"),"remove");
var ik=new LimbGoal("palm",true,.4f);
using var reach=Foundation.OnIK("Example",(Actor a,ref LimbGoal b)=>b.X=2);
Check(!Foundation.IK(actor,ref ik)&&ik.X==0&&ik.Weight==.4f,"reach clamp");
using var brokenPhysics=Foundation.OnPhysics("Example",(Actor a,ref Dynamics b)=>throw new Exception());
var dyn=new Dynamics(.01f,false,5,1,1,1);
using(var example=new FoundationExample()){
 Foundation.Controls["Example/Example.Frequency"].Apply(1.4f);
 Check(Foundation.Simulate(actor,ref dyn)&&dyn.FrequencyScale==1.4f,"physics");
 Foundation.Controls["Example/Example.Enabled"].Apply(false);
 dyn.FrequencyScale=1;
 Check(Foundation.Simulate(actor,ref dyn)&&dyn.FrequencyScale==1,"toggle");
}
Check(Foundation.Controls.Count==0&&!Foundation.HasPhysics(actor.Id),"release");
var spring=new SpringTip("hair",.01f,.2f,0,.2f,0,0,.2f,0,0,0,0);
using var failSpring=Foundation.OnSpring(actor.Id,(Actor a,ref SpringTip x)=>x.Vx=float.PositiveInfinity);
using var solve=Foundation.OnSpring(actor.Id,(Actor a,ref SpringTip x)=>x.X=.03f);
Check(Foundation.SolveSpring(actor,ref spring)&&spring.Vx==0&&spring.X==.03f,"custom solver");
var exp=new Expression("smile",0);
using var smile=Foundation.OnExpression(actor.Id,(Actor a,ref Expression x)=>x.Weight=.6f);
Check(Foundation.Morph(actor,ref exp)&&exp.Weight==.6f,"expression");
var voice=new Vowels();
using var lip=Foundation.OnVowels(actor.Id,(Actor a,ref Vowels x)=>x.A=.5f);
Check(Foundation.Voice(actor,ref voice)&&voice.A==.5f,"visemes");
var events="";
using var play=Foundation.OnPlayback(actor.Id,(a,p)=>events+=p.Stage.ToString());
int prev=0;
foreach(int action in new[]{0,1,1,2,0,0})Foundation.Advance(actor,ref prev,action,0);
Check(events=="StartedPlayingStoppedStartedStopped","playback");
string[] options={"一","二"};
using var selection=Foundation.Choice(actor.Id,"test","测试","选项",options,"一",x=>throw new Exception());
options[1]="三";
Check(Foundation.Controls["example/test"].Choices[1]=="二","immutable options");
bool refused=false;
try{Foundation.Toggle("Example","TEST","测试","开关",false,_=>{});}catch(InvalidOperationException){refused=true;}
Check(refused,"duplicate");
Foundation.Controls["example/test"].Apply("二");
Check(Foundation.Controls.Count==0,"remove bad control");
var retry=new RetryFiles();
string file=System.IO.Path.GetTempFileName();
try{
 Check(!retry.Probe("a",file,1,0),"empty");
 System.IO.File.WriteAllText(file,"1");
 Check(retry.Probe("a",file,1,1)&&!retry.Probe("a",file,1,2)&&retry.Probe("a",file,1,7)&&!retry.Probe("a",file,1,14),"backoff");
 Check(retry.Probe("a",file,2,15),"crc");
 System.IO.File.WriteAllText(file,"22");
 Check(retry.Probe("a",file,2,16),"change");
 retry.Loaded("a");Check(retry.Count==0,"cache release");
}finally{System.IO.File.Delete(file);}
Console.WriteLine("FOUNDATION PASS");

var cold=Climate.Sample(true,true,true,.8f,.012f,.7f,-8,4,2,.5f,1);
var warm=Climate.Sample(true,true,false,.8f,.0013f,.2f,20,4,2,1,1);
Check(cold.Snow==.8f&&cold.Rain==0&&warm.Rain==.8f&&warm.Snow==0,"precipitation state");
Check(Climate.Advance(0,cold,1,60)==0&&Climate.Advance(0,warm,0,60)==0,"shelter or warm");
Check(Climate.Advance(.4f,default,0,1)==.4f,"missing weather");
var none=Climate.Sample(false,false,false,1,1,1,1,1,1,-1,0);
Check(!none.Weather&&!none.DaylightKnown&&none.Fog==0&&none.Terrain==0&&none.Rain==0,"availability");
var corrupt=Climate.Sample(true,true,true,float.NaN,float.PositiveInfinity,-1,float.NaN,float.NaN,0,2,1);
Check(corrupt.Fog==0&&corrupt.WindX==0&&corrupt.Snow==0&&corrupt.Temperature==10,"bad input");
float total=Climate.Advance(0,cold,0,30);
Check(total>.6f&&Math.Abs(Climate.Advance(total,warm,0,10)-total*Math.Exp(-.1772*10))<1e-5&&Climate.Advance(total,cold,1,1)<total,"accumulate and melt");
foreach(int fps in new[]{30,60,120}){
 var history=new SnowHistory();
 float sample=0;
 for(int frame=0;frame<=30*fps;frame++){
  float now=(float)frame/fps;
  sample=history.Step(cold,0,now,frame);
  Check(history.Step(cold,1,now+.003f,frame)==sample,"duplicate camera");
 }
 Check(Math.Abs(total-sample)<.0001f,"time independence");
 var switched=cold;switched.Epoch=2;
 Check(history.Step(switched,0,31,10000)==0,"world change");
}
float prior=0;
for(int i=0;i<=200;i++){
 float haze=Climate.FogMix(.012f,i,0,1);
 Check(haze>=prior&&haze<=.82f,"monotonic haze");prior=haze;
}
Check(Climate.FogMix(.012f,50,0,1)>.3f&&Climate.FogMix(.0013f,50,0,1)<.07f&&
 Climate.FogMix(.012f,50,1,1)<.05f&&Climate.FogMix(.012f,50,0,0)==0,"fog range");
Check(Climate.DistanceMix(15,15,65)==0&&Climate.DistanceMix(40,15,65)==.5f&&Climate.DistanceMix(65,15,65)==1,"distance");
var input=new EnvironmentFrame(2,true,true,true,true,true,5,1,1,.4f,.012f,0,1,1,-5,0,0);
var answer=new EnvironmentResponse(input,.4f,.5f,.7f);
using(var badWeather=Foundation.OnEnvironment("Example",(Actor a,ref EnvironmentResponse v)=>v.FogMix=float.NaN))
using(var weatherExample=new WeatherExample("Example")){
 Check(!Foundation.Respond(new Actor("Other",3,false),ref answer),"weather scope");
 Check(Foundation.Respond(actor,ref answer)&&answer.FogMix==.3f&&answer.FarMix==0&&answer.SnowCover==.56f,"weather fallback");
}
Check(!Foundation.ObservesEnvironment(actor.Id),"weather release");
Console.WriteLine("ENVIRONMENT PASS 30 60 120");

// Use a private fixture, never a real BepInEx config directory.
var temp=Directory.CreateTempSubdirectory("bridge-config-");
var oldFile=Path.Combine(temp.FullName,"volcano.characterbridge.cfg");
var newFile=Path.Combine(temp.FullName,"com.volcano.characterbridge.cfg");
try{
 Check(!ConfigMigration.CopyIfMissing(newFile),"fresh installation");
 File.WriteAllText(oldFile,"[Workshop]\nmode = legacy\n");
 Check(ConfigMigration.CopyIfMissing(newFile),"first upgrade");
 Check(File.ReadAllBytes(oldFile).SequenceEqual(File.ReadAllBytes(newFile)),"preserve config");
 File.WriteAllText(newFile,"current");
 Check(!ConfigMigration.CopyIfMissing(newFile)&&File.ReadAllText(newFile)=="current","prefer current");
 Check(File.ReadAllText(oldFile).Contains("legacy"),"rollback copy");
 Console.WriteLine("CONFIG GUID MIGRATION PASS");
}finally{
 File.Delete(newFile);
 File.Delete(oldFile);
 temp.Delete();
}
