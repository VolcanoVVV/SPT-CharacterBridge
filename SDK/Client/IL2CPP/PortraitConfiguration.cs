using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;

namespace CharacterBridge;

internal sealed class SpeechOptions
{
    internal bool Phrases = true, Voip = true;
    internal float Strength = .8f, Gain = 1;
    internal KeyboardShortcut Offline;
}

internal sealed class PortraitConfiguration : IDisposable
{
    readonly ConfigFile file;
    readonly List<Action> read = new();
    int revision = 1, applied;
    internal readonly SpeechOptions Speech = new();
    internal readonly PortraitStyle Style = new();
    internal readonly GazeSettings Gaze = new();
    internal readonly ConfigEntry<KeyboardShortcut> InspectionShortcut;
    internal WorkshopRuntime Workshop;
    internal bool AdaptiveContacts { get; private set; }
    internal MotionContacts.Quality Contacts { get; private set; } = MotionContacts.Quality.High;
    internal float BodyGain = 1, HairDrag = 1;
    internal bool Cull = true, TerrainFeet = true;
    internal bool FollowSensors = true, RainWind = true, RainMovement = true;
    internal float ArmStrength = 1;
    internal string Body = OverviewRuntime.VisualMode;
    internal bool SharingFailed;
    internal bool Shared = true, Local = true, SmoothLenses = true;
    internal bool Transient = true, Partition = true;
    internal PortraitRoleSettings BindRole(Profile profile, UnityEngine.Material[] materials, UnityEngine.Mesh mesh)
    {
        var settings = new PortraitRoleSettings(this, file, profile, materials, mesh);
        if (Workshop?.Register(profile) == true) settings.Expose(profile);
        return settings;
    }

    internal PortraitConfiguration(ConfigFile file)
    {
        this.file = file;
        InspectionShortcut = file.Bind("检查相机", "第三人称检查快捷键", new KeyboardShortcut(UnityEngine.KeyCode.V),
            new ConfigDescription("按一次切换本地第三人称检查相机。检查时 WASD 按启用瞬间的方向移动角色，右键拖动环绕，滚轮调节距离。再次按 V 或离开战局恢复原视角。仅客户端生效。"));
        var rig = Style.rig;
        Bind("身体适配","模式",OverviewRuntime.VisualMode,"纯外观保留原版视点和判定。视角跟随仅移动非开镜画面。完整身体同步离线玩家骨架、碰撞体和镜头，空间不足时保留原判定。",
            v => Body = v, new AcceptableValueList<string>(OverviewRuntime.VisualMode, OverviewRuntime.ViewMode, OverviewRuntime.BodyMode));
        Bind("优化","Portrait 2.0",true,"允许兼容预览共用颜色缓冲。",v => Shared = v);
        Bind("优化","临时颜色缓冲",true,"在支持的 D3D11 镜头中复用全分辨率颜色缓冲，相机停用后归还。需要 Portrait 2.0。",v => Transient = v);
        Bind("优化","分区捕获",true,"让画面区域互不重叠的预览角色共用临时颜色缓冲。依赖临时颜色缓冲和局部合成。",v => Partition = v);
        Bind("优化","远景自阴影分级",false,"战局完整视口下，使用清晰档和角色距离分级时，按屏幕占比分别缩小中远景的头部和身体阴影贴图。可能改变远处阴影细节。",v => Style.adaptiveShadows = v);
        Bind("优化","局部合成",true,"在支持的 D3D11 相机上限制最终合成区域。需要 Portrait 2.0。优先使用原生裁剪，缺少接口时使用着色器裁剪。未知滤镜及不适合裁剪的视图保持完整合成。",v => Local = v);
        Bind("渲染","平滑眼镜镜片",true,"为预览眼镜应用连续透明度。",v => SmoothLenses = v);
        Knob("动作","第一人称手臂放大",1,0,ArmSize.MaxStrength,"仅调整第一人称手部与袖口。0 为原尺寸，1 为自动适配。",v => ArmStrength = v);
        Bind("环境光照","跟随夜视与热成像",true,"根据玩家主相机或瞄具的设备状态保留游戏夜视滤镜和热成像调色板。",v => FollowSensors = v);
        Bind("渲染","雨滴随风偏转",true,"让流动雨滴受战局风向影响。",v => RainWind = v);
        Bind("渲染","雨滴随移动偏转",true,"让流动雨滴受角色水平移动影响。",v => RainMovement = v);
        Bind("动作","双脚地形适配",true,"按地面高度和坡度调整展示模型的双脚。",v => TerrainFeet = v);
        Knob("动作","身体惯性",1,0,1.5f,"调节支持形变的身体区域的惯性回弹。",v => BodyGain = v);
        Knob("动作","发丝迎风",1,0,1.5f,"调节移动时发束响应的幅度。",v => HairDrag = v);
        Bind("优化","暂停不可见模型的二次运动",true,"保留主骨架和动作时钟。",v => Cull = v);
        Bind("优化","角色碰撞精度","高","自动以高档为基础。持续低帧率时减少一轮衣物和挂件接触迭代，保留手部精度。", v => {
            AdaptiveContacts = v == "自动";
            Contacts = v switch {
                "原有" => MotionContacts.Quality.Legacy, "低" => MotionContacts.Quality.Low,
                "中" => MotionContacts.Quality.Medium, "极高" => MotionContacts.Quality.Ultra,
                _ => MotionContacts.Quality.High
            };
        }, new AcceptableValueList<string>("原有","低","中","高","极高","自动"));
        const string gaze = "动作视线";
        Bind(gaze,"启用镜头注视",true,"关闭后还原动作朝向。",v => Gaze.enabled = v);
        Bind(gaze,"主界面待机注视",true,"角色预览待机时看向镜头。",v => Gaze.idle = v);
        Bind(gaze,"所有场景看向摄像机",false,"覆盖分场景开关，仍遵守注视总开关。",v => Gaze.all = v);
        Knob(gaze,"头部跟随强度",1,0,1,"设为零只移动眼睛。",v => Gaze.head = v);
        Knob(gaze,"眼球跟随强度",1,0,1,"设为零只移动头部。",v => Gaze.eyes = v);
        Knob(gaze,"跟随速度",1,.1f,5,"数值越小，跟随越慢。",v => Gaze.speed = v);
        Knob(gaze,"开始转头的夹角（度）",15,0,45,"优先用眼球覆盖的角度。",v => Gaze.threshold = v);
        Knob(gaze,"最大转头角度（度）",48,0,75,"相对动画的额外转头上限。",v => Gaze.limit = v);
        Knob("动作","眨眼回弹",1,0,1,"双眼重新睁开时视线轻微回弹。",v => Gaze.rebound = v);
        const string mode = "场景切换", studio = "预览摄影棚", day = "日间室外", shade = "室内与夜间";
        const string section = "Lighting 3.0", weather = "环境响应", ink = "外轮廓", render = "渲染";
        Bind(mode,"三场景光照",true,"独立控制预览、室外与暗处光照。",v => Style.lighting = v);
        Bind(mode,"多光源响应",true,"感知环境色与局部灯光。",v => rig.sceneResponse = v);
        Bind(mode,"兼容旧角色",true,"启用旧角色的场景光照。",v => rig.legacy = v);
        Bind(section,"自适应光照",true,"仅影响声明 Lighting 3 的材质。",v => rig.adaptive = v);
        Bind(section,"画面测光",true,"近距离室内的异步亮度采样。",v => rig.screenMeter = v);
        Knob(weather,"角色雾化",1,0,2,"仅影响已接入环境接口的合成材质。地图已有全屏雾时可降低或归零。",v=>Style.FogGain=v);
        Knob(weather,"积雪强度",1,0,2,"按降雪、屋顶与温度计算角色表面积雪。",v=>Style.SnowGain=v);
        Knob(weather,"远景响应",1,0,1,"控制远处角色的色彩收敛，保持原始可见距离。",v=>Style.FarGain=v);
        Knob(weather,"远景起点",15,0,35,"开始减少远景细节的距离，单位米。",v=>Style.FarStart=v);
        Knob(weather,"远景终点",65,36,100,"远景混合达到最大值的距离，单位米。",v=>Style.FarEnd=v);
        Knob(mode,"过渡时间",rig.transition,0,2,"室内外切换的平滑时间常数，单位秒。0 即时响应。",v=>rig.transition=v);
        Knob(mode,"屋顶遮光",rig.roof,0,1,"遮挡对天光和室内外判定的影响。林荫下太暗可适当降低。",v=>rig.roof=v);
        Knob(studio,"预览曝光",rig.studioGain,.6f,1.6f,"独立调整仓库、菜单和装备预览。1 保持基础曝光。",v=>rig.studioGain=v);
        Knob(studio,"柔光补偿",rig.fill,0,.5f,"提亮暗部和中间调，保留发丝高光。",v=>rig.fill=v);
        Knob(studio,"主光塑形",rig.key,0,.4f,"控制朝光面与背光面之间的明暗差。",v=>rig.key=v);
        Knob(studio,"边缘光",rig.rim,0,.4f,"轻微提亮轮廓内侧。",v=>rig.rim=v);
        Knob(studio,"主光水平角",rig.azimuth,-85,85,"相对镜头的水平角度，负值从画面左侧照入。",v=>rig.azimuth=v);
        Knob(studio,"主光仰角",rig.elevation,-20,85,"相对镜头的高度角。",v=>rig.elevation=v);
        Knob(studio,"自阴影倍率",rig.shadow,0,1.4f,"只调整预览中角色自身的投影。",v=>rig.shadow=v);
        Knob(day,"室外曝光",rig.dayGain,.6f,1.6f,"晴天和阴天的曝光倍率，受场景融合控制。",v=>rig.dayGain=v);
        Knob(day,"天光倍率",rig.sky,0,2,"控制天空和地面反射光，进入室内随遮挡减弱。",v=>rig.sky=v);
        Knob(day,"日照倍率",rig.sun,0,2,"控制日间直射光，保留场景中的太阳颜色与朝向。",v=>rig.sun=v);
        Knob(day,"日间轮廓光",rig.dayEdge,0,.3f,"根据日照和朝向提亮受光边缘。",v=>rig.dayEdge=v);
        Knob(shade,"暗处最低可见度",rig.minimumVisibility,0,.2f,"只补足极暗处的角色漫反射，保留明暗层次。0 恢复旧版。预览、夜视与热成像不参与。",v=>rig.minimumVisibility=v);
        Knob(shade,"暗处曝光",rig.shadeGain,.5f,1.5f,"室内与夜间的曝光倍率，1 保留原曝光。",v=>rig.shadeGain=v);
        Knob(shade,"暗部反射",rig.bounce,0,.35f,"给暗处保留少量细节，0 关闭补偿。",v=>rig.bounce=v);
        Knob(shade,"灯光倍率",rig.lights,0,2,"作用于原有局部灯光强度。保留点光源和聚光灯的颜色。",v=>rig.lights=v);
        Knob(section,"自适应强度",rig.adaptation,0,1,"调整暗场响应，0 完全恢复原路径。",v=>rig.adaptation=v);
        Knob(section,"间接光权重",rig.indirect,0,1,"控制漫反射探针与室内画面采样。",v=>rig.indirect=v);
        Bind(ink,"颜色模式","自动正片叠底","轮廓调色方式。",v => Style.mode = v,
            new AcceptableValueList<string>("自动正片叠底","固定颜色","关闭"));
        Bind(ink,"颜色","916C87FF","轮廓颜色，RGB 或 RGBA 十六进制。",v => Style.tint = v == "916C87FF" ? null : ColorValue(v));
        Knob(ink,"混合强度",.9f,0,1,"通用描线强度。",v => Style.opacity = v);
        Knob(ink,"发束与折线",.69f,0,1,"近景遮挡边强度。",v => Style.folds = v);
        Knob(ink,"折线宽度",1.45f,0,4,"1080p 像素宽度。",v => Style.thickness = v);
        Knob(ink,"色块分界",0,0,1,"可选的色差描线。",v => Style.contrast = v);
        Knob(ink,"受光淡化",.82f,0,1,"朝光的线条淡化程度。",v => Style.illumination = v);
        Knob(ink,"线条抗锯齿",.68f,0,1,"平滑细碎锯齿。",v => Style.smoothing = v);
        Knob(ink,"宽度",1.15f,0,3,"1080p 描边宽度。",v => Style.width = v);
        Knob(weatherGroup,"场景融合",.72f,0,1,"场景光照融合程度。",v => Style.blend = v);
        Knob(weatherGroup,"局部灯光",.76f,0,1,"局部光源影响。",v => Style.bulbs = v);
        Knob(weatherGroup,"脚底接触",.65f,0,1,"脚底接触阴影。",v => Style.contact = v);
        Knob(render,"刘海透眼强度",.72f,0,1,"只影响已标记的前发。",v => Style.transmission = v);
        Knob(render,"分材质描边宽度",1,0,2,"角色材质线宽倍率。",v => Style.line = v);
        Bind(render,"描边随距离变化",true,"按相机取景调节线宽。",v => Style.distance = v);
        Knob(render,"近景描边倍率",1.22f,1,2,"近景倍率。",v => Style.close = v);
        Knob(render,"描边渐细起点",2,.4f,6,"按垂直视角换算的距离。",v => Style.start = v);
        Knob(render,"描边渐细终点",12,1,28,"达到远景倍率的距离。",v => Style.end = v);
        Knob(render,"远景描边倍率",0,0,1,"远景倍率。",v => Style.far = v);
        Bind("优化","角色距离分级",true,"中距离降低其他角色动态骨和装备的更新频率，远处暂停次级物理。本人和预览保留全精度。",v => Style.lod = v);
        Bind(render,"自阴影精度","清晰","自阴影贴图精度。",v => Style.quality = v,
            new AcceptableValueList<string>("原有","清晰","超清"));
        Knob(render,"刘海阴影清晰度",1,0,1,"收窄双眼附近的阴影过渡。",v => Style.focus = v);
        Knob(render,"角色自阴影",.31f,0,.7f,"刘海、下巴和衣物的投影。",v => Style.shadows = v);
        Knob(render,"自阴影柔和度",.56f,0,1,"投影边缘柔和程度。",v => Style.softness = v);
        const string voice = "语音口型";
        Bind(voice,"角色台词",true,"只分析当前角色的台词声源。",v => Speech.Phrases = v);
        Bind(voice,"游戏语音",true,"本机仅使用正在发话且未静音的游戏语音，其他角色使用各自的播放声源。",v => Speech.Voip = v);
        Bind(voice,"离线口型按键",new KeyboardShortcut(UnityEngine.KeyCode.None),"默认未绑定。战局内按住才使用空闲的默认麦克风，仅驱动本地口型，松开或失焦停止。",v => Speech.Offline = v);
        Knob(voice,"口型幅度",.8f,0,1,"0 关闭口型，保留原有表情。",v => Speech.Strength = v);
        Knob(voice,"声音灵敏度",1,.25f,4,"仅调节口型识别灵敏度。",v => Speech.Gain = v);
        file.SettingChanged += Changed;
    }

    const string weatherGroup = "环境光照";

    internal static uint? ColorValue(string input)
    {
        var hex = input.AsSpan().Trim();
        if (!hex.IsEmpty && hex[0] == '#') hex = hex[1..];
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            return null;
        return hex.Length == 6 ? (value << 8) | 255u : value;
    }

    void Bind<T>(string section, string name, T initial, string help, Action<T> assign, AcceptableValueBase range = null)
    {
        var entry = file.Bind(section, name, initial, new ConfigDescription(help, range));
        read.Add(() => assign(entry.Value));
    }

    void Knob(string section, string name, float initial, float lo, float hi, string help, Action<float> assign)
    {
        var entry = file.Bind(section, name, initial, new ConfigDescription(help, new AcceptableValueRange<float>(lo, hi)));
        read.Add(() => assign(float.IsFinite(entry.Value) ? entry.Value : initial));
    }

    void Changed(object sender, SettingChangedEventArgs args) => Interlocked.Increment(ref revision);

    internal bool Refresh()
    {
        int value = Volatile.Read(ref revision);
        if (value == applied) return false;
        foreach (var apply in read) apply();
        applied = value;
        return true;
    }

    public void Dispose() => file.SettingChanged -= Changed;
}
