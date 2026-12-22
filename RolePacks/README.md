# Volcano-CharacterBridge 角色扩展

本目录公开 8 个随角色包安装的 BepInEx 客户端扩展，供开发者查看角色的动态骨骼、衣物、装备和交互实现。

| 角色 | 源码 |
| --- | --- |
| 鉴定师 | [Appraiser](Appraiser) |
| 达妮娅 | [Daniya](Daniya) |
| 伊芙琳 | [Evelyn](Evelyn) |
| 安魂曲 | [Lacrimosa](Lacrimosa) |
| 荧 | [Lumine](Lumine) |
| 露希尔 | [Luxier](Luxier) |
| 佩丽卡 | [Perlica](Perlica) |
| 伊冯 | [Yvonne](Yvonne) |

按[仓库构建说明](../README.md)设置环境变量，执行 `./Build.ps1 -WithRoles`。已完成完整资源构建后可加 `-SkipUnity`。所有项目直接引用仓库内的客户端，并声明对 `com.volcano.characterbridge` 的依赖。Daniya 的 Physics.json 是编译需要的物理控制定义。

## 玩家安装

将对应角色的 ZIP 解压到游戏根目录。若使用专属扩展，归档会同时写入以下两个位置。

- `SPT_Runtime/user/mods/CharacterBridge.Server/Roles/<ID>/` 存放角色数据与资源。
- `BepInEx/plugins/CharacterBridgeRoles/<ID>/` 存放本角色的 `LocalRole.<ID>.dll` 和许可文件。角色包不包含核心、共享服务端或舞蹈插件。

曾经安装过合集的玩家，请先关闭游戏，将插件目录下旧的同名 DLL 移到扫描目录之外，避免根目录和角色子目录同时加载。卸载时移出该角色对应的两个目录。多人使用时每台客户端都要安装对应扩展，SPT 资源分发不会自动安装 BepInEx 插件。

## 制作与批量重打包

- 登记表为 [RoleExtensions.txt](../SDK/Tools/RoleExtensions.txt)。新增专属项目时将 ID 按大小写登记，项目路径为 `RolePacks/<ID>/Role.csproj`。普通角色无需扩展。
- `Kit.ps1 -Step Build` 与 `-Step Repack` 按 ID 编译。直接使用 Unity 导出前，从仓库根执行 `./Build.ps1 -WithRoles`。缺少登记的 DLL 会中止打包。普通角色跳过编译。SDK 保留 `Build/<ID>-Server.zip` 文件名以兼容原有脚本。
- 已有公共服务端角色数据时，可以从仓库根执行以下命令。先按主说明构建一次核心并设置 CB_GAME 和 CB_UNITY。

```powershell
./SDK/Tools/New-RolePackages.ps1 -RolesDirectory 'D:\Staging\CharacterBridge.Server\Roles' -Id Appraiser,Lacrimosa
```

输出在 `SDK/Build/Characters/<时间戳>/`，每个 ID 一个 ZIP。脚本核对注册 ID、资源清单、扩展路径和本地编译文件的 SHA-256，并为这一批归档生成校验清单。扩展只从本地项目的 Release 输出读取。禁止将 DLL 放在角色模板和服务端数据目录。

本目录保留原来的[非商业使用许可](LICENSE.md)。模型、贴图、语音和动作文件没有随源码发布。
