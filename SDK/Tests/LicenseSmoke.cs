// Copy to Assets/Editor in an isolated test project. Builds no model and uses no game files.
using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public static class LicenseSmoke {
 public static void Run(){
  var folder=Path.GetFullPath("../NoticeTest-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  var id="Smoke"+Guid.NewGuid().ToString("N").Substring(0,10);
  var mod="Volcano-"+id;
  var template="../ServerTemplates/"+id+"/"+mod+"/";
  Directory.CreateDirectory(template);
  File.WriteAllText(template+"bundles.json","{\"manifest\":[]}");
  File.WriteAllText(template+"empty.dll","placeholder");
  File.WriteAllText(template+"ReadMe.txt","Original attribution");
  File.WriteAllText(folder+"/model","mock model");
  File.WriteAllText(folder+"/action","mock action");
  PackExporter.StageRole(id,folder+"/model",folder+"/action");
  foreach(bool only in new[]{false,true}){
   string dest=folder+"/"+(only?"model":"full")+".zip";
   PackExporter.WriteZip(id,dest,only);
   CbReleaseNotices.Verify(dest,CbReleaseNotices.Read());
   using(var zip=ZipFile.OpenRead(dest)){
    if(zip.Entries.Count!=(only?16:17)||zip.GetEntry("SPT_Runtime/user/mods/"+mod+"/ReadMe.txt")==null)
     throw new InvalidDataException(dest);
   }
  }
  Debug.Log("NOTICES UNITY PASS "+folder);
 }
}
