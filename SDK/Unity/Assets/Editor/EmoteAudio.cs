using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;
public static class EmoteAudio {
 public static void Include(string input,string folder,string catalog,List<string> paths,CharacterRecipe.LoopBinding[] bindings){
  var overrides=new Dictionary<int,string>();
  var lib=JsonUtility.FromJson<Library>(File.ReadAllText(catalog));
  if(lib.items==null)throw new InvalidDataException("Missing action catalog");
  foreach(var binding in bindings??Array.Empty<CharacterRecipe.LoopBinding>()){
   if(binding==null||!binding.audio)continue;
   if(!Array.Exists(lib.items,e=>e.id==binding.actionId)||overrides.ContainsKey(binding.actionId))
    throw new InvalidDataException("Unknown or repeated audio binding "+binding.actionId);
   var source=AssetDatabase.GetAssetPath(binding.audio);
   if(!source.StartsWith("Assets/",StringComparison.Ordinal)||source.StartsWith("Assets/Output/",StringComparison.Ordinal))
    throw new InvalidDataException("Select a source clip in Assets outside generated Output");
   overrides.Add(binding.actionId,source);
  }
  var added=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  bool hasAudio=false;
  foreach(var e in lib.items){
   if(overrides.TryGetValue(e.id,out var original))e.audio=Path.GetFileName(original);
   if(string.IsNullOrWhiteSpace(e.audio)){
    if(!string.IsNullOrWhiteSpace(e.intro))throw new InvalidDataException("Intro requires loop for "+e.name);
    continue;
   }
   e.audioHash=Import(e.audio,original,e.name);
   e.introHash=string.IsNullOrWhiteSpace(e.intro)?null:Import(e.intro,null,e.name);
  }
  string Import(string file,string original,string label){
   string hash;
   if(file!=Path.GetFileName(file)||file.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
      !(file.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)||file.EndsWith(".ogg",StringComparison.OrdinalIgnoreCase)))
    throw new InvalidDataException("Expected a WAV or OGG file name inside Audio for "+label);
   string src=original??Path.Combine(input,"Audio",file);
   if(!File.Exists(src))throw new FileNotFoundException("Missing audio for "+label,src);
   hasAudio=true;
   using(var sha=SHA256.Create())using(var stream=File.OpenRead(src))
    hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
   string path=folder+"/Sound_"+hash+Path.GetExtension(file).ToLowerInvariant();
   if(!added.Add(path))return hash;
   File.Copy(src,path,true);
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
   var importer=(AudioImporter)AssetImporter.GetAtPath(path);
   var settings=importer.defaultSampleSettings;
   settings.loadType=AudioClipLoadType.CompressedInMemory;
   settings.compressionFormat=AudioCompressionFormat.Vorbis;
   settings.quality=.84f;
   settings.sampleRateSetting=AudioSampleRateSetting.PreserveSampleRate;
   settings.preloadAudioData=false;
   importer.defaultSampleSettings=settings;
   importer.loadInBackground=true;
   importer.SaveAndReimport();
   if(!AssetDatabase.LoadAssetAtPath<AudioClip>(path))throw new InvalidDataException("Cannot import "+file);
   paths.Add(path);return hash;
  }
  if(hasAudio){
   File.WriteAllText(catalog,JsonUtility.ToJson(lib,true));
   AssetDatabase.ImportAsset(catalog,ImportAssetOptions.ForceSynchronousImport);
  }
 }
}
