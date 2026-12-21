# SPT CharacterBridge

**第一作者 / Lead author**　[VolcanoVVV](https://github.com/VolcanoVVV)　·　**源码基线**　0.8.68.18　·　**目标环境**　SPT 4.1.6 / EFT 40743

CharacterBridge 让 SPT 角色包使用独立的展示骨架、表情、服装和渲染效果。客户端负责运行时加载与动画，服务端负责头部和服装注册，Unity SDK 提供从 PMX 检查、材质与物理配置到导出验证的制作流程。

## 0.8.68.18 · 角色工坊与渲染

感谢 [SakurabaMio](https://github.com/SakurabaMio) 贡献了[装备幻化（#1）](https://github.com/VolcanoVVV/SPT-CharacterBridge/pull/1)和[整套换装与实时预览（#2）](https://github.com/VolcanoVVV/SPT-CharacterBridge/pull/2)。 本次合并也将 0.8.68.17 的通用功能带到 GPL 源码版。

- 按 **左 Ctrl + F11** 打开[角色工坊](SDK/Docs/工坊与预览操作.md)。在角色页点「切换该角色」，或从列表选择一整套已解锁的外观。换头默认需要 WTT 换头组件。当前角色可单独刷新预览。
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
| [SDK/ServerTemplate](SDK/ServerTemplate) | SPT 服务端 C# 模板和 WTT 注册数据模板 |
| [SDK/Fika](SDK/Fika) | 可选联机适配插件 |
| [SDK/Author](SDK/Author) · [SDK/Tools](SDK/Tools) | Blender 与 Python 制作工具、动作包工具 |

## 首次构建

在 Windows 上准备 PowerShell 7、.NET 10 SDK、已激活的 Unity 2022.3.43f1（含 Windows 构建支持，D3D11）。准备自己的 SPT 安装，含 BepInEx 和 SPT 客户端依赖。编译服务端还需在 `SPT_Runtime/user/mods` 下安装 WTT-ServerCommonLib 3.0.8。制作角色时另需 Blender 5.3。

在仓库根目录打开 PowerShell 7。按实际安装位置修改路径，关闭此项目已打开的 Unity 编辑器。

```powershell
$env:CB_GAME = 'D:\SPT'
$env:CB_UNITY = 'D:\Unity\2022.3.43f1\Editor\Unity.exe'
./Build.ps1
```

脚本从源码构建并回读八个资源包，再编译主插件和服务端注册模板。编译结果留在仓库内，脚本不会写入游戏目录。

- **只编译客户端**　执行 `./Build.ps1 -CoreOnly`，可跳过服务端依赖。
- **包含联机适配**　执行 `./Build.ps1 -FikaDll 'D:\SPT\BepInEx\plugins\Fika\Fika.Core.dll'`，需自行提供兼容版本。
- **增量编译**　完成一次完整构建后，若未改 Shader 和眼部索引，可以使用 `./Build.ps1 -SkipUnity`。也可在 Unity 的 CharacterBridge 菜单中运行 Build Client Resources。
- **输出**　主插件和三个外部资源包在 `SDK/Stage/BepInEx/plugins/CharacterBridge`，另五个资源包嵌入主 DLL。服务端模板编译结果位于 `SDK/ServerTemplate/bin/Release`，实际角色插件由制作工具在替换占位符后生成。Stage 会保留旧文件，打包前请核对 Fika 等可选项。

## 制作与验证

首次构建后，在独立 SDK 副本中按照 [Unity SDK 速用指南](SDK/Docs/UnitySDK速用指南.md) 处理自备模型。也可参阅[制作实战](SDK/Docs/角色制作实战.md)、[身体适配](SDK/Docs/身体适配.md)、[环境光与观察设备](SDK/Docs/通用环境光与观察设备.md)和[目影 2.0](SDK/Docs/目影2.0.md)。

`SDK/ServerTemplate` 含占位符，不能直接安装。使用 `SDK/Kit.ps1` 为自己的模型生成带有唯一 ID 的服务端工程和资源包，再按制作指南进行回读和注册验证。角色专属实现、配置和注册数据不在开源范围内。

自动化检查入口见 [验证说明](VERIFY.md)。提交时请勿附带游戏文件、存档、个人配置、模型、动作、音乐或编译产物。

## 署名和许可

Copyright © 2026 VolcanoVVV。项目自有源码使用 [GNU GPL v3.0](LICENSE)，版本限定为 **GPL-3.0-only**。分发修改版时，请按许可证要求提供相应源码。项目署名见 [AUTHORS.md](AUTHORS.md)。第三方组件和改编代码的来源见 [THIRD_PARTY.md](THIRD_PARTY.md)。本项目不隶属于游戏开发商。源码仓库不提供游戏程序集、第三方模型、角色贴图、动作或音乐，使用相关素材请单独取得授权。
