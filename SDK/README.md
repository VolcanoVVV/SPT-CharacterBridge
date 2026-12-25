# Volcano-CharacterBridge 开发套件 · 0.9.0 · SPT 5.0.0 IL2CPP

5.0 main 使用 Unity 6000.5.7f1。客户端及资源构建见[构建与验证](../VERIFY.md)。请保留原有 Unity 2022 工程，旧版制作流程见 [4.1.6 历史版本](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/fd2d39a0b66a05e521c6339158fd0f140eb9e8c9)。

## 5.0 角色映射与质量检查

1. 在独立角色工作区执行 Scan，用 [Mapping.html](Mapping.html) 同时打开 Mapping.json 和 Inspection.json。扫描保留 PMX 原名和原始索引，识别 52 个主体与手指关节、左右眼和常用 Humanoid、Mixamo 别名。重名候选列在 `semantics.ambiguous`。只有中间脊柱 spine_03 允许留空插值。眼骨单独由 PerformancePlan.json 的 eyes 指定，-1 表示缺失。
2. 新工程会建议五元音、眨眼、嘴角、眉毛及唇宽通道。旧工程可以点「补充旧配置未定义的表情」，保留已填值和显式留空项。检查后保存，再扫描一次。已指定却重名、越界、含非有限值或没有位移的表情会阻止导出，缺少的可选通道可以留空。左右眨眼共用同一来源时按中线拆分。组合形变继续在表演配方中管理。
3. Unity 的 Starter.ValidateRole 和交互测试 Rifles 会从成品包的绑定姿势计算左右手掌心与五指指腹估计点（手腕局部坐标，米），并记录掌宽、上臂长、前臂长和肩至腕的理论距离范围。指腹估计沿末节方向延长 68%，与游戏握持求解一致。整个过程不改变模型比例。
4. 检查结果在 Unity 工程同级的 `Build/Validation/<角色编号>.json`。检查器逐个将 FacePose 通道从 0 设为 100，用 BakeMesh 测量最大顶点位移，结束时恢复权重。已映射通道低于 0.001 毫米、主手误差达到 0.1 毫米、副手达到 1 毫米、释放后骨骼位置误差达到 0.1 毫米或缩放未恢复都会失败。unavailable 表示未识别的可选通道。unreachableMm 是求解前超出手臂可达范围的距离。静态握持检查之外，Rifles 还会以 30、60、120 Hz 检查动态握持和镜头恢复。

从仓库根执行 `python -B SDK/Tests/TestSemantics.py` 可测试映射。完整双角色回归用 PowerShell 7 执行以下命令。工作区需包含 Profiles、ServerStage 和 role-bundles.sha256。

```powershell
./SDK/Tools/TestUnity6Interactions.ps1 -Editor $env:CB_UNITY -Workspaces @($daniya, $perlica) -VerifyInputs -ManagedCloth -WithRoles
```

编辑器回读验证接口和资源。台词播放时的实际口型、地图遮挡及持枪外观仍需在客户端验收。

## 4.1.6 历史说明 · 0.8.68.34

先从仓库根目录运行 `./Build.ps1` 生成资源与独立服务端。编译依赖、角色模型及玩家设置需自行准备。

**当前版** [独立服务端、角色迁移与 Voice V1](Docs/Independent.md) · SPT 4.1.6。旧教程中的 WTT、每角色 DLL 和传统服务端参数仅适用于旧包。

本副本含 [异环与通用方向脸影的室内光照升级](Docs/FaceScene.md)，支持 Lighting 3.0 和 FaceLighting V1。

[通用描线与眼眶保护](Docs/分区描线.md)

[环境接入与实测](Docs/Environment1.md) · [环境接口与维护复盘](Docs/EnvironmentMaintenance.md) · [着色器示例](Examples/WeatherStyle.cginc) · [插件示例](Examples/WeatherExample.cs)

[基础框架使用指南](Docs/Foundation1.md) · [开发者与 AI 维护手册](Docs/FoundationMaintenance.md) · [可编译的扩展示例](Examples/FoundationExample.cs)

[先读兼容协议、角色发布与回归指南](Docs/Compatibility1.md) · [API 示例](Examples/WorkshopExample.cs)

[4.0 面部光照与遮罩制作](Docs/绝区零Shader4.0.md)

> GitHub 源码版请先在仓库根目录运行 ./Build.ps1 -CoreOnly，再使用本目录的角色制作工具。使用 [RolePacks](../RolePacks/README.md) 的角色在导出时自动附带匹配的客户端扩展。编译资源和素材不随源码分发。

[专属 Shader 目录](Docs/专属Shader目录.md) · [隔离测试与维护](Docs/游戏着色隔离与制作复盘.md) · [眼部、暗场与语音口型](Docs/眼部暗场与语音口型.md)

[二代游戏专属 Shader · 制作、比较、回退](Docs/二代游戏着色器.md) · [AI 工作流](Docs/AI角色制作工作流.md) · [速用指南](Docs/UnitySDK速用指南.md)

[眼部渲染 2.0 与目影模式](Docs/目影2.0.md)

[角色工坊、面板外操作与舞蹈预览](Docs/工坊与预览操作.md)

[眼部渲染与动态眼神](Docs/眼部系统.md)

[身体适配、倍率和多人同步](Docs/身体适配.md)

[动作惯性与眨眼回弹](Docs/动作惯性.md)

[通用环境光、夜视与热成像](Docs/通用环境光与观察设备.md)

**从这里开始**　[Unity SDK 速用指南](Docs/UnitySDK速用指南.md) · [AI 角色制作工作流](Docs/AI角色制作工作流.md)

新角色完成 Build 后，可通过 FirstLook.ps1 核对材质槽、渲染 12 张预览并保存风格。已有 RenderStyle 的工程请直接使用 Unity 材质工作室。

[手部接触与动作重定向 2.0](Docs/手部接触与动作重定向.md)

[通用装备适配 2.0](Docs/通用装备适配.md)

[镜头注视、背负模型与动作恢复](Docs/注视与动作恢复.md)

[三场景光照、角色工坊和 SDK 试灯](Docs/三场景光照.md)

[终末地通用材质与随包调节项](Docs/终末地渲染.md) · 第 13 版

[战局面部光照与转头检查](Docs/战局面部光照.md) · WaveFace 修订版

[鸣潮色调、场景光与绒毛](Docs/鸣潮色调.md) · 新建鸣潮预设默认启用。既有角色需重新打包材质。

[角色工坊、旧版 F12 入口与舞蹈输入](Docs/角色工坊.md)

旧版文档里的通用和角色 F12 参数现已移入角色工坊。按左 Ctrl + F11 直接打开，原配置键保留。

[鸣潮分区描线与局部线宽](Docs/分区描线.md)

[角色预览首帧与兼容性](Docs/预览首帧.md)

[通用透眉 2.0 与 F12 参数](Docs/通用透眉.md)

[本地角色物理参数与 F12 迁移](Docs/本地物理参数.md)

[鸣潮风格面部光影与标定](Docs/鸣潮面部光影.md) · [角色表演工作流](Docs/角色表演.md) · [本地表演编辑器](表演编辑器.html) · 新建 PMX 工程默认启用。使用原有项目先阅读兼容说明。

**[开始制作 · 离线命令生成器](开始制作.html)**　[中文接手指南与排错](Docs/中文接手指南.md)

解压完整源码包后双击「开始制作.html」。在 PowerShell 7 中按步骤执行，中文参数与原英文参数均可使用。

[材质工作室 · 风格选择、自动贴图与材质生成](Docs/ShaderStudio.md)

[通用外轮廓与场景光照](Docs/外轮廓与场景光照.md) · [原版与兼容骨架动作](Docs/原版与兼容骨架动作.md)

菜单轮盘按打开时的预览视图选择动作。战局与菜单共用动作目录，预览不会向联机端广播。

[PMX 材质升级与透明雨衣教程](Docs/PMX透明材质.md) · 新建映射默认按材质槽检测透明度并内嵌 Shader。

先读 [角色制作实战](Docs/角色制作实战.md)。运行 [静态检查](Author/audit.py) 核对输入与成品。旧版 [图文参考](Guide.html) 可辅助查阅界面。需要转换角色时，在解压后的此目录运行 Kit.ps1。离线编辑器为 [Mapping.html](Mapping.html)。纯文本教程见 [Guide.md](Guide.md)。

## 角色边界

通用核心、角色资源和可选本地扩展分开构建。只有独特的运行逻辑需要随角色提供本地扩展。Client 与 Unity/Assets/Runtime 不能依赖单个角色名、索引或几何校准。通用 API 见 Unity/Assets/Runtime/RoleModule.cs，编辑器配方接口见 Unity/Assets/Editor/RoleAuthoring.cs。历史示例和测试只用于参考。模型包不能指定需加载的程序集或类型。

## 交付目录

|路径|职责|
|---|---|
|Kit.ps1、TestRegistration.ps1|扫描、生成角色数据包、回读验证、隔离服注册，客户端另行构建|
|Author|PMX 读取、映射、分件和展示数据导出。upper 与 hand 的标定表对应 EFT 40743|
|Unity/Assets/Editor|Starter、StarterHost、BuildBridge、CharacterRecipe、PackExporter、材质与动作编辑工具|
|Unity/Assets/Runtime|共享 C# SDK，Unity 和客户端编译同一份源码。Rig、Presentation、Portrait、地面适配、可穿戴、轮盘和表情等|
|Unity/Assets/Scripts|仅用于兼容序列化的分件字段，实际运行逻辑由游戏宿主提供|
|Unity/Assets/*.shader 及 *.cginc|Toon、Portrait、Host、查找表采样、雨水、局部材质及角色阴影|
|Client|BepInEx 主插件。Plugin、ServerAssets、PresentationLayer、RoleBindings、WheelController、Wearables 等|
|Dance|[可选舞蹈附属 MOD](Docs/Dance.md)，使用 `./Kit.ps1 -Step Client -WithDance` 构建|
|Fika、DanceFika|体型同步与舞蹈同步，编译时用 `-FikaDll` 指定 Fika.Core.dll|
|ServerTemplate|角色数据模板。Build 只生成 ServerTemplates 下的数据|
|Examples/RoleSettings.json|专属 F12 材质滑块样例。替换 label 和 slot 后使用|
|Tests、Docs/Notes、Tools|历史测试入口、专题笔记、扩展工具源码。历史测试依赖各自的场景和包，不作为 Kit.ps1 的前置步骤|
|Docs/Verification.md|0.8.28 的历史构建、回读与注册测试记录|

## 版本和内容界限

当前独立注册适配 SPT 4.1.6 与 EFT 40743。游戏、SPT、Unity、Blender 和第三方角色原件需自行准备，联机扩展另需 Fika。历史笔记中的路径、旧指令、渲染方式与数值只适用于记录时的工程，首次构建请按新版实战教程操作。

保留第三方组件的说明和许可，详见 Unity/Assets/Runtime/EZ/LICENSE.txt、Unity/Assets/lilToon-LICENSE.txt、Unity/Assets/EndfieldRain-LICENSE.txt 及 Unity/Packages 下的依赖说明。源码打包不改变原作者对代码、角色、纹理、声音及其他资源的许可。分发前按各自许可核对。不要直接重新打包已构建过的整个工程。

开发工具与游戏安装包分开。正式发布只取已验证的成品 ZIP，并附带必要的授权和版本说明。默认构建不包含动作包、音乐或游戏存档。


[星穹铁道风格](Docs/星穹铁道风格.md) · [鸣潮 Shader 2.5](Docs/鸣潮Shader2.5.md) · [终末地 Shader 4.3](Docs/终末地Shader4.3.md) · [注册测试与临时文件](Docs/工作区清理.md)
