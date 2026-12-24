using Path=System.IO.Path;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using SPTarkov.Server.Core.Loaders;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using SPTarkov.Server.Core.Models.Spt.Tables;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SemanticVersioning;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Common;
namespace CharacterBridge.Server;
public record Metadata : IModMetadata {
    public string ModGuid {get;init;} = "com.volcano.characterbridge.server";
    public string Name {get;init;} = "Volcano-CharacterBridge Server";
    public string Author {get;init;} = "Volcano";
    public Version Version {get;init;} = new("2.0.0");
    public Range SptVersion {get;init;} = new("~5.0.0");
    public string License {get;init;} = "GPL-3.0-only";
    public Dictionary<string, Range>? ModDependencies {get;init;} = new();
    public string? Url {get;init;}
    public List<string>? Contributors {get;init;}
    public List<string>? Incompatibilities {get;init;}
    public bool HasPrepatcher {get;init;}
}

// Data-only role packages never select or load managed assemblies.
[Injectable(InjectionType.Transient, OnLoadOrder.SaveCallbacks - 1)]
public sealed class Registration(LocaleTable locales,TemplateTable templates,
 TradersTable traders,BundleLoader loader) : IOnLoad {
 static readonly Regex BundleKeyPattern=new(@"\A[a-z0-9_]+(/[a-z0-9_]+)+\.bundle\z",RegexOptions.CultureInvariant);
 static void Require(bool condition,string detail){
  if(!condition)throw new InvalidDataException(detail);
 }
 static void Plain(string path){
  Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"linked input");
 }
 static JsonDocument Read(string file){
  Plain(file);
  Require(new FileInfo(file).Length<=1048576,"metadata too large");
  return JsonDocument.Parse(File.ReadAllBytes(file),new JsonDocumentOptions{MaxDepth=24});
 }
 static string Field(JsonElement item,string key)=>item.GetProperty(key).GetString()??throw new InvalidDataException(key);
 static string Data(string dir,string kind,string id){
  var folder=Path.Combine(dir,"db",kind);Plain(folder);
  var file=Directory.EnumerateFileSystemEntries(folder).Single();
  Require(Path.GetFileName(file)==id.ToLowerInvariant()+".json","unexpected db entry");
  return file;
 }
 static string CheckDb(string dir,string id,string host){
  Plain(Path.Combine(dir,"db"));
  using var heads=Read(Data(dir,"CustomHeads",id));
  var head=heads.RootElement.EnumerateObject().Single();
  Require(Regex.IsMatch(head.Name,@"\A[0-9a-f]{23}0\z")&&Field(head.Value,"path")==host+"head.bundle","head");
  string prefix=head.Name[..23];
  using var clothes=Read(Data(dir,"CustomClothing",id));
  var parts=clothes.RootElement.EnumerateArray().ToArray();
  Require(parts.Length==2,"two outfit parts required");
  var top=parts.Single(x=>Field(x,"type")=="top");
  var bottom=parts.Single(x=>Field(x,"type")=="bottom");
  foreach(var part in parts)Require(Field(part,"traderId")=="5ac3b934156ae10c4430e83c","trader");
  Require(Field(top,"suiteId")==prefix+"1"&&Field(top,"outfitId")==prefix+"2"&&
   Field(top,"topId")==prefix+"3"&&Field(top,"handsId")==prefix+"4"&&
   Field(bottom,"suiteId")==prefix+"5"&&Field(bottom,"outfitId")==prefix+"6"&&Field(bottom,"bottomId")==prefix+"7","record ids");
  Require(Field(top,"topBundlePath")==host+"top.bundle"&&Field(top,"handsBundlePath")==host+"hands.bundle"&&
   Field(bottom,"bottomBundlePath")==host+"bottom.bundle","host paths");
  return prefix;
 }
 internal sealed class Catalog {
  public List<CustomizationItem> Items=new();
  public List<Suit> Offers=new();
  public Dictionary<string,string> Labels=new();
  public Dictionary<string,Dictionary<string,string>> Text=new();
 }
 internal static Catalog Plan(string dir,string id,string prefix){
  using var heads=Read(Data(dir,"CustomHeads",id));
  using var outfits=Read(Data(dir,"CustomClothing",id));
  var head=heads.RootElement.EnumerateObject().Single().Value;
  var parts=outfits.RootElement.EnumerateArray().ToArray();
  var upper=parts.Single(x=>Field(x,"type")=="top");
  var lower=parts.Single(x=>Field(x,"type")=="bottom");
  var r=new Catalog();
  var sides=head.GetProperty("side").EnumerateArray().Select(x=>x.GetString()!).ToList();
  Require(sides.Count>0&&sides.All(x=>x=="Usec"||x=="Bear")&&
   parts.All(p=>sides.Order().SequenceEqual(p.GetProperty("side").EnumerateArray().Select(x=>x.GetString()!).Order())),"inconsistent PMC sides");
  foreach(var loc in head.GetProperty("locales").EnumerateObject()){
   var lang=loc.Name;
   if(!parts.All(p=>p.GetProperty("locales").TryGetProperty(lang,out _)))continue;
   var dict=r.Text[lang]=new();
   void Add(int slot,string name,string description){
    dict[prefix+slot+" Name"]=name;dict[prefix+slot+" ShortName"]=name;dict[prefix+slot+" Description"]=description;
   }
   Add(0,loc.Value.GetString()!,loc.Value.GetString()!);
   foreach(var part in parts){
    var block=part.GetProperty("locales").GetProperty(lang);
    foreach(int slot in Field(part,"type")=="top"?new[]{1,3,4}:new[]{5,7})Add(slot,Field(block,"name"),Field(block,"description"));
   }
  }
  Require(r.Text.ContainsKey("en"),"missing labels");
  CustomizationProperties Make(int slot,string parent,string? part=null,string? path=null){
   string name="CB_"+id+"_"+slot;
   var props=new CustomizationProperties{Name=name,Description=name,ShortName=name,ProfileVersions=[],Side=sides,BodyPart=part,
    AvailableAsDefault=slot is 0 or 1 or 5,IsNotRandom=true};
   if(path!=null){props.Prefab=new PrefabOrName(new Prefab{Path=path,Rcid=""});props.IntegratedArmorVest=false;
    props.WatchPosition=new();props.WatchRotation=new();props.WatchPrefab=new Prefab{Path="",Rcid=""};}
   else props.Game=["regular","arena"];
   var item=new CustomizationItem{Id=prefix+slot,Name=name,Parent=parent,Type="Item",Properties=props};
   r.Items.Add(item);return props;
  }
  Make(0,"5cc085e214c02e000c6bea67","Head",Field(head,"path"));
  Make(3,"5cc0868e14c02e000c6bea68","Body",Field(upper,"topBundlePath"));
  Make(4,"5cc086a314c02e000c6bea69","Hands",Field(upper,"handsBundlePath"));
  Make(7,"5cc0869814c02e000a4cad94","Feet",Field(lower,"bottomBundlePath"));
  var top=Make(1,"5cd944ca1388ce03a44dc2a4");top.Body=prefix+"3";top.Hands=prefix+"4";
  Make(5,"5cd944d01388ce000a659df9").Feet=prefix+"7";
  foreach(var part in parts){
   var price=part.GetProperty("price").GetDouble();
   Require(price>=0,"invalid price");
   r.Offers.Add(new Suit{Id=Field(part,"outfitId"),Tid=Field(part,"traderId"),SuiteId=Field(part,"suiteId"),
    ExternalObtain=false,InternalObtain=true,IsHiddenInPVE=false,IsActive=true,
    Requirements=new SuitRequirements{LoyaltyLevel=part.GetProperty("loyaltyLevel").GetInt32(),
     ProfileLevel=part.GetProperty("profileLevel").GetDouble(),Standing=part.GetProperty("standing").GetDouble(),SkillRequirements=[],
     QuestRequirements=part.GetProperty("questRequirements").Deserialize<List<string>>(),
     AchievementRequirements=part.GetProperty("achievementRequirements").Deserialize<List<string>>(),
     ItemRequirements=[new ItemRequirement{Count=price,Tpl=Field(part,"currencyId"),OnlyFunctional=false}]}
   });
  }
  return r;
 }
 // V1: one immutable voice ID per variant. Paths are derived, never supplied as arbitrary input.
 internal static Dictionary<string,string[]> Voices(string dir,string lower,Catalog plan){
  var paths=new Dictionary<string,string[]>();
  string file=Path.Combine(dir,"Voices.json");
  if(!File.Exists(file))return paths;
  using var doc=Read(file);
  var rows=doc.RootElement.GetProperty("voices");
  Require(doc.RootElement.GetProperty("version").GetInt32()==1&&rows.GetArrayLength() is >0 and <=16,"voice manifest");
  foreach(var row in rows.EnumerateArray()){
   string id=Field(row,"id"),variant=Field(row,"key"),label=Field(row,"label");
   Require(Regex.IsMatch(id,@"\A[0-9a-f]{24}\z")&&id!=new string('0',24)&&!id.StartsWith(plan.Items[0].Id.ToString()[..23],System.StringComparison.Ordinal)&&!plan.Items.Any(x=>x.Id.ToString()==id)&&!plan.Offers.Any(x=>x.Id.ToString()==id),"voice id conflict");
   Require(Regex.IsMatch(variant,@"\A[a-z][a-z0-9]{0,19}\z")&&label.Length is >0 and <=48&&!string.IsNullOrWhiteSpace(label)&&!label.Any(c=>char.IsControl(c)||c=='<'||c=='>'),"voice key or label");
   string name="cbv_"+lower+"_"+variant;
   string path="voices/"+name;
   bool split=row.TryGetProperty("separateAudio",out var a)&&a.GetBoolean();
   if(split)paths.Add(path+"_audio.bundle",[]);
   paths.Add(path+"_voice.bundle",split?[path+"_audio.bundle"]:[]);
   plan.Items.Add(new CustomizationItem{Id=id,Parent="5fc100cf95572123ae738483",Type="Item",Name=name,
    Properties=new CustomizationProperties{Name=name,ShortName=name,Description=name,Prefab=new PrefabOrName(name),
     Side=plan.Items[0].Properties.Side,IsNotRandom=true,AvailableAsDefault=true,ProfileVersions=[]}});
   foreach(var text in plan.Text.Values)foreach(var suffix in new[]{" Name"," ShortName"," Description"})text[id+suffix]=label;
   plan.Labels.Add(id,label);
  }
  return paths;
 }
 async Task Load(Assembly self,string dir,string id,CancellationToken token){
  Plain(dir);
  Require(Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9]{1,29}\z"),"role id");
  using var meta=Read(Path.Combine(dir,"CharacterBridge.Server.json"));
  Require(meta.RootElement.GetProperty("version").GetInt32()==1&&Field(meta.RootElement,"id")==id,"registration contract");
  string lower=id.ToLowerInvariant(),host="volcano_"+lower+"/";
  var prefix=CheckDb(dir,id,host);
  var records=new[]{0,1,3,4,5,7}.Select(i=>prefix+i).ToArray();
  Require(!records.Any(x=>templates.Customization.ContainsKey(x)),"existing customization");
  var required=new HashSet<string>{"characterbridge/"+lower+".bundle",host+"head.bundle",host+"top.bundle",host+"hands.bundle",host+"bottom.bundle"};
  string optional="characterbridge/actions/"+lower+".bundle";
  var plan=Plan(dir,id,prefix);
  var voices=Voices(dir,lower,plan);
  required.UnionWith(voices.Keys);
  foreach(var v in plan.Items.Skip(6))Require(!templates.Customization.ContainsKey(v.Id)&&!templates.CustomisationStorage.Any(x=>x.Id==v.Id)&&
   !templates.Customization.Values.Any(t=>string.Equals(t.Name,v.Name,System.StringComparison.OrdinalIgnoreCase)),"voice already registered");
  using var manifest=Read(Path.Combine(dir,"bundles.json"));
  var keys=new HashSet<string>();
  foreach(var row in manifest.RootElement.GetProperty("manifest").EnumerateArray()){
   string key=Field(row,"key");
   Require(BundleKeyPattern.IsMatch(key)&&keys.Add(key)&&(required.Contains(key)||key==optional)&&
    row.GetProperty("dependencyKeys").EnumerateArray().Select(x=>x.GetString()).SequenceEqual(voices.GetValueOrDefault(key)??[]),"unexpected bundle or dependencies");
   Require(loader.GetBundle(key)==null,"bundle conflict "+key);
   string root=Path.GetFullPath(Path.Combine(dir,"bundles"))+Path.DirectorySeparatorChar;
   string path=Path.GetFullPath(Path.Combine(root,key.Replace('/',Path.DirectorySeparatorChar)));
   Require(path.StartsWith(root,System.StringComparison.Ordinal),"bundle path");
   Plain(root);foreach(var segment in key.Split('/')){root=Path.Combine(root,segment);Plain(root);}
   Require(new FileInfo(path).Length>0,"empty bundle");
  }
  Require(required.IsSubsetOf(keys),"missing bundles");
  var shop=traders["5ac3b934156ae10c4430e83c"].Suits??throw new InvalidDataException("Ragman absent");
  Require(!shop.Any(s=>plan.Offers.Any(o=>o.Id==s.Id||o.SuiteId==s.SuiteId)),"offer conflict");
  var mod=new SptMod{Directory=dir,ModMetadata=new Metadata(),Assemblies=new[]{self}};
  await loader.LoadBundlesAsync(new[]{mod},token);
  Require(keys.All(k=>loader.GetBundle(k)!=null),"SPT rejected bundle");
  foreach(var item in plan.Items){
   templates.Customization.Add(item.Id,item);
   if(item.Properties.AvailableAsDefault!=true)continue;
   string type=plan.Labels.ContainsKey(item.Id.ToString())?"voice":item.Id==prefix+"0"?"head":"suite";
   if(!templates.Character.Contains(item.Id.ToString()))templates.Character.Add(item.Id.ToString());
   if(!templates.CustomisationStorage.Any(x=>x.Id==item.Id))
    templates.CustomisationStorage.Add(new CustomisationStorage{Id=item.Id,Source="default",Type=type});
  }
  foreach(var pair in plan.Labels)Shop.Label(pair.Key,pair.Value);
  foreach(var offer in plan.Offers)shop.Add(offer);
  foreach(var (lang,table) in locales.Global){
   var entries=plan.Text[plan.Text.ContainsKey(lang)?lang:"en"];
   table.AddTransformer(dict=>{if(dict!=null)foreach(var pair in entries)dict[pair.Key]=pair.Value;return dict;});
  }
  Shop.Register(id,prefix);
  int count=records.Count(x=>templates.Customization.ContainsKey(x));
  int suits=traders["5ac3b934156ae10c4430e83c"].Suits?.Count(x=>x.SuiteId==prefix+"1"||x.SuiteId==prefix+"5")??0;
  Require(count==6&&suits==2,"incomplete registration "+count+"/6 "+suits+"/2");
  System.Console.WriteLine($"[CharacterBridge.Server] {id} bundles={keys.Count} [Volcano.{id}] Customizations 6/6, Ragman offers 2/2.");
 }
 public async Task OnLoadAsync(CancellationToken token){
  var self=Assembly.GetExecutingAssembly();
  string root=Path.GetDirectoryName(self.Location)!;
  string roles=Path.Combine(root,"Roles");
  if(!Directory.Exists(roles))return;
  Plain(roles);
  foreach(var dir in Directory.GetDirectories(roles).OrderBy(x=>x,System.StringComparer.Ordinal)){
   token.ThrowIfCancellationRequested();
   var id=Path.GetFileName(dir);
   try{
    Require(!Directory.Exists(Path.Combine(root,"..","Volcano-"+id)),"legacy package installed; keep only one copy");
    await Load(self,dir,id,token);
   }catch(System.Exception ex) when(ex is not System.OperationCanceledException){
    System.Console.WriteLine($"[CharacterBridge.Server] CB701 skipped {id}: {ex.Message}");
   }
  }
 }
}
