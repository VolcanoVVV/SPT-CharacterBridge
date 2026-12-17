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
using WTTServerCommonLib;
namespace Volcano.__RoleID__;
public record Metadata : IModMetadata {
    public string ModGuid {get;init;} = "__RoleGuid__";
    public string Name {get;init;} = "Volcano __RoleID__";
    public string Author {get;init;} = "VolcanoVVV";
    public Version Version {get;init;} = new("0.1.0");
    public Range SptVersion {get;init;} = new("~4.1.6");
    public string License {get;init;} = "GPL-3.0-only";
    public Dictionary<string, Range>? ModDependencies {get;init;} = new(){["com.wtt.commonlib"]=new("~3.0.8")};
    public string? Url {get;init;}
    public List<string>? Contributors {get;init;}
    public List<string>? Incompatibilities {get;init;}
    public bool HasPrepatcher {get;init;}
}
// Register clothing before SaveServer validates customisationUnlocks.
[Injectable(InjectionType.Transient, OnLoadOrder.SaveCallbacks - 1)]
public sealed class __RoleID__Skin(WTTServerCommonLib.WTTServerCommonLib common, TemplateTable templates, TradersTable traders) : IOnLoad {
    public async Task OnLoadAsync(CancellationToken token) {
        var self=Assembly.GetExecutingAssembly();
        await common.CustomHeadService.CreateCustomHeads(self);
        await common.CustomClothingService.CreateCustomClothing(self);
        string prefix="__RecordPrefix__";
        int registered=new[]{0,1,3,4,5,7}.Count(i=>templates.Customization.ContainsKey(prefix+i));
        var offers=traders["5ac3b934156ae10c4430e83c"].Suits;
        int posted=offers?.Count(x=>x.SuiteId==prefix+"1" || x.SuiteId==prefix+"5")??0;
        System.Console.WriteLine($"[Volcano.__RoleID__] Customizations {registered}/6, Ragman offers {posted}/2.");
        if(registered!=6 || posted!=2)
            System.Console.WriteLine("[Volcano.__RoleID__] Incomplete registration. Check WTT config files and conflicting identifiers.");
    }
}
