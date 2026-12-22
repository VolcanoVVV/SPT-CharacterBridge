using System;
using System.IO;
using System.Runtime.Loader;
using CharacterBridge;

static class SplitTests {
 public static void Main(){
  var game=Environment.GetEnvironmentVariable("CB_GAME")??throw new Exception("Set CB_GAME");
  AssemblyLoadContext.Default.Resolving+=(context,name)=>{
   if(name.Name=="Fika.Core")return context.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("CB_TEST_FIKA"));
   foreach(var folder in new[]{"EscapeFromTarkov_Data/Managed","BepInEx/core","BepInEx/plugins/spt"}){
    var file=Path.Combine(game,folder,name.Name+".dll");
    if(File.Exists(file))return context.LoadFromAssemblyPath(file);
   }
   return null;
  };
  InputTest.Main();
  var press=new WheelPress();
  for(int frame=0;frame<9;frame+=3){
   if(!press.Sample(110,true,true,frame))throw new Exception("cannot reopen");
   press.Begin(frame);
   if(press.Sample(110,true,true,frame)||!press.Pending||!WheelPress.Show(.5f,false))throw new Exception("duplicate");
   press.Consume();
   if(press.Sample(110,true,false,frame+1)||press.Pending)throw new Exception("repeated press");
   press.Sample(110,false,false,frame+2);
  }
  Console.WriteLine("WHEEL PASS re-arm after release");
#if WITH_FIKA
  PacketTest.Main();
#endif
 }
}
