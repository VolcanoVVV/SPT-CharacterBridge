using System;
using System.Threading.Tasks;
using static com.volcano.characterbridge.OutfitPolicy;

static class OutfitTests {
 static void Check(bool ok){if(!ok)throw new Exception("Outfit test failed");}
 static async Task Main(){
  foreach(string bad in new[]{null,"","FAILED","false","<html>","{}","error","NOT OK"})Check(!HeadSaved(bad));
  Check(HeadSaved(" OK\r\n"));
  for(int mask=0;mask<4096;mask++){
   Check(AllWorn(mask)==((mask&511)==511));
   for(int i=0;i<12;i++){
    bool selected=(mask&(1<<i))!=0;
    Check(Hidden(true,true,i,selected)&&Hidden(true,false,i,selected));
    Check(Hidden(false,true,i,selected)==(i<9));
    Check(Hidden(false,false,i,selected)==selected);
   }
  }
  for(int i=0;i<64;i++){
   bool head=(i&1)!=0,clothes=(i&2)!=0,valid=(i&4)!=0,same=(i&8)!=0,
        rejected=(i&16)!=0,failed=(i&32)!=0;
   string calls="";
   async Task Call(string verb,bool fail){
    await Task.Yield();calls+=verb;
    if(fail)throw new InvalidOperationException();
   }
   bool success=false;
   try{
    await Commit(head?()=>Call("H",rejected):null,clothes?()=>Call("C",failed):null,
     ()=>valid,()=>same,()=>Call("U",false));
    success=true;
   }catch(InvalidOperationException){}
   bool firstOk=!head||!rejected;
   Check(success==(firstOk&&valid&&(!clothes||!failed)));
   Check(calls==(head?"H":"")+(firstOk&&valid&&clothes?"C":"")+
    (head&&firstOk&&!success&&same?"U":""));
  }
  Console.WriteLine("PASS 4096 gear masks, 64 save paths, WTT response validation");
 }
}
