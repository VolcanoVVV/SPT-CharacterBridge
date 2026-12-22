using System;
using System.IO;

namespace CharacterBridge {
internal static class ConfigMigration {
 internal static bool CopyIfMissing(string current){
  if(File.Exists(current))return false;
  var directory=Path.GetDirectoryName(current);
  var previous=Path.Combine(directory,"volcano.characterbridge.cfg");
  if(!File.Exists(previous)||(File.GetAttributes(previous)&FileAttributes.ReparsePoint)!=0)return false;
  // Keep the old file intact for rollback and never replace newer settings.
  File.Copy(previous,current,overwrite:false);
  return true;
 }
}
}
