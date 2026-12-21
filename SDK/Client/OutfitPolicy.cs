using System;
using System.Threading.Tasks;

namespace com.volcano.characterbridge {
internal static class OutfitPolicy {
 internal const int Worn=(1<<9)-1;
 internal static bool AllWorn(int mask)=>(mask&Worn)==Worn;
 internal static bool Hidden(bool all,bool worn,int index,bool selected)=>
  all||(worn?(Worn&(1<<index))!=0:selected);
 // WTT sends a plain string. Unknown replies must never count as successful writes.
 internal static bool HeadSaved(string response)=>response?.Trim()=="OK";
 // A head change and clothing save can use different backends. Never undo a
 // failed first step or write the old head into a different session.
 internal static async Task Commit(Func<Task> changeHead,Func<Task> saveClothes,
    Func<bool> valid,Func<bool> canUndo,Func<Task> undoHead){
  if(changeHead!=null)await changeHead();
  try{
   if(!valid())throw new InvalidOperationException("角色状态已改变");
   if(saveClothes!=null)await saveClothes();
  }catch{
   if(changeHead!=null&&canUndo())await undoHead();
   throw;
  }
 }
}
}
