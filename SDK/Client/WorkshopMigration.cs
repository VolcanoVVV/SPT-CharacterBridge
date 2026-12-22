using System;
using System.Globalization;
namespace CharacterBridge {
 internal static class WorkshopMigration {
  // Bind will load the existing new key. Never change its default to an old value.
  internal static float Value(string current,string previous,float fallback,float min,float max){
   if(current!=null||!float.TryParse(previous,NumberStyles.Float,CultureInfo.InvariantCulture,out float v)||
      float.IsInfinity(v)||float.IsNaN(v))return fallback;
   return Math.Max(min,Math.Min(max,v));
  }
 }
}
