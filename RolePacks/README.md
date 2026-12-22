# Volcano-CharacterBridge 角色扩展

本目录公开 8 个可选的 BepInEx 客户端扩展，供开发者查看角色的动态骨骼、衣物、装备和交互实现。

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

从 `SDK/Stage/BepInEx/plugins/CharacterBridgeRoles` 选择与自己角色包匹配的扩展。扩展不能代替服务端角色数据包。需要另行准备有使用权的角色资源。不要将插件 DLL 放入服务端 Roles 目录。

本目录保留原来的[非商业使用许可](LICENSE.md)。模型、贴图、语音和动作文件没有随源码发布。
