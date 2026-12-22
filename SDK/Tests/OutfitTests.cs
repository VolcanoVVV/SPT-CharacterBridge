using System;
using System.Threading.Tasks;
using static CharacterBridge.OutfitPolicy;

static class OutfitTests {
 static void Check(bool ok){if(!ok)throw new Exception("Outfit test failed");}
 static void Main(){
  for(int mask=0;mask<4096;mask++){
   Check(AllWorn(mask)==((mask&511)==511));
   for(int i=0;i<12;i++){
    bool selected=(mask&(1<<i))!=0;
    Check(Hidden(true,true,i,selected)&&Hidden(true,false,i,selected));
    Check(Hidden(false,true,i,selected)==(i<9));
    Check(Hidden(false,false,i,selected)==selected);
   }
  }
  Console.WriteLine("PASS 4096 gear masks");
 }
}
