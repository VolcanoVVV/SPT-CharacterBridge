using System;
using System.IO;
using UnityEngine;

// The face-paint owner and the scene-light receiver are orthogonal.
// Only opt-in Gen2 goes through this adapter. Dedicated EF and Z30/40 have separate compilers.
internal static class CBFacePriority {
 internal const string Game="Game",Wave="WaveOrShared",Shared="Shared";
 internal static string Owner(string game){
  switch(game){
   case "Genshin":case "Honkai3":case "StarRail":return Game;
   case "WutheringWaves":return Wave;
   default:return Shared;
  }
 }
 internal static int WavePart(string game,bool face,bool sclera,bool enabled,bool directional){
  if(!enabled)return 0;
  if(sclera)return 2;
  if(!face)return 0;
  string owner=Owner(game);
  return owner==Wave||(!directional&&owner==Shared)?1:0;
 }
 internal static void Validate(Material m,CBStyleProfile.Look look){
  string game=CBGameShader.Key(look);
  string owner=look.faceShadow2||look.nte3?Owner(game):"";
  if(m.GetTag("CBFaceProvider",false,"")!=owner||
     m.GetTag("CBFaceShadow",false,"")!=(owner==Wave||owner==Shared?"2":"")||
     (m.GetTag("CBNeverness",false,"")=="3")!=look.nte3||
     (owner!=""&&m.GetTag("CBGameShader",false,"")!=game))
   throw new InvalidDataException("脸影来源、游戏或版本与配方不符，请重新生成 Toon 与 Portrait。");
 }
 internal static string Dispatch(string src,string game,bool scene){
  const string common="#include \"Common.cginc\"";
  const string call="#if defined(CB_GAME_StarRail)";
  int route=src.IndexOf(call,StringComparison.Ordinal);
  int close=src.IndexOf("\n #endif\n}",Math.Max(0,route),StringComparison.Ordinal);
  if(!src.Contains(common)||route<0||close<0)throw new InvalidDataException("Face dispatch ABI");
  var owner=Owner(game);
  // Native games retain their own SDF, tone, lobes and projection. Do not even include the generic painter.
  if(owner==Game){
   if(!scene)return src;
   const string init="p.n=n;p.v=v;p.l=l;";
   if(!src.Contains(init))throw new InvalidDataException("Native face input ABI");
   return src.Replace(common,common+"\n#include \"Assets/Shared/FaceLightV1.cginc\"")
     .Replace(init,"if(_CBPart.x>.5 && _CBPaintMode.y<.5 && _CBFaceKeyV1.w>.5)l=CBFaceDirection(l);\n "+init);
  }
  string use=owner==Wave?"p.face>.5 && !CBWaveOwnsFace()":"p.face>.5";
  string extra=owner==Wave?"\nbool CBWaveOwnsFace(){return _CBWaveShape.x>.5 && _CBWaveShape.x<1.5 && _CBWaveShape.y>0 && max(_CBWaveAnchor.w,_CBFaceEyes.w)>.0001;}":"";
  string original=src.Substring(route,close-route).Replace("return CB2Game(","result=CB2Game(");
  return src.Substring(0,route).Replace(common,common+"\n#include \"Assets/Shared/FaceShadowV2.cginc\""+extra)
    +"float3 result=s.albedo; tone=1;\n UNITY_BRANCH if("+use+"){result=CBFaceShadowV2(s,p,tone);}\n else {\n "
    +original+"\n #endif\n }\n return result;"+src.Substring(close+"\n #endif".Length);
 }
}
