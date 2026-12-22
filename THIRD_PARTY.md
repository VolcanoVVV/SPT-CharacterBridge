# 第三方组件与来源

下列组件、参考实现及其改编部分保留原作者的许可声明。相同来源的示例副本适用相同说明。

| 组件 | 使用范围 | 原作者与许可证 |
| --- | --- | --- |
| EZSoftBone | SDK/Unity/Assets/Runtime/EZ | Ethan Zack · [MIT](SDK/Unity/Assets/Runtime/EZ/LICENSE.txt) |
| Jiggle Physics 10.3.1 | SDK/Unity/Packages/com.naelstrof.jigglephysics | Naelstrof · [MIT](SDK/Unity/Packages/com.naelstrof.jigglephysics/LICENSE.md) |
| UnityMMDTools | [映射数据及版本](SDK/Author/UMT/README.md)与 PMX 材质检测移植 | Candidum Games · [映射许可](SDK/Author/UMT/LICENSE.md) · [材质许可](SDK/Author/UnityMMDTools-LICENSE.txt) |
| lilToon | LilLayers.cginc 及对应示例 | lilxyzw · [MIT](SDK/Unity/Assets/lilToon-LICENSE.txt) |
| Endfield_Character_Rendering | [发丝纵向高光算法与来源](SDK/Docs/终末地Shader3.0.md) | TheOnlyProblem · [MIT](SDK/Docs/Endfield-MIT.txt) |
| Arknights-Endfield-MME-Shader | EndfieldRain.cginc 的雨滴算法及对应示例 | 克里斯提亚娜 · [MIT](SDK/Unity/Assets/EndfieldRain-LICENSE.txt) |

游戏、Unity 编辑器、SPT、BepInEx、可选的 Fika 和 Blender 由使用者另行安装。仓库中用于 Unity 序列化的简化类型只声明构建所需字段，运行时的游戏实现来自本机依赖。

角色名和游戏名用于标识兼容对象。仓库不含角色专属实现、模型、原始贴图或音视频。制作工具使用的 `SDK/Author/View.png` 是调色查找表。

## 发布时的许可文件

[随包清单](SDK/CharacterBridge-Licenses/THIRD_PARTY_NOTICES.md)列出改编代码和原始声明，包括雨水模块的来源。Build.ps1 校验并复制整个 CharacterBridge-Licenses 目录，分发时请保留该目录。修改 GPL 程序时需同时处理相应源码的提供。换头由 CharacterBridge.Server 处理，语音分析在编译时引用本机 DissonanceVoip.dll，仓库不提供这些依赖。
