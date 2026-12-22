# Volcano-CharacterBridge

Copyright © 2026 VolcanoVVV and contributors. Framework and SDK sources under GPL-3.0-only. Optional RolePacks are separately licensed.
Contributors include SakurabaMio (equipment visibility and character switching, PRs #1 and #2).
Sources and credits: https://github.com/VolcanoVVV/Volcano-CharacterBridge

# CharacterBridge 第三方组件与素材声明

框架与 SDK 采用 GPL-3.0-only。可选角色扩展沿用 RolePacks/LICENSE.md 中的独立许可。随附的原始许可证保留各自的署名、授权及免责条款。统一随包附上本清单，方便单独转发增量包。具体组件以该包实际包含的内容为准。

| 组件与作者 | 项目中的用途 | 原始许可 |
| --- | --- | --- |
| UnityMMDTools · Candidum Games | Author/materials.py 的透明度检测改编、Author/UMT 的三个映射表 | [MIT 代码](Original/UnityMMDTools-LICENSE.txt) · [MIT 映射表](Original/UMT-LICENSE.md) |
| EZSoftBone · Ethan Zack | Unity/Assets/Runtime/EZ 和编译进客户端的软骨逻辑 | [MIT](Original/EZSoftBone-LICENSE.txt) |
| Jiggle Physics 10.3.1 · Naelstrof | Unity/Packages/com.naelstrof.jigglephysics 的软体物理 | [MIT](Original/JigglePhysics-LICENSE.md) |
| lilToon · lilxyzw | LilLayers.cginc 的色阶、边缘光和对应编译结果 | [MIT](Original/lilToon-LICENSE.txt) |
| Arknights-Endfield-MME-Shader · 克里斯提亚娜 | EndfieldRain.cginc 的雨滴时序、覆盖、法线算法改编 | [MIT](Original/EndfieldRain-LICENSE.txt) · [上游第三方声明](Original/EndfieldRain/THIRD_PARTY_NOTICES.md) · [上游素材边界](Original/EndfieldRain/ASSET_LICENSE_BOUNDARY_CN.md) |
| Endfield_Character_Rendering · TheOnlyProblem | EF30.cginc 中 LightningHair 各向异性反光的改编 | [MIT](Original/Endfield-MIT.txt) |

上述说明亦覆盖 ShaderSources 中的固定快照、游戏覆盖、生成的角色着色器及实际含有这些代码的编译产物。UnityMMDTools 的资源和透明度算法对应 [db35d9c](https://github.com/CandidumGames/UnityMMDTools/tree/db35d9cb80ad57a8b2cbd40ad737a3c7bbe2d6c4)。雨水部分对应 [f9e9093](https://github.com/chris0214/Arknights-Endfield-MME-Shader/tree/f9e90932a25678101e3e28a8d91663fa0706a4ed)。上游声明描述的是上游工程，不表示该工程中的全部第三方资源随 CharacterBridge 分发。另见 [Endfield_Character_Rendering](https://github.com/congyuxiaoyoudao/Endfield_Character_Rendering)。

游戏自带的 DissonanceVoip（含 NAudio 接口）、游戏本体、SPT、BepInEx、Harmony、WTT、Fika、Unity、Blender 及其他外部依赖仍适用各自条款。仅调用外部接口不会使其成为本项目原创部分。若另行捆绑依赖，请核对版本和再分发条件并补入原始声明。

角色、模型、动作、贴图、音频、字体等素材须逐项核实原作者和权利范围。第三方代码的 MIT 许可不提供游戏素材授权。保留角色包内已有作者说明。本清单不证明任何素材已获公开分发或商业使用许可。
