# CharacterBridge SDK · 丝绸、雨滴与软体组件

本次安装在 CharacterBridge/Unity，使用 Unity 2022.3.43f1 Built-in。未改客户端 DLL、游戏内的渲染包、旧角色配方、骨骼或模型。此次没有在任何角色上做实验。

## 材质入口

在 Character Recipe 的「材质」页选择目标槽。引用共用预设时，到 Toon Surface Preset 修改对应值，或先复制到当前槽并解除关联。新选项均为默认关闭。要带入游戏，需启用后按原流程导出该角色并使用支持新参数的渲染器。已经内嵌独立渲染器的角色需连同该角色的渲染器重新构建。

- 丝袜与涂层 → 丝绸反射混合。建议从 0.55 开始。沿用丝袜强度和线性灰度遮罩。正负各向异性切换沿 UV 切线或副切线的高光。建议从 0.7 开始，方向错误时改为 −0.7。近景织纹建议 0.2～0.35。拉伸透色默认 0，依据绑定位置与当前网格的非均匀形变估算，模拟透色，保持不透明深度。此项不是布料动力学。
- 淋湿时的材质变化 → 雨滴冲击与残留湿痕。使用已有湿度、水位、雨水遮罩、材质分区、雨珠和流痕参数。水珠法线强度控制局部高光，寿命按水滴速度为 1 时的秒数计算。竖直表面较多时可提高侧面覆盖，建议防水衣面试 0.8、寿命 1 秒。雨滴通过绑定坐标三平面投影定位，近处有独立的水珠和湿痕消退阶段，原有流痕与远景淡出仍生效。仅适配了衣料雨滴部分，未移植完整 MME 渲染器或使用原作贴图。

## 软体组件

Unity Package Manager → In Project → Jiggle Physics 10.3.1。Assets → Create → JigglePhysics → Settings 可创建参数资产，组件包括 Jiggle Rig Builder 和 Jiggle Skin。版本固定于 [上游 v10.3.1](https://github.com/naelstrof/JigglePhysics/tree/v10.3.1)，提交 8355c57a1564b9ddb08583c6118badb316efcf6b，MIT。该版本的骨骼与局部形变不依赖 Jobs、Burst 或 Collections。已移除 JiggleSkin.JiggleZone 中与父类重名的序列化 blend 属性，沿用父类同名属性，避免重复序列化。保留上游许可证。

本次仅在 SDK 注册。未来接入时仅驱动显示骨骼，不要在同一区域同时运行原有 SoftRegion 及本组件。Jiggle Skin 需要支持其变形数据的顶点着色器，游戏内还需要明确的运行时调用。未向当前游戏注入脚本或自动绑定任何角色。

## 来源与验证

丝绸为独立编写的 Built-in 材质实现，参考 [Unity Fabric](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Fabric/Fabric.hlsl) 的方向性高光概念。未安装完整 HDRP、HoyoToon 或浏览器物理工程。

雨滴改编自 [Arknights-Endfield-MME-Shader](https://github.com/chris0214/Arknights-Endfield-MME-Shader/blob/f9e90932a25678101e3e28a8d91663fa0706a4ed/EndfieldMME/internal/endfield_cloth.hlsl#L1012-L1084) 的时序、覆盖及法线设计，仅使用 MIT 部分。遵循[资产说明](https://github.com/chris0214/Arknights-Endfield-MME-Shader/blob/main/ASSET_LICENSE_BOUNDARY_CN.md)，水珠形状与相位由程序生成。分发时请携带 Assets/EndfieldRain-LICENSE.txt 和使用到的组件许可。

隔离工程位于 Research-SilkSoftBody/Unity。SDKModuleCheck.Run 用空场景和程序化曲面验证插件版本、参数传递、遮罩外一致性、干湿默认图像、织纹与雨滴时间变化。SharedRendererBuild.Run 验证 Windows 渲染包编译。测试图在 Probe 下，未做角色实测或性能基准。

## 回退

备份位于 Research-SilkSoftBody/Original。关闭 Unity，恢复其中原有的五个 Assets 文件与 Packages/packages-lock.json，移出 Packages/com.naelstrof.jigglephysics 和 Assets 下新增的 SilkFiber.cginc、EndfieldRain.cginc、EndfieldRain-LICENSE.txt 及对应 .meta 即可。若已有后续修改，应只撤销此次差异。

