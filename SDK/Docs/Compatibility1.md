# CharacterBridge Compatibility 1.0

适用客户端 0.8.68.33，稳定扩展 API 1.0.0，公共服务端 2.0.0。验证目标为 Windows x64、Unity 2022.3.43f1、SPT 4.1.6。框架版本、包格式、着色接口和角色自己的更新版本各自独立。

## 玩家升级

1. 正常退出游戏和 SPT 服务端。备份原客户端。客户端核心与服务端分别安装到各自游戏根目录。客户端的 CharacterBridge.dll 和 CharacterBridge.API.dll 必须同目录，各保留一份。公共服务端位于 SPT_Runtime/user/mods/CharacterBridge.Server。
2. 备份旧目录和档案，按[独立注册说明](Independent.md)安装数据包到 Roles/<ID>。同一 ID 仅保留一种注册方式。旧插件仍需原来的依赖，工坊整套换装需独立服务端成功注册。
3. 启动服务端检查每个角色 6/6 外观与 2/2 商人供应。进游戏打开角色预览。左 Ctrl + F9 显示已发现的角色包、格式与跳过原因，Page Up / Page Down 翻页。按键在诊断设置中可改。左 Ctrl + F11 检查工坊参数，左 Ctrl + F6 检查光照。未被服务端发布的包不会列在客户端报告里。
4. 复测已有套装、第一人称手部、第三人称跑步、舞蹈、换装、表情与重启保存。若只在某个视角出错，记录角色 ID、扩展版本、相机与动作状态。日志在 BepInEx/CharacterBridge-Portrait.log，发给他人前去除个人路径和身份信息。更换角色文件后重启两端。

## 创作者工作流

使用同一份 SDK，先读 VERSION。保持既有角色 ID、作者 namespace、控制项 ID、包键、宿主选择器和注册记录不变。沿用旧环境时先备份工程。SDK 可以独立导出数据包，无须向玩家提供编译工具。

在 SDK 目录以 PowerShell 7 执行以下命令。CB_BLENDER、CB_UNITY 与 CB_GAME 分别指向 Blender、Unity 可执行文件和测试游戏根目录。第一次扫描后先检查 Mapping.json，再执行 Build。

~~~powershell
./Kit.ps1 -Step Scan -Role Nova01 -Pmx D:/Models/Nova01.pmx
./Kit.ps1 -Step Build -Role Nova01 -Pmx D:/Models/Nova01.pmx
./Kit.ps1 -Step Verify -Role Nova01
./Tools/TestRoleZip.ps1 -Archive Build/Nova01-Server.zip -Id Nova01
./TestRegistration.ps1 -Role Nova01 -KeepTest
~~~

- 配方变更使用 Repack，再 Verify。新建标准角色默认只发布 Build/<ID>-Server.zip 与对应的 <ID>-SHA256.txt。ZIP 中包括角色资源、数据库、清单和许可声明。不要把整个 Build、Stage、框架 DLL 或他人的角色一起分发。
- 共享注册使用 CharacterBridge.Server.json 第 1 版。标准角色只带数据，保留旧项目的原始工程。语音格式见[独立注册说明](Independent.md)。
- 注册器验证每个角色的资源、ID 和依赖，再把清单交给 SPT。重复 ID、越界路径和未知格式会导致该角色被跳过。请检查 CB701 记录，修正安装后重启。
- 输出包自动含 assets/characterbridge.json。需要自定义版本时从 Examples/CharacterBridge.json 复制到 Unity/Assets/Recipes/<ID>/CharacterBridge.json 并改 ID。SDK 根据实际资源补齐必需能力和布局，写入本次 SDK 与最低客户端版本。启用 RestV2 时填写 RestColor32F 并在 requiredFeatures 加入 RestV2，阅读 RestV2.md。
- 目前识别 Portrait、EmbeddedRenderer、RoleSettings、PMX、Lighting3、RestV2。未知必需能力拒绝加载，未知可选能力保留基础表现并给出提示。缺清单的原包进入历史适配器。损坏清单和未知协议不会伪装成旧包。拒绝虚构支持尚未发行的版本。
- 工坊材质控件使用 Role.<ID> 和控制项 id，描边使用 Outline.<ID> 和 width。已有稳定键优先，否则首次绑定按原显示名和旧 section 读取有限数值并限制在合法范围。留存旧键，重置恢复作者默认值。改显示名应在完成一次旧值迁移后进行。自定义扩展需自行维护其配置。

## 扩展开发

新扩展优先使用独立程序集 CharacterBridge.API.dll，目标 netstandard2.1。示例见 Examples/WorkshopExample.cs。只在 Unity 主线程订阅 Workshop.Loaded、Unloaded 并查询 ListRoles，扩展销毁前解绑。TryRead 和 TryWrite 只访问已声明的材质控件，未知 ID、非有限数或越界写入返回 false。写入会影响本地配置，需要用户主动操作。不要在回调中无限递归。

旧的 RoleModule、RoleMotion、Rig 和 FirstPersonPose 保留在原程序集。高级骨骼、第一人称与自定义物理目前仍依赖传统 API，没有迁入 V1。新扩展若必须直接引用内部实现，请标明测试过的核心版本，单独交付可信本地插件，并进行接口与行为双重回归。模型数据不可指定 DLL 或任意类型。

## 诊断与恢复

|代码|含义与处理|
|---|---|
|CB100–103|检查清单、角色 ID、包格式。未知大版本需匹配的客户端。|
|CB104–107|检查最低版本、骨架、工坊和渲染接口、能力名称和重复项。|
|CB108–114|核对实际资源、顶点布局、Profile 和可选能力。CB113 允许降级。|
|CB199|旧版加载器或资源读取失败，查对应角色完整日志。|
|CB201–203|检查材质槽、UV4、骨骼和绑定姿态。|
|CB301|某个本地扩展回调异常，其他订阅者继续运行。|
|CB401–402|角色 ID、宿主选择器或工坊显示名冲突。保留已发布 ID 并检查重复安装。|
|CB701|公共服务端跳过该目录。检查旧目录、清单路径、独立服务端注册和外观 ID。|

若需要回退，同步恢复旧核心和匹配的插件组合。先确认玩家没有使用依赖新注册器的衣物和头像，再处理服务端。请保留原始资源与许可文件。详细维护流程见 [AI 与开发者维护手册](CompatibilityMaintenance.md)。
