namespace CharacterBridge {
internal static class OutfitPolicy {
 internal const int Worn=(1<<9)-1;
 internal static bool AllWorn(int mask)=>(mask&Worn)==Worn;
 internal static bool Hidden(bool all,bool worn,int index,bool selected)=>
  all||(worn?(Worn&(1<<index))!=0:selected);
}
}
