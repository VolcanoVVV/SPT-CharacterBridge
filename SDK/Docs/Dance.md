# 舞蹈附属 MOD · 0.8.68.34

## 选择安装内容

将需要的 ZIP 解压到游戏根目录，保留内部路径。只使用角色工坊、语音、装备或渲染时，安装 Core 和自己的角色包即可。版本号之后的本地构建时间不影响包内路径。

| 需求 | 在 Core 之外安装 | 检查方法 |
| --- | --- | --- |
| 角色替换和日常动作 | 对应角色包（自带所需扩展） | 左 Ctrl + F11 打开工坊，面板外可拖动预览角色。N 不触发转盘。 |
| 单人跳舞 | Dance、兼容动作包 | 有可用动作时长按 N，滚轮换页，R 编辑，再选当前动作停止。 |
| 仅同步体型 | Fika.Core 和 CharacterBridge 的 Fika 包 | 核心联机插件只处理 BodyV1。 |
| 联机跳舞 | Dance、动作包、Fika.Core 和 DanceFika | 主机和参与跟跳的玩家安装匹配版本及相同动作。附近出现提示后按 F 跟跳。需要同步体型再加 Fika 包。 |

Dance 提供播放器和界面。ZIP 不附带角色、音乐和动作素材。使用已有的角色内嵌动作或通过 SPT 注册的动作库。缺少兼容动作时转盘可以不出现，先检查日志中的 `Dance add-on ready` 和 `Wheel catalog`。联机建议整队统一插件清单，混装房间尚未验证。

## 升级与回退

1. 关闭游戏和服务器，备份旧插件目录、角色包与配置。用同版本 Core 替换旧核心，原有 CharacterBridge.Fika.dll 需同时更新或移出插件扫描目录。旧版把舞蹈和体型同步合在一起。
2. 需要舞蹈时，确保 `BepInEx/plugins/CharacterBridge.Dance/` 内有 `CharacterBridge.Dance.dll`、`characterbridge-library.bundle` 和 `characterbridge-preview.bundle`。旧版核心目录里的这两个资源不能代替新目录中的文件。联机舞蹈 DLL 放在同一目录。
3. 保留原 `com.volcano.characterbridge.cfg` 和 `BepInEx/config/CharacterBridge/accounts/aid-<账号>/wheel.json`。附属 MOD 加载时才绑定舞蹈选项，沿用原配置键。附加位移数据优先读取 Dance 目录的 Travel，未建立该目录时读取原核心的 Travel。
4. 取消跳舞时先退出游戏，将整个 CharacterBridge.Dance 文件夹移出 BepInEx/plugins。工坊和体型同步可继续使用。回退到旧版时恢复成套备份，避免混用旧主插件与新附属插件。

## 开发与验收

- 核心 GUID 为 `com.volcano.characterbridge`。附属 MOD 的 GUID 为 `com.volcano.characterbridge.dance`，它依赖同版核心。两个联机插件分别为 `com.volcano.characterbridge.fika`、`com.volcano.characterbridge.dance.fika`。
- 核心统一处理 EFT 输入钩子、普通视角、骨架和工坊输入。舞蹈插件通过内部 IPerformance 接口接入帧更新和渲染，独立管理转盘、音频、道具、镜头、动作库和跟跳。共享 SDK 继续支持制作动画。普通角色扩展仍然只引用主插件。直接调用原 ActionBus、DanceInput 或 Emote 的第三方代码须改为引用 Dance 并声明依赖。
- 默认执行 `./Kit.ps1 -Step Client`。添加 `-WithDance` 生成独立的附属包。生成动作资源后才能用 `-SkipUnity` 复用它们。指定 `-FikaDll` 可另编译相应的联机包。构建只读取本地游戏引用。
- 在菜单和藏身处各检查一次预览、音量及镜头恢复。分别用跳跃、蹲下、趴下打断，松开后再次长按 N。检查打开工坊、失焦、退出战局后光标与装备恢复。再移出附属目录重启，验证 N 键和舞蹈设置均已释放。
