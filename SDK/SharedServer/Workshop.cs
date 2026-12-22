using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace CharacterBridge.Server;
public sealed class Choice:SPTarkov.Server.Core.Models.Utils.IRequestData {
 public string Action {get;set;}="";
 public string Value {get;set;}="";
 public string Profile {get;set;}="";
}
[Injectable(InjectionType.Transient,int.MaxValue,TypePriority=400000)]
public sealed class WorkshopRouter(JsonUtil json,SaveServer saves,TemplateTable db):StaticRouter(json,new RouteAction[]{
 new RouteAction<Choice>("/characterbridge/v1/workshop",(url,body,session,output,token)=>Shop.Handle(saves,db,session,body,token))
});
internal static class Shop {
 static readonly ConcurrentDictionary<string,string> registered=new(StringComparer.OrdinalIgnoreCase);
 static readonly ConcurrentDictionary<string,string> labels=new();
 internal static void Label(string id,string label)=>labels[id]=label;
 static readonly SemaphoreSlim writes=new(1,1);
 internal static void Register(string id,string prefix)=>registered[id]=prefix;
 internal static bool Voice(CustomizationItem item,string side)=>item.Parent=="5fc100cf95572123ae738483"&&item.Type=="Item"&&
    item.Properties?.AvailableAsDefault==true&&item.Properties.Side?.Contains(side)==true&&!(item.Properties.ProfileVersions?.Count>0);
 internal static bool Select(TemplateTable db,SPTarkov.Server.Core.Models.Eft.Common.Tables.Customization c,string side,Choice request){
  if(side!="Bear"&&side!="Usec")return false;
  if(request.Action=="voice"){
   var voice=db.Customization.Values.FirstOrDefault(x=>x.Id.ToString()==request.Value&&Voice(x,side));
   if(voice==null)return false;
   c.Voice=voice.Id;return true;
  }
  if(request.Action!="outfit"||!registered.TryGetValue(request.Value,out var key))return false;
  if(!new[]{0,1,3,4,5,7}.All(i=>db.Customization.TryGetValue(key+i,out var part)&&part.Properties.Side.Contains(side)))return false;
  c.Head=key+"0";c.Body=key+"3";c.Hands=key+"4";c.Feet=key+"7";
  return true;
 }
 internal static async ValueTask<string> Handle(SaveServer saves,TemplateTable db,MongoId session,Choice request,CancellationToken token){
  if(request==null||string.IsNullOrWhiteSpace(request.Profile)||request.Value==null||request.Value.Length>64)return "REJECT";
  await writes.WaitAsync(token);
  try{
   var pmc=saves.GetProfile(session)?.CharacterData?.PmcData;
   if(pmc==null||pmc.Id.ToString()!=request.Profile||saves.IsProfileInvalidOrUnloadable(session)||pmc.Customization==null)return "PROFILE";
   var side=pmc.Info?.Side??"";
   var c=pmc.Customization;
   if(request.Action=="list")return JsonSerializer.Serialize(new{current=c.Voice?.ToString(),voices=db.Customization.Values.Where(v=>Voice(v,side)).OrderBy(v=>v.Name).Select(v=>new{id=v.Id.ToString(),name=labels.TryGetValue(v.Id.ToString(),out var title)?title:v.Name})});
   var before=(c.Head,c.Body,c.Hands,c.Feet,c.Voice);
   if(!Select(db,c,side,request))return "REJECT";
   var after=(c.Head,c.Body,c.Hands,c.Feet,c.Voice);
   try{await saves.SaveProfileAsync(session,CancellationToken.None);}
   catch{
    if(after.Equals((c.Head,c.Body,c.Hands,c.Feet,c.Voice)))(c.Head,c.Body,c.Hands,c.Feet,c.Voice)=before;
    throw;
   }
   return "OK";
  }catch(Exception ex){Console.WriteLine("[CharacterBridge.Server] Workshop request failed: "+ex.GetType().Name);return "FAILED";}
  finally{writes.Release();}
 }
}
