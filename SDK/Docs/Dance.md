# 单机动作附属插件 · 0.9.0 开发验证版

适用于 SPT 5.0.0 正式版与 Unity 6000.5.7f1。当前只验证单机路径，Fika 和 DanceFika 等待后续适配。请勿混装 4.1 的 DLL 或 Unity 2022 资源。

## 5.0 安装和使用

1. 从仓库根执行 `./Build.ps1 -GameDir $game -Editor $editor -WithDance`。Core 和 Dance 各自生成 ZIP。对于导出时去掉水平移动的旧动作，追加 `-TravelDirectory $travel`，其中 `$travel` 指向本地持有的 CBX 文件目录。目录中的 `.xz` 文件经格式、范围、闭环及哈希检查后打入 Dance ZIP 的 `BepInEx/plugins/CharacterBridge.Dance/Travel`。已有匹配的八份 Unity 6 资源时可用 `-SkipUnity`。
2. 关闭测试客户端，将同版 Core 和 Dance 按 ZIP 内部结构安装。客户端附属目录为 `BepInEx/plugins/CharacterBridge.Dance`。Core 单独安装时不占用 N 键。
3. 角色和动作包分别由服务端注册。动作键使用 `characterbridge/actions/*.bundle`，资源放在 `SPT_Runtime/user/mods` 下对应模组中。Dance ZIP 不含动作、模型或音频。更新动作包前关闭服务端和客户端，重新启动后核对校验与加载日志。
4. 日志依次检查 `Dance add-on ready`、`Action library ready` 与 `Wheel catalog`。`travel=N` 表示该动作包恢复了 N 条位移。只匹配原始单轨字节的 SHA256，已有横向移动的动作不会叠加。没有兼容动作时不能打开转盘。专属待机不会出现在其他角色的动作列表。
5. 长按 N 打开，滚轮换页，R 编辑，再次选择正在播放的动作停止。左 Ctrl + F11 设置镜头、注视、装备隐藏、表情策略、缩略图、悬停预览和音量。音频距离只影响带有距离信息的其他舞者，本人独舞保持设定音量。
6. 轮盘按账号存储在 `BepInEx/config/CharacterBridge/accounts/aid-<账号>/wheel.json`。切换或回退之前请备份配置。卸载附属插件时关闭客户端并将整个附属目录移出插件目录。

合并实机验收见 [VERIFY.md](../../VERIFY.md)。以下保留旧环境说明供回退参考。

# 4.1.6 历史说明 · 0.8.68.34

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
3. 保留原 `com.volcano.characterbridge.cfg` 和 `BepInEx/config/CharacterBridge/accounts/aid-<账号>/wheel.json`。附属 MOD 加载时才绑定舞蹈选项，沿用原配置键。每条动作先读取 Dance 目录的 Travel，缺少匹配文件或文件无效时再检查原核心的 Travel。
4. 取消跳舞时先退出游戏，将整个 CharacterBridge.Dance 文件夹移出 BepInEx/plugins。工坊和体型同步可继续使用。回退到旧版时恢复成套备份，避免混用旧主插件与新附属插件。

## 开发与验收

- 核心 GUID 为 `com.volcano.characterbridge`。附属 MOD 的 GUID 为 `com.volcano.characterbridge.dance`，它依赖同版核心。两个联机插件分别为 `com.volcano.characterbridge.fika`、`com.volcano.characterbridge.dance.fika`。
- 核心统一处理 EFT 输入钩子、普通视角、骨架和工坊输入。舞蹈插件通过内部 IPerformance 接口接入帧更新和渲染，独立管理转盘、音频、道具、镜头、动作库和跟跳。共享 SDK 继续支持制作动画。普通角色扩展仍然只引用主插件。直接调用原 ActionBus、DanceInput 或 Emote 的第三方代码须改为引用 Dance 并声明依赖。
- 默认执行 `./Kit.ps1 -Step Client`。添加 `-WithDance` 生成独立的附属包。生成动作资源后才能用 `-SkipUnity` 复用它们。指定 `-FikaDll` 可另编译相应的联机包。构建只读取本地游戏引用。
- 在菜单和藏身处各检查一次预览、音量及镜头恢复。分别用跳跃、蹲下、趴下打断，松开后再次长按 N。检查打开工坊、失焦、退出战局后光标与装备恢复。再移出附属目录重启，验证 N 键和舞蹈设置均已释放。
