using System;

namespace CharacterBridge {
// View metadata only. The binding, persistent key, value and callback remain on ConfigEntryBase.
internal readonly struct StudioSection {
 internal const string Quick="常用",All="全部";
 internal static readonly string[] RoleTabs={"表情","眼睛","外观","身体","装备","专属"};
 internal static readonly string[] SharedTabs={"基础","动作","画面","光照","装备","系统"};
 // Fixed labels keep the navigation bounded even with arbitrary module and extension group names.
 static readonly string[] Topics={
  "开关","工坊","角色切换","体型","舞蹈","镜头","注视","音频","联机","口型","动作库",
  "默认","组合","嘴型","眼型","眉毛","动画","基础","视线","虹膜","目影","动态","透眉",
  "描边","脸部","发丝","材质","光色","天气","特效","运动","待机","物理","接触","手部","手臂","调校",
  "头盔","眼镜","耳机面罩","躯干","穿戴","显示","适配","渲染","配色","性能","诊断","阴影","细节",
  "环境","自适应","室内","室外","摄影棚","场景","模块","其他"};
 internal readonly string tab,topic,aliases;
 internal readonly int order,quick;
 internal readonly bool advanced;
 StudioSection(bool common,string tab,string topic,bool deep,int quick,string aliases){
  this.tab=tab;this.topic=topic;this.aliases=aliases;this.quick=quick;advanced=deep;
  order=100*Array.IndexOf(common?SharedTabs:RoleTabs,tab)+Array.IndexOf(Topics,topic);
 }
 static bool Has(string s,params string[] words){
  foreach(var word in words)if(s.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)return true;
  return false;
 }
 internal static StudioSection Map(bool common,string section,string k,string group,string title,bool advanced=false){
  StudioSection At(string t,string sub,bool deep=false,int pin=0,string alias="")=>
   new StudioSection(common,t,sub,advanced||deep,pin,alias);
  if(common){
   switch(section){
    case "General":return At("基础","开关",false,1);
    case "界面":return At("基础","工坊",false,k=="工坊快捷键"?2:0);
    case "角色切换":return At("基础","角色切换");
    case "身体适配":return At("基础","体型");
    case "动作":
     if(Has(k,"第一人称","枪模","手部","双脚"))return At("基础","体型",Has(k,"枪模","手部"));
     if(Has(k,"发丝","惯性","眨眼"))return At("动作","运动");
     return At("动作","舞蹈",false,k=="切换舞步"?3:0,"跳舞 转盘 舞步");
    case "动作镜头":return At("动作","镜头",k.Contains("过渡"),0,k.Contains("过渡")?"摄像机":"跳舞 摄像机");
    case "动作视线":return At("动作","注视",Has(k,"速度","角度","夹角","微动"),k=="启用镜头注视"?4:0,"眼神 视线");
    case "动作音频":return At("动作","音频",k.Contains("距离"),k.StartsWith("音量",StringComparison.Ordinal)?5:0,"音乐 跳舞");
    case "动作仓库":return At("动作","动作库");
    case "联机跟跳":return At("动作","联机");
    case "语音口型":return At("动作","口型",k=="声音灵敏度",0,"嘴 说话");
    case "外轮廓":return At("画面","描边",!Has(k,"颜色","混合强度")&&k!="宽度");
    case "渲染":
     if(k=="刘海透眼强度")return At("画面","透眉",false,0,"透眼");
     if(Has(k,"描边"))return At("画面","描边",Has(k,"渐细","远景","近景"));
     if(Has(k,"雨滴"))return At("画面","天气");
     if(Has(k,"阴影"))return At("画面","阴影",k.Contains("精度"),k=="角色自阴影"?6:0);
     return At("画面","细节");
    case "环境响应":return At("画面","天气",Has(k,"起点","终点"));
    case "场景切换":return At("光照","场景",Has(k,"过渡","兼容","屋顶"));
    case "Lighting 3.0":return At("光照","自适应",Has(k,"强度","权重"),k=="自适应光照"?7:0,"Lighting 3.0 测光");
    case "预览摄影棚":return At("光照","摄影棚",Has(k,"主光","边缘","阴影"),0,"菜单 仓库");
    case "日间室外":return At("光照","室外",Has(k,"轮廓"));
    case "室内与夜间":return At("光照","室内",k=="暗部反射",k=="暗处曝光"?8:0,"藏身处 夜间");
    case "环境光照":return At("光照","环境",k=="脚底接触");
    case "装备显示":return At("装备","显示",false,k=="一键隐藏装备"?9:0);
    case "装备适配":return At("装备","适配",Has(k,"宽度","高度","厚度","留量","修正","识别"));
    case "装备渲染":
     if(Has(k,"配色"))return At("装备","配色");
     if(Has(k,"最远","上限","诊断"))return At("装备","性能",k.Contains("诊断"));
     return At("装备","渲染",Has(k,"高光","材质","轮廓","描边","环境色"));
    case "优化":return At("系统","性能",Has(k,"合成","Portrait"));
    case "诊断":return At("系统","诊断",Has(k,"采样","调试","对照项目"));
    default:return At("系统","其他");
   }
  }
  var dot=section.IndexOf('.');
  string kind=dot<0?section:section.Substring(0,dot);
  switch(kind){
   case "Body":return At("身体","体型",false,1,"大小 身高 比例");
   case "Face":
    switch(k){
     case "enabled":return At("表情","默认",false,2,"保存 表情归零");
     case "mode":return At("表情","默认",false,3,"跳舞 融合");
     case "animation":return At("表情","默认",false,0,"权重");
     case "eyeMotion":return At("眼睛","视线",false,6,"微动");
     case "intervalMin":case "intervalMax":return At("眼睛","视线",true);
     case "open":case "lift":case "lower":case "grin":case "tongue":case "cat":
     case "wide":case "narrow":case "i":case "u":case "e":case "o":
      return At("表情","嘴型",HasKey(k,"i","u","e","o","wide","narrow"),k=="open"?4:0,"嘴巴 口型 唇 嘴形");
     case "raiseL":case "raiseR":case "lowerL":case "lowerR":return At("表情","眉毛",true);
    }
    if(k.StartsWith("brow",StringComparison.Ordinal))return At("表情","眉毛");
    if(Has(group,"嘴","口型"))return At("表情","嘴型");
    return At("表情","眼型",Has(k,"upper","lowerLid","catchlight","pupilSize"),0,"眼睛 眼睑");
   case "Performance":
    if(HasKey(k,"eyeYaw","eyePitch","gaze","blink"))return At("眼睛","视线",k.StartsWith("eye",StringComparison.Ordinal));
    if(HasKey(k,"index","weight","fade","surface","fx"))return At("表情","动画",HasKey(k,"fade","surface","fx"));
    if(HasKey(k,"breath","motion","pace"))return At("身体","运动");
    if(k=="talk")return At("表情","嘴型",false,0,"嘴巴 口型");
    if(HasKey(k,"squint","pupil","wink"))return At("表情","眼型",false,0,"眼睛");
    return At("表情","组合",false,k=="joy"?5:0);
   case "Gaze":return At("眼睛","视线",true);
   case "Optics":
    if(k=="enabled")return At("眼睛","基础",false,7);
    if(HasKey(k,"reaction","focus","sprint","hit","fatigue"))return At("眼睛","动态",false,0,"反应");
    if(HasKey(k,"irisGain","irisChroma","whiteGain","whiteChroma","glint","catchlight","cornea","tear","depth","bend","liner","brow"))
     return At("眼睛","虹膜",!HasKey(k,"irisGain","whiteGain","catchlight","glint"),k=="irisGain"?8:0,"高光 眼白 眼部渲染");
    return At("眼睛","目影",!HasKey(k,"shadowMode","eyeShadowOpacity","cover","blur","shade"),k=="eyeShadowOpacity"?9:0,"眼影 阴影");
   case "Hands":return At("身体","手部",HasKey(k,"thumb","fingers","depth","debug","blend"),0,"手指 手掌 手腕");
   case "Chest":return At("身体","调校",!HasKey(k,"frequency","damping"),0,"物理 弹簧");
   case "Idle":return k=="blink"?At("眼睛","动态"):At("身体","待机");
   case "Equipment":
    if(k=="arms")return At("身体","手臂");
    if(k.StartsWith("helmet",StringComparison.Ordinal))return At("装备","头盔",HasKey(k,"helmetForward","helmetDepth"));
    if(k.StartsWith("glasses",StringComparison.Ordinal)||k=="tilt")return At("装备","眼镜",k=="tilt");
    if(HasKey(k,"earWidth","earLift","faceForward"))return At("装备","耳机面罩");
    if(HasKey(k,"armor","vest","stack","conform","compress","damping","mask"))return At("装备","躯干",!HasKey(k,"armor","vest","stack"),0,"护甲 胸挂");
    return At("装备","穿戴");
   case "Physics":
    if(HasKey(k,"compression","deflect","pressSpeed","releaseSpeed"))return At("身体","接触",k.EndsWith("Speed",StringComparison.Ordinal));
    if(HasKey(k,"originalHeadset","originalGoggles","showVisor","cuffSpace","beltGap"))return At("装备","穿戴");
    return At("身体","物理");
   case "Outline":return At("外观","描边",false,10,"轮廓");
   case "Role":
    if(k.StartsWith("veil",StringComparison.Ordinal))return At("眼睛","透眉",!HasKey(k,"veilStrength","veilIris","veilBrow"),0,"刘海 透眼");
    if(k.StartsWith("artInk",StringComparison.Ordinal))return At("外观","描边",!HasKey(k,"artInkFace","artInkHair","artInkCloth"),0,"轮廓");
    if(Has(group,"物理","惯性","摆动")||HasKey(k,"chest","hip","motion","tail","chestMotion","seatMotion"))return At("身体","物理");
    if(Has(k,"iris","pupil","glint","Eye")||Has(group,"虹膜","眼部","眼睛")||Has(title,"虹膜","瞳孔","眼白","瞳色"))return At("眼睛","虹膜",true);
    if(Has(k,"Hair","Strand","Fiber","Root","ef43")||Has(group,"头发","发丝","银发")||Has(title,"发丝","发梢","发根","发色"))return At("外观","发丝",Has(k,"shift","fiber","root","tip","span"));
    if(Has(k,"Face","Lip","nose","fringe","cheek","triangle")||Has(group,"面部","脸部","五官")||Has(title,"面部","脸部","鼻影","唇色"))return At("外观","脸部",Has(k,"bias","azimuth","altitude"));
    if(Has(k,"rain","snow")||Has(group,"雨","天气"))return At("外观","天气");
    if(Has(k,"ribbon","glow")||Has(group,"特效","流光"))return At("外观","特效");
    if(Has(k,"Exposure","tone","cool","warmth","Mix","Fill","Saturation","sunRim")||Has(group,"光照","色调","调色"))return At("外观","光色",Has(k,"ef25","ef26"));
    return At("外观","材质",Has(k,"ef5","ef8","ef9","ef10","ef11","ef2"));
   default:return At("专属","模块");
  }
 }
 static bool HasKey(string k,params string[] keys)=>Array.IndexOf(keys,k)>=0;
}
}
