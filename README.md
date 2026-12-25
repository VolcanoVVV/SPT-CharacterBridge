# Volcano-CharacterBridge

**第一作者 / Lead author**　[VolcanoVVV](https://github.com/VolcanoVVV)　·　**开发版**　0.9.0 P5 Workshop　·　**目标环境**　SPT 5.0.0 / EFT 1.3.5.48982

当前 main 为 SPT 5.0 IL2CPP 开发主线，包含角色工坊、战局姿态与口型、可选舞蹈以及 [SDK 角色映射与质量检查](SDK/README.md)。Unity 6000.5.7f1 已验证客户端资源构建及佩丽卡、达妮娅的独立回读。[构建与验证](VERIFY.md) · [移植计划](MIGRATION-5.0.md)

P5 Workshop 仅供开发验证。账号选择、自定义和总览已确认 Portrait 实机显示。按 **左 Ctrl + F11** 打开角色工坊。新配置默认开启总览绑定，沿用旧配置时请检查「诊断 → 总览绑定」。切换套装或语音会写入服务端档案，请先备份。P5.1 至 P5.8 已完成离线回归。战局已验证达妮娅第一人称相机提交和正常离场释放。环境设备、语音及可选 [Dance](SDK/Docs/Dance.md) 等待[合并实机验收](VERIFY.md#p58--离线回归与合并实机验收)。验证包与旧版共用插件 GUID，请在独立的 5.0 测试环境使用。[4.1.6 源码快照](https://github.com/VolcanoVVV/Volcano-CharacterBridge/tree/fd2d39a0b66a05e521c6339158fd0f140eb9e8c9) 可从历史提交获取。

## 4.1.6 历史功能与构建说明

Volcano-CharacterBridge 让 SPT 角色包使用独立的展示骨架、表情、服装和渲染效果。客户端负责运行时加载与动画，服务端负责角色注册、换装和语音保存，Unity SDK 提供从 PMX 检查、材质与物理配置到导出验证的制作流程。

## 0.8.68.34 · 跳舞改为可选附属 MOD

首次安装将 Core 和想使用的角色包解压到游戏根目录。需要跳舞时，再解压 Dance 并准备兼容的动作包。单装 Core 时不会接管 N 键，也不会加载动作库。角色工坊、表情、语音、装备、待机和普通视角切换继续由核心提供。

| 包名 | 用途 | 依赖 |
| --- | --- | --- |
| Core | 客户端、API、渲染与公共服务端 | SPT 4.1.6 |
| Dance | 长按 N 打开转盘，R 编辑，提供动作播放、预览、音乐与镜头 | Core、可用动作 |
| Fika | 联机体型同步 | Core、Fika.Core |
| DanceFika | 舞蹈同步和附近跟跳 | Core、Dance、Fika.Core |

**从旧版升级时请替换原主插件。** 装有旧 CharacterBridge.Fika.dll 时也需同步更新或停用。旧联机插件包含舞蹈同步逻辑。卸载舞蹈只需在退出游戏后移出 `BepInEx/plugins/CharacterBridge.Dance` 目录。详见[升级、卸载与联机说明](SDK/Docs/Dance.md)。

## 独立服务端与角色工坊

- 主插件 GUID 为 `com.volcano.characterbridge`。首次启动时，如果新配置不存在，会复制旧的 `volcano.characterbridge.cfg` 并保留原件。旧 GUID 仅用于满足以前的依赖声明。升级时请替换旧版 DLL，避免同时加载两套框架。
- [独立服务端与 Voice V1](SDK/Docs/Independent.md) 统一从 `SPT_Runtime/user/mods/CharacterBridge.Server/Roles/<ID>` 注册角色。框架不再依赖 WTT。工坊能单独切换 PMC 语音，换装保留当前声音。旧角色迁移前请备份，避免重复注册。
- 每个角色只需安装对应的角色包。需要专属代码时，包内已包含该角色的客户端扩展和许可。多人游戏的每个客户端都要安装相应角色包。
- [Lighting 3.0](SDK/Docs/Lighting3.md)、[室内脸影](SDK/Docs/FaceScene.md) 和 [SDK 兼容性检查](SDK/Docs/Compatibility1.md) 随源码提供。

## 角色工坊与渲染

感谢 [SakurabaMio](https://github.com/SakurabaMio) 贡献了[装备幻化（#1）](https://github.com/VolcanoVVV/Volcano-CharacterBridge/pull/1)和[整套换装与实时预览（#2）](https://github.com/VolcanoVVV/Volcano-CharacterBridge/pull/2)。

- 按 **左 Ctrl + F11** 打开[角色工坊](SDK/Docs/工坊与预览操作.md)。在角色页点「切换该角色」，或从列表选择一整套已解锁的外观。由独立服务端保存整套外观。当前角色可单独刷新预览。
- 「装备幻化」隐藏穿戴、保留武器。「一键隐藏装备」还会隐藏收纳武器。两种模式都保留原来的 12 个部位设置，手持物和物品属性不变。
- [7 套游戏着色方案](SDK/Docs/专属Shader目录.md)按游戏隔离编译，包括[终末地 5.0](SDK/Docs/终末地Shader5.0.md)和[绝区零 3.0](SDK/Docs/绝区零Shader3.0.md)。支持[表面雨水](SDK/Docs/表面雨水.md)、眼眶描边保护、极暗环境补光和前臂扭转修正。
- [语音口型](SDK/Docs/眼部暗场与语音口型.md)可跟随角色台词和游戏 VOIP。离线麦克风按键默认未绑定，需用户自行启用。
- 首次升级请完整运行 Build.ps1。构建会校验并复制 [GPL 和第三方声明](SDK/CharacterBridge-Licenses/THIRD_PARTY_NOTICES.md)。请使用自备游戏依赖和有权使用的素材。

## 崩坏3 Shader 更新

[二代崩坏3材质指南](SDK/Docs/崩坏3二代材质.md)介绍了如何在 PMX 工程中启用 `Honkai3`。脸部阴影随光源方向变化，眼部保留原贴图细节。头发使用带状高光，金属和织物分别控制反射。效果可在关闭 Bloom 时检查。

首次构建会按材质名初始化分区。已有配方保留手动设置，选择二代「经典卡通/崩坏3」并重新打包后生效。

## 0.8.68.3 源码更新

- [终末地 Shader 4.3](SDK/Docs/终末地Shader4.3.md) 在 4.2 配方上加入银发提亮、发丝柔光、发梢透明和渐隐长度。发梢透明需要有效的发束标记和延迟合成。既有角色沿用原配方，启用新效果后需要重新打包。
- 工坊「通用设置 → 渲染」支持按实际取景调节描边。默认近景倍率为 1.22，按 60° 垂直视角换算，在 2 米处恢复原宽，12 米处淡出。关闭「描边随距离变化」可恢复旧策略。
- [鸣潮 2.5](SDK/Docs/鸣潮Shader2.5.md) 和[星穹铁道](SDK/Docs/星穹铁道风格.md) 提供各自的材质和制作流程。新配置默认使用 [Shader 目影](SDK/Docs/目影2.0.md)，保留已有选择。
- 工坊「装备渲染」默认使用半写实 NPR，自动配色默认关闭。新增装备着色器嵌入客户端。升级源码后先完整构建一次，再使用增量编译。
- [手部接触与动作重定向](SDK/Docs/手部接触与动作重定向.md) 补充近战、医疗、换弹和副手道具的握点跟随与释放。

## 源码入口

| 目录 | 内容 |
| --- | --- |
| [SDK/Client](SDK/Client) | BepInEx 主插件、角色选择、动作、装备适配与环境光照 |
| [SDK/Unity/Assets/Runtime](SDK/Unity/Assets/Runtime) | 客户端和编辑器共享的骨骼、物理、渲染和眼部控制 |
| [SDK/Unity](SDK/Unity) | Unity 工程、编辑器工具、Shader 源码、资源构建与测试 |
| [SDK/SharedServer](SDK/SharedServer) | 独立角色注册和工坊保存接口 |
| [SDK/ServerTemplate](SDK/ServerTemplate) | 角色包数据模板 |
| [SDK/API](SDK/API) | 工坊、环境与角色扩展 API |
| [RolePacks](RolePacks) | 8 个可选客户端扩展 |
| [SDK/Dance](SDK/Dance) | 独立舞蹈客户端 |
| [SDK/Fika](SDK/Fika) | 体型同步 |
| [SDK/DanceFika](SDK/DanceFika) | 舞蹈同步 |
| [SDK/Author](SDK/Author) · [SDK/Tools](SDK/Tools) | Blender 与 Python 制作工具、动作包工具 |

## 首次构建

在 Windows 上准备 PowerShell 7、.NET 10 SDK、已激活的 Unity 6000.5.7f1（含 Windows 构建支持，D3D11）。准备自己的 SPT 5.0.0 安装，含 BepInEx 6、IL2CPP interop 和 SPT 客户端依赖。编译服务端需要同一游戏安装的 SPT 5.0.0 RELEASE 服务端程序集。制作角色时另需 Blender 5.3。

在仓库根目录打开 PowerShell 7。按实际安装位置修改路径，关闭此项目已打开的 Unity 编辑器。

```powershell
$env:CB_GAME = 'D:\SPT'
$env:CB_UNITY = 'D:\Unity\6000.5.7f1\Editor\Unity.exe'
./Build.ps1
```

默认构建回读 6 个核心资源包，编译主插件、API 和独立服务端。编译结果留在仓库内，脚本不会写入游戏目录。

- **同时构建跳舞附属 MOD**　执行 `./Build.ps1 -WithDance`，额外回读动作库与预览资源，单独生成 Dance 包。
- **制作带扩展的角色包**　`./Build.ps1 -WithRoles` 为 Unity 预编译[已登记的扩展](RolePacks/README.md)。导出角色时自动合入对应 DLL。
- **只编译客户端**　执行 `./Build.ps1 -CoreOnly`，可跳过服务端依赖。
- **联机适配**　P5 Workshop 构建暂不接受 `-FikaDll`。Fika 和 DanceFika 需要匹配的 5.0 版本后再单独接入。
- **增量编译**　完成一次完整构建后，若未改 Shader 和眼部索引，可以使用 `./Build.ps1 -SkipUnity`。也可在 Unity 的 CharacterBridge 菜单中运行 构建客户端资源。
- **输出**　每次构建在 `SDK/Build/Packages/<版本号>-<时间戳>/` 生成所选 ZIP 和对应的解压目录。包内已含许可声明。脚本会逐包检查文件和程序集依赖。

## 制作与验证

首次构建后，在独立 SDK 副本中按照 [Unity SDK 速用指南](SDK/Docs/UnitySDK速用指南.md) 处理自备模型。也可参阅[制作实战](SDK/Docs/角色制作实战.md)、[身体适配](SDK/Docs/身体适配.md)、[环境光与观察设备](SDK/Docs/通用环境光与观察设备.md)和[目影 2.0](SDK/Docs/目影2.0.md)。

`SDK/ServerTemplate` 含占位符，不能直接安装。使用 `SDK/Kit.ps1` 为自己的模型生成带有唯一 ID 的角色数据包，再按制作指南进行回读和注册验证。仓库不含玩家配置、素材原件或成品角色包。

自动化检查入口见 [验证说明](VERIFY.md)。提交时请勿附带游戏文件、存档、个人配置、模型、动作、音乐或编译产物。

## 署名和许可

Copyright © 2026 VolcanoVVV。[角色扩展](RolePacks/LICENSE.md)沿用独立的非商业使用许可。框架与 SDK 源码使用 [GNU GPL v3.0](LICENSE)，版本限定为 **GPL-3.0-only**。分发修改版时，请按许可证要求提供相应源码。项目署名见 [AUTHORS.md](AUTHORS.md)。第三方组件和改编代码的来源见 [THIRD_PARTY.md](THIRD_PARTY.md)。本项目不隶属于游戏开发商。源码仓库不提供游戏程序集、第三方模型、角色贴图、动作或音乐，使用相关素材请单独取得授权。
