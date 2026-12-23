using BepInEx.Configuration;

namespace CharacterBridge.Tests;

// 4.1 common settings registered before opening a window. Panel position,
// role-dependent controls, optional modules and aliases have separate lifetimes.
// Presence is only a contract check. Effects need their own behavioural tests.
internal static class WorkshopParity
{
    internal static void Migration(string dir)
    {
        var file = Path.Combine(dir, "old-names.cfg");
        var labels = new[] { "安魂曲", "枫糖", "乌拉拉", "星姐", "伊冯" };
        var keys = new[] { "描边宽度", "虹膜凹陷", "金瞳纵深" };
        var lines = new List<string> { "# [ignored]", "[渲染]" };
        foreach (var name in labels) lines.Add(name + keys[0] + " = 1.5");
        lines.AddRange(["佩丽卡虹膜凹陷 = 0.35", "佩丽卡金瞳纵深 = 0.7", "[动作视线]",
            "佩丽卡眼神微动强度 = 1.1", "[Role.Perlica]", "iris = 0.65"]);
        File.WriteAllLines(file, lines);
        var snapshot = new PreviousSettings();
        foreach (string name in labels)
            if (snapshot.Read(file, "渲染", name + keys[0]) != "1.5") throw new Exception("Old contour " + name);
        if (snapshot.Read(file, "动作视线", "佩丽卡眼神微动强度") != "1.1" ||
            snapshot.Read(file, "渲染", "佩丽卡金瞳纵深") != "0.7" ||
            WorkshopMigration.Value(snapshot.Read(file, "Role.Perlica", "iris"),
                snapshot.Read(file, "渲染", "佩丽卡虹膜凹陷"), 1, 0, 1) != 1 ||
            WorkshopMigration.Value(null, snapshot.Read(file, "渲染", "佩丽卡虹膜凹陷"), 1, 0, 1) != .35f)
            throw new Exception("Historical key or priority");
        for (int i = 0; i < 1000; ++i) snapshot.Read(file, "Role.Perlica", "iris");
        File.WriteAllText(file, "[Role.Perlica]\niris = 0.25");
        if (snapshot.Reads != 1 || snapshot.Read(file, "Role.Perlica", "iris") != "0.65" ||
            new PreviousSettings().Read(file, "Role.Perlica", "iris") != "0.25") throw new Exception("Config snapshot");
        File.Delete(file);
        Console.WriteLine("PASS 8 old names, current key priority, 1000 lookups with one file read, fresh reload");
    }

    internal static void CheckEyes(ConfigFile config)
    {
        var profile = new Profile { id = "Fixture", art = new ArtistStyle() };
        // UnityEngine.Color's constructor requires a running player in the interop assembly.
        var initial = (EyeSettings)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EyeSettings));
        var bindings = new OpticsConfiguration(config, profile, initial);
        var eyes = bindings.Values;
        var keys = new[] { "focus", "sprint", "hit", "fatigue" };
        foreach (var key in keys)
        {
            if (!config.TryGetEntry<float>("Optics.Fixture", key, out var slider))
                throw new Exception("Missing dynamic eye control " + key);
            foreach (float value in new[] { 0f, .25f, 1f })
            {
                slider.Value = value;
                bindings.Refresh();
                if (eyes.focus != (key == "focus" ? value : 1) || eyes.breath != (key == "sprint" ? value : 1) ||
                    eyes.flinch != (key == "hit" ? value : 1) || eyes.tired != (key == "fatigue" ? value : 1))
                    throw new Exception("Cross-wired eye control " + key);
            }
        }
        if (PlayerEyes.Fraction(float.NaN) != 1 || PlayerEyes.Fraction(-1) != 0 ||
            PlayerEyes.Fraction(.4f) != .4f || PlayerEyes.Fraction(8) != 1)
            throw new Exception("Invalid physical input");
        Console.WriteLine("PASS dynamic eye controls min, partial, reset, cross-talk and physical bounds");
    }

    internal static void Check(ConfigFile config)
    {
        int count = 0;
        var missing = new List<string>();
        void Expect(string section, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (!config.ContainsKey(new ConfigDefinition(section, key)))
                    missing.Add(section + "/" + key);
                count++;
            }
        }
        Expect("场景切换", "多光源响应", "过渡时间", "兼容旧角色", "三场景光照", "屋顶遮光");
        Expect("动作", "第三人称枪模缩放", "发丝迎风", "身体惯性", "手部高度适配", "眨眼回弹");
        Expect("动作视线", "跟随速度", "开始转头的夹角（度）", "启用镜头注视", "所有场景看向摄像机", "头部跟随强度",
            "眼球跟随强度", "主界面待机注视", "最大转头角度（度）");
        Expect("环境光照", "场景融合", "脚底接触", "局部灯光");
        Expect("环境响应", "积雪强度", "角色雾化", "远景起点", "远景响应", "远景终点");
        Expect("界面", "工坊快捷键", "面板不透明度", "面板缩放");
        Expect("日间室外", "日间轮廓光", "日照倍率", "室外曝光", "天光倍率");
        Expect("室内与夜间", "暗部反射", "暗处曝光", "暗处最低可见度", "灯光倍率");
        Expect("外轮廓", "发束与折线", "混合强度", "宽度", "色块分界", "受光淡化",
            "线条抗锯齿", "颜色", "颜色模式", "折线宽度");
        Expect("渲染", "分材质描边宽度", "角色自阴影", "近景描边倍率", "刘海透眼强度", "刘海阴影清晰度",
            "描边渐细起点", "描边渐细终点", "描边随距离变化", "平滑眼镜镜片", "远景描边倍率",
            "自阴影精度", "自阴影柔和度");
        Expect("环境光照", "跟随夜视与热成像");
        Expect("渲染", "雨滴随风偏转", "雨滴随移动偏转");
        Expect("语音口型", "角色台词", "游戏语音", "离线口型按键", "口型幅度", "声音灵敏度");
        Expect("身体适配", "模式");
        Expect("动作", "第一人称手臂放大", "双脚地形适配");
        Expect("优化", "角色距离分级", "角色碰撞精度", "局部合成", "暂停不可见模型的二次运动");
        Expect("预览摄影棚", "边缘光", "柔光补偿", "预览曝光", "主光水平角", "主光塑形",
            "主光仰角", "自阴影倍率");
        Expect("诊断", "对照测试", "对照项目", "骨骼与物理调试", "光照对比按键", "光照面板按键",
            "角色包兼容报告", "每轮采样秒数", "显示光照面板", "显示帧时间");
        Expect("装备适配", "前后厚度", "躯干轮廓修正", "上下高度", "识别独立腰腿挂件", "胸挂叠穿留量",
            "装备幻化", "自动适配穿戴装备", "左右宽度");
        Expect("装备显示", "一键隐藏装备", "隐藏背包", "隐藏背负副武器", "隐藏背负主武器", "隐藏臂带",
            "隐藏耳机", "隐藏护甲", "隐藏口袋与狗牌", "隐藏面罩", "隐藏手枪与刀鞘",
            "隐藏头盔", "隐藏胸挂", "隐藏眼镜");
        Expect("装备渲染", "暗部补光", "材质细节", "穿戴装备", "第三人称与预览", "第一人称武器",
            "环境色影响", "金属高光", "轮廓光", "每相机绘制上限", "描边宽度",
            "描边强度", "配色融合", "手持与背负武器", "效果混合", "渲染模式",
            "游戏风格", "装备亮度", "装备渲染诊断", "自动配色", "最远距离");
        Expect("Lighting 3.0", "画面测光", "间接光权重", "自适应光照", "自适应强度");
        if (missing.Count != 0)
            throw new InvalidDataException("Missing legacy options " + string.Join(", ", missing));
        Console.WriteLine($"PASS workshop 4.1 common bindings={count} before opening panel");
    }
}
