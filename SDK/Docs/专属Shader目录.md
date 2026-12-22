# 专属 Shader 目录

从 CharacterBridge 0.8.68.16 起，材质工作室、FirstLook 和客户端装备风格按下表维护。收录依据是可复用的游戏材质实现、配套制作流程和对应角色工程。仅有单个角色的私有文件、通用算法的参数组合或概念实验，不单独列为游戏级实现。这里的版本号指 CharacterBridge 内部渲染版本。

| 游戏 | 稳定键 | 制作入口与特点 |
| --- | --- | --- |
| 明日方舟：终末地 | Endfield | [5.0](终末地Shader5.0.md) 独立材质、头发、皮肤、光照和雨水 |
| 绝区零 | Zenless | [4.0](绝区零Shader4.0.md) 双侧脸影、眼下亮区和面部曝光，兼容 [3.0](绝区零Shader3.0.md) 独立 PMX 材质工作室、脸影、虹膜、发影、五区 MatCap |
| 鸣潮 | WutheringWaves | [2.5](鸣潮Shader2.5.md) 眼线定位、五区色带与刘海投影 |
| 崩坏：星穹铁道 | StarRail | [二代](星穹铁道风格.md) 分层明暗、头部空间脸影、发丝与高光 |
| 崩坏3 | Honkai3 | [二代](崩坏3二代材质.md) 独立皮肤与甲片分区、明暗和高光 |
| 原神 | Genshin | [专用绘制与二代](原神与异环.md) 十行色带、脸部 SDF、暗部反射 |
| 异环 | Neverness | [定向绘制与二代](原神与异环.md) 衣料、发丝、皮肤分区与定向织物光泽 |

不同年代的角色存档可能使用早期版或其他路径。旧角色包不会因升级目录而自动换 Shader。绝区零 3.0 使用单独的 Zenless30.json，不能同时启用二代工作室的 RenderStyle。其余游戏按各自手册选择版本。

## 迁移旧项目

1. 从新版 SDK 的独立副本建立工作环境。先保留原配方、控制图和已验证的包。已有角色选取自己的 Recipe.asset。原 Presets 按名称匹配，保持稳定键和原材质布局编号。
2. 如果选中的风格已退出目录，工作室会提示重新选择或停用。核查贴图和槽位后才能保存新风格。旧 FirstLook 计划需重新 Inspect，手工迁移已核对的字段。旧项目继续用原工具也可重现旧版。
3. 装备的“跟随角色”和“通用”是控制选项。它们不计入七个游戏，也不会改写角色的嵌入式材质。没有匹配的游戏标签时，保留装备通用响应。
4. 更改后在工程副本中执行 Repack 和 Verify。核对游戏标签、角色 ID 和包依赖。使用同一角色、相机、光照对照。是否公开分发由项目和素材各自的许可决定。

## 后续扩展

开发者和 AI 应先完成专项着色逻辑、材质输入说明与测试角色。再更新 CBStyleProfile.Presets、CBGameShader 的稳定键、对应的 Gen2 文件与 Dispatch、专属覆盖和工作室入口。同步客户端 GearRendering 和 GearPass 的列表及响应，复验旧配置与通用回退。保留 Host1 锁定快照。CBShaderIsolation 在校验快照后只生成所选游戏的分支。

运行 CBStyleTests.CheckStudio、CBIsolationTests.Run、CBGameShaderTests.RainMatrix 和 CBGameShaderTests.ActorRainMatrix。目录变化时同步修改预期键集合和本页。每个游戏验证 Toon、Portrait 和关闭场景响应的 Portrait。打包前按[授权与发布检查](授权与发布检查.md)回读清单。
