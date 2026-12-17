using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using Part=CBStyleProfile.Part;
using Slot=CBStyleProfile.Slot;
using Layout=CBStyleProfile.Layout;

public static class CBTextureMatch {
 public static Part Classify(string name){
  name=Regex.Replace((name??"").ToLowerInvariant(),@"^m[0-9]+_","");
  if(Regex.IsMatch(name,@"^(目(白|影|光|hl)?|眉(毛)?|睫眉|睫毛|まつげ|まゆ|眉睫)$"))return Part.Eye;
  if(Regex.IsMatch(name,@"^(面|面部|顔|口内|口腔|齿|歯|表情)$"))return Part.Face;
  if(Regex.IsMatch(name,"eye|iris|pupil|瞳|眼"))return Part.Eye;
  if(Regex.IsMatch(name,"hair|bang|fringe|髪|发|髮|^尾$|^tail$"))return Part.Hair;
  if(Regex.IsMatch(name,"^glint$|^bai$|^eyehi$"))return Part.Eye;
  if(Regex.IsMatch(name,"face|顔|脸|臉"))return Part.Face;
  if(Regex.IsMatch(name,"skin|肌|皮肤|素体"))return Part.Skin;
  if(Regex.IsMatch(name,"metal|steel|金属|金屬"))return Part.Metal;
  return Part.Cloth;
 }
 static string Stem(string name){
  var s=Regex.Replace(name.ToLowerInvariant(),@"^(?:(?:m\d+|mi|mat|tex|t|m|material)[\s_.-]+)+","");
  return Regex.Replace(s,@"[\s_.\-()]","");
 }
 static readonly Regex Suffix=new Regex(@"^(.*?)(?:[\s_.-]+(d|n|e|s|bc|al|cs|ao)|[\s_.-]*(basecolor|basecolour|diffuse|albedo|color|normalmap|normaldx|normalgl|normal|nrm|shade|shadow|ink|outline|orm|rma|maskmap|lightmap|occlusion|emission|emissive|ramp|底色|漫反射|法线|阴影|描边|自发光))$",RegexOptions.IgnoreCase);
 class Candidate {
  public string stem,kind;
  public Texture2D tex;
  public Layout layout;
  public bool positive;
  public Candidate(Texture2D texture){
   tex=texture;
   // Require a delimiter or a complete common stem for short channel suffixes.
   var aux=Regex.Match(tex.name,@"^(.*?)[_. -]+(hn|p|sdf)$|^(hair|cloth|skin|tail|body|face)(hn|p|sdf|n|e)$",RegexOptions.IgnoreCase);
   if(aux.Success){
    stem=Stem(aux.Groups[1].Value+aux.Groups[3].Value);
    var code=(aux.Groups[2].Value+aux.Groups[4].Value).ToLowerInvariant();
    if(code=="hn"||code=="n"){kind="normal";return;}
    if(code=="e"){kind="emission";return;}
    kind="packed";
    if(code=="sdf")layout=Layout.FaceSDF;
    else if(Regex.IsMatch(stem,"hair|bang|fringe|髪|发|髮"))layout=Layout.HairP;
    else if(Regex.IsMatch(stem,"cloth|outfit|garment|服装|衣服"))layout=Layout.Mask;
    else kind="unknown";
    return;
   }
   var match=Suffix.Match(tex.name);
   stem=Stem(match.Success?match.Groups[1].Value:tex.name);
   string tag=(match.Groups[2].Value+match.Groups[3].Value).ToLowerInvariant();
   switch(tag){
    case "normalgl":positive=true;goto case "n";
    case "n":case "normal":case "normaldx":case "normalmap":case "nrm":case "法线":kind="normal";break;
    case "cs":case "shade":case "shadow":case "阴影":kind="shade";break;
    case "ink":case "outline":case "描边":kind="ink";break;
    case "orm":kind="packed";layout=Layout.ORM;break;
    case "rma":kind="packed";layout=Layout.RMA;break;
    case "maskmap":kind="packed";layout=Layout.Mask;break;
    case "ao":case "occlusion":kind="packed";layout=Layout.AO;break;
    case "e":case "emission":case "emissive":case "自发光":kind="emission";break;
    case "ramp":kind="ramp";break;
    case "s":case "lightmap":kind="unknown";break;
    default:kind="color";break;
   }
  }
 }
 public static Texture2D[] Find(DefaultAsset folder){
  if(!folder)return Array.Empty<Texture2D>();
  string path=AssetDatabase.GetAssetPath(folder);
  if(!AssetDatabase.IsValidFolder(path)||!path.StartsWith("Assets/"))throw new InvalidDataException("请选择 Assets 下的角色贴图文件夹");
  return AssetDatabase.FindAssets("t:Texture2D",new[]{path}).Select(AssetDatabase.GUIDToAssetPath)
   .OrderBy(x=>x,StringComparer.Ordinal).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(t=>t).ToArray();
 }
 static Texture2D Get(Material m,params string[] keys){
  if(m)foreach(string key in keys)if(m.HasProperty(key)&&m.GetTexture(key) is Texture2D t&&AssetDatabase.Contains(t))return t;
  return null;
 }
 public static Slot[] Scan(string[] names,Material[] materials,Texture2D[] textures,bool original){
  var candidates=textures.Where(t=>t).Distinct().Select(t=>new Candidate(t)).ToArray();
  return names.Select((name,i)=>{
   Material m=materials?[i];
   var result=new Slot{name=name,note=""};
   var color=Get(m,"_BaseMap","_BaseColorMap","_MainTex");
   string key=Stem(name),alt=color?new Candidate(color).stem:"";
   Candidate Best(string kind){
    int Score(Candidate c){
     if(c.kind!=kind||c.stem.Length==0)return 0;
     if(c.stem==key)return 100;
     if(c.stem==alt)return 90;
     if(c.stem.Length>=4&&key.EndsWith(c.stem,StringComparison.Ordinal))return 60;
     if(key.Length>=4&&c.stem.EndsWith(key,StringComparison.Ordinal))return 50;
     return 0;
    }
    var picks=candidates.Where(c=>Score(c)>0).OrderByDescending(Score).ToArray();
    if(picks.Length==0)return null;
    if(picks.Length>1&&Score(picks[0])==Score(picks[1])){
     result.note+=kind+" 存在多个匹配，请手选。 ";return null;
    }
    return picks[0];
   }
   // In recipe mode empty fields mean inherit BuildBridge / PMX / manual bindings.
   result.color=original?color:null;
   if(!result.color){
    var found=Best("color")?.tex;
    if(found!=color)result.color=found;
   }
   if(original)result.shade=Get(m,"_Shade","_ShadeMap");
   if(!result.shade){
    var found=Best("shade")?.tex;
    if(found!=Get(m,"_Shade"))result.shade=found;
   }
   var normal=Best("normal");
   if(original)result.normal=Get(m,"_NormalXY","_BumpMap","_NormalMap");
   if(!result.normal&&normal?.tex!=Get(m,"_NormalXY"))result.normal=normal?.tex;
   result.positiveY=result.normal&&(result.normal==normal?.tex?normal.positive:result.normal==Get(m,"_BumpMap"));
   result.ink=(original?Get(m,"_Ink"):null)??Best("ink")?.tex;
   result.emission=Get(m,"_EmissionMap")??Best("emission")?.tex;
   result.ramp=Best("ramp")?.tex;
   var mask=Best("packed");
   if(mask!=null){result.layout=mask.layout;result.packed=mask.tex;}
   else if(Best("unknown")!=null)result.note+="LightMap / S 通道定义不确定，未自动套用。 ";
   if(!color&&!result.color)result.note+="未找到底色，保留原材质颜色。";
   return result;
  }).ToArray();
 }
}
