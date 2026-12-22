# Compatibility 1.0 · AI 与开发者维护手册

## 维护目标与边界

保证已经验证的、原样保存的标准包可以继续在同一目标游戏版本使用。每次升级都用旧二进制复测。请勿用新 SDK 重打全部历史包来证明向后兼容。当前基线是 renderApi 2、RoleSettings 1、PMX performance 1、Rig 1 和工坊 1。尚未发行过的协议不能推测默认值。跨 SPT、Unity或 Fika 大版本分别验收。

## 修改顺序与责任

|阶段|代码和检查点|
|---|---|
|P0|VERSION、BridgeRelease.cs、Tools/CheckVersion.ps1 和根 Build.ps1。SDK 与客户端只使用同一份 Unity/Assets/Runtime。历史 AuthorKit 用于复现，勿拷回旧核心。|
|P1|PackageContract.cs、CBPackageWriter.cs、BuildBridge.cs。角色版本、客户端要求、能力、顶点布局随包写入，示例见 Examples。|
|P2|PackageReader.cs 和 CharacterAsset.cs。只对无清单进入历史路径。读取旧 Profile 时补齐缺省集合，再执行原有验证。保留原有眼部、装备和手部回退逻辑。新旧包最终统一到 Profile。新增大版本时保留旧分支，不能仅放宽版本判断。|
|P3|API/Workshop.cs 的程序集版本为 1.0.0.0，不依赖游戏。新增公共 API 要保留原参数、类型、可见性及行为。旧插件仍可访问 CharacterBridge.dll 中的旧类型。禁止移动或删掉已有公开成员来实现拆分。|
|P4|PackageReader.Verify、CharacterAsset.ResolveRenderer。固定骨架与绑定姿态数量、四维 UV4、材质槽、双 Shader 标签、Pass 顺序和 COLOR 副本约定。原包装载沿用旧门槛。角色专属风格留在专属 Shader 中。|
|P5|RoleBindings、WorkshopMigration。迁移时先检查新键再找历史键，校验合法数值后写入绑定项，不能把迁移值当成 Reset 默认值。保留旧键并避免用翻译文本充当新主键。|
|P6|Kit.ps1、PackExporter.cs、TestRoleZip.ps1。角色生命周期中不编译或分发共享核心。服务端、客户端、源码和角色包分别打包，分别验证授权声明。|
|P7|SharedServer/Registration.cs。先审计 ID、目录、物品和资源键，再显式调用 BundleLoader，再将外观写入 SPT 数据表。ServerTemplate 提供数据模板。绝不从角色 JSON 选择可执行入口。|
|P8|CBCompatibilityTests.Run 和 Tools/TestCompatibility.ps1。原包加载、渲染读回、运动矢量释放、资源 ID 冲突及错误输入。TestExtensionAbi 通过 Cecil 比较旧 DLL 实际引用的公开类型、方法与字段签名，不能取代实际插件加载。|
|P9|CompatibilityPanel 与 Portrait 日志。记录已加载、跳过和能力降级原因。不要记录玩家资料或把诊断数据上传。|
|P10|更新面向作者的 Compatibility1.md、示例、测试证据和版本清单。在结果通过后才更新 SHA256SUMS 和归档。|

## 构建和验证

从解压后的源码包根目录操作。先配置环境变量 CB_GAME 和 CB_UNITY，使用 PowerShell 7、.NET 10 与 Unity 2022.3.43f1。编译仅输出到暂存目录。

~~~powershell
./Build.ps1
./SDK/Tools/TestCompatibility.ps1 -Expected 21
./SDK/Tools/TestExtensionAbi.ps1
~~~

Expected 取本机已锁定的样本数，不能因某个样本失败而调小。无原始测试集时先收集可合法使用的样本并固定每个文件的摘要。关闭 Unity 的同一工程实例。暂存目录中客户端、公共服务端和许可证都需核实。新增可选字段的默认值必须还原原有行为。确需改变格式时增加独立读取器与失败示例。任何新包不得悄悄回退到旧格式。

工作区本地有额外的隔离夹具，在 SPT-Character 根目录运行 python Maintenance/Compatibility1/MakeQA.py，同步到 QA/Unity。然后从维护目录执行 ./SDK/Tools/TestCompatibility.ps1 -Project ./QA/Unity -Method Run23.Run -Expected 21。该夹具还会单独写入并回读一份新清单，导出测试用角色 ZIP。LocalServer.py 在全新隔离目录、回环地址和临时端口测试新旧注册。设置 CB_ALL_ORIGINAL=1 测全部原包，移除此环境变量再测混合包。脚本只结束自己的专用控制台，保留测试日志和副本。绝不可上传游戏依赖、私有角色、原始配置、临时服或证书。

## 本轮复盘

旧客户端严格检查 renderApi，直接提高版本号会把旧资产拒之门外。兼容入口必须早于新格式验证，格式损坏时则需要明确失败。只注册外观成功也不能证明客户端能发现资源，SPT 加载器还要看见每个数据目录的 bundles.json。故混合包同时核对资源、外观和供应。此次独立扩展入口只覆盖发现事件和材质控件。不要承诺完整骨骼扩展稳定或任何未来版本永久兼容。

验证分层报告。静态签名匹配、Unity 截图、隔离服、真实客户端和 Fika 双端是五类不同证据。发布前仍需确认用户已有套装可穿、菜单项可调、切镜、舞蹈、语音、换装与重启存档后恢复。回归发现差异应修复适配器或恢复旧 ABI，不要透明改写旧资产。
