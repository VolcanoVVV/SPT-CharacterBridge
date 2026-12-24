# 构建与验证

## P5.1 · Portrait 同帧回退

运行下方生命周期测试与带本地扩展的 TestUnity6Interactions。托管用例模拟首个目标、追加者、未提交目标、被拒目标及绑定、清理、独立绘制失败。共享绘制失败必须先解除本相机整组命令，只重放绘制，每个成功角色只做一次装配和装备处理。回退持续到预览会话释放，不改用户配置，终止共享对照采样。资源损坏、绑定或独立绘制失败仍隔离到单角色。

Unity 6000.5.7f1 的单帧头像测试在已提交绘制命令后注入异常。对比 HeadPortrait 与 HeadRecovered 全部 384 × 384 像素，佩丽卡与达妮娅均为 0 差异，命令缓冲分别保持 2 和 4。检查两条 PORTRAIT RECOVERY PASS 和 30、60、120 Hz 运动回归。托管测试预热后连续 1,000 次调度分配 0 B。上述测试不覆盖 EFT 原生回调。实机仍需在账号、总览、自定义、角色选择间切换并观察首帧和换装恢复。

## P5.3 · 玩家和预览分别绑定

托管测试核对当前 5.0 的玩家、世界、视角与相机方法签名。Unity 交互测试在释放预览实例后用同一角色包建立独立场景实例。每名角色都需要 PLAYER LIFECYCLE PASS，覆盖实际绘制、暂时隐藏、恢复同一骨架、卸下头部、重新穿戴、离场还原和命令缓冲释放。这里的装备集合由夹具驱动，无法代替 EFT 的 PlayerBody、GameWorld 和相机时序。

5.0debug 实机记录（2026-12-23）。达妮娅 FirstPerson，4 个蒙皮，整身 3 个宿主组成 1 个展示骨架。战局内两次 Camera_inventory 均为 draws=1、hosts=0、rigs=1、world=False，均有 post-render。首轮由测试者使用 Alt+F4 结束游戏。P5.4 首轮实机补验了正常离场，依次记录 hosts=0 rigs=0 hands=0、Portrait player released、Player roster disposed，随后 Camera_matchmaker 重新绘制成功。主相机第三人称及其他玩家仍待验证。第一人称双手由 P5.4 单独验证。

实机用完整套装先打开总览，再由测试者进入战局，打开和关闭装备页，最后离场。按同一次启动的日志核对以下情况。

- 出现 Player roster active 以及 Player roster local view，检查本机视角和蒙皮数量。Player bindings 应给出角色、宿主和展示实例数量。
- 场景相机与菜单分别记录 world=True 和 world=False。第一人称隐藏整身时允许主相机没有整身绘制。只有画面可见且有对应相机日志才算实测整身合成。调试面板 Ctrl+F10 区分两类实例。
- 离开和换装后核对 Player roster disposed 或 released、Portrait player released。核对之后的菜单仍能重新绑定。没有可见角色时，单靠没有异常不能证明渲染成功。
- 在线程回调、资产读取或独立绘制报错时保留原日志。请勿随验证包分发个人档案、设置或日志。

## P5.4 · 真实玩家手部、装备与身体

检查 126 个通用配置和 424 项索引，分别记录键名、代码入口和行为。按下文使用与服务端一致的两个角色，完整运行带扩展、输入校验和托管布料的交互回归。

- HAND SCALE PASS 是将第一人称手臂强度从零调至最大再复原后的实际蒙皮顶点变化。P5.8 手型修正后，达妮娅最大位移 0.285741，佩丽卡 0.056988，两者复原误差均为 0.000001（模型空间，保留六位小数）。HAND STAGE PASS 要求在手指骨骼后到时恢复、相机实际提交单次宿主绘制并在视角变化时解除，最后归还原网格。稳定姿态 120 次更新的托管分配为 0 B。
- LOWER POV 检查下装的静止姿态是否可精确复原。达妮娅顺序 UV 对应 6864/6864，可映射。佩丽卡扩展宿主只对应 2/2112，沿用 4.1 下装回退，禁止按不确定的索引替换顶点。手部 host 路径仍支持倍率和袖口校正。掌心误差标记要求可提供采样点的驱动。
- SIZE PASS 检查父子锚点去重、反复应用、外部接管及回滚。纯外观为默认，视角跟随在开镜或背包打开时不平移。完整身体只在骨架、碰撞区、净空和控制器检查通过时启用。需要同步的环境保持原生判定。切换模式、受限空间调整身高、死亡和换装需要实机另验。
- 首轮实机达妮娅 FirstPerson，rest 40 骨，hosts=4 rigs=1 hands=1，Ctrl+F11 打开和关闭成功。FPS Camera RS 被立体标记拒绝。修复后检查 PLAYER MONO PASS，覆盖单眼纹理与屏幕、活动 XR、左右眼。只有已识别的游戏相机采用此判断。实机应确认 FPS Camera RS 记录 world=True、有效绘制数及 post-render，不能仅凭手部已经绑定或装备页成功判定。
- 第二轮实机确认 FPS Camera RS 输出到屏幕并报告 Mono，原有的完整屏幕限制拒绝了局部视口。第三轮收到 world=True、draws=1、hosts=1 与 post-render，但 Unity 同时报告 3840 × 2160 颜色缓冲与 2560 × 1440 深度缓冲不匹配。因此必须连同 Unity 的错误行核对。SPT 已启用 16 个常驻预览与外观补丁，第一人称切到 FreeCamera 后再回来能重新绑定手部，按需启用的输入和身体补丁需要单独检查。
- 显式纹理的局部视口继续使用完整纹理和像素偏移。没有显式纹理时，只有玩家相机可接受从原点开始的缩小视口，按相机输入像素大小创建颜色缓冲。PLAYER VIEWPORT PASS 覆盖 1/2、2/3、3/4 缩放。WORLD LAYOUT PASS 在 384 × 384 纹理上分别验证共享与独立绘制，要求视口内超过 100 个像素变化、视口外 0 变化。WORLD SCREEN PASS 对没有目标纹理的相机切换四次分辨率，检查绘制开销和命令缓冲数量。两类测试均拒绝颜色与深度尺寸不一致。
- 按 [SPT 5.0 客户端迁移说明第六节](https://github.com/SP-Tushonka/wiki/blob/main/modding/SPT_50_Modding/Porting_Client_Mods_41_to_50.md#6-patches) 使用 SPTushonka.Reflection 5.0.0 的 ModulePatch，分组管理预览、工坊输入、外观和完整身体补丁。客户端生命周期测试解析各个重载、参数、回调方向和返回类型，检查没有绕过 SPT 的直接 Harmony 注册。实机还要核对启用、禁用、输入拦截和换装事件。静态签名检查无法发现原生调用被内联的情况。
- 2026-12-23 22:47 安装版实机。达妮娅 rest 40 骨，第一人称 FPS Camera RS 的 world=True、draws=1、hosts=1。2560 × 1440 的 post-render 为 3,686,400 像素和 14,745,600 字节。切换 FreeCamera 时释放手部，返回第一人称后重新绑定。同次启动还记录 3840 × 2160 和 33,177,600 字节。至 22:51 两种尺寸均无颜色与深度不匹配。Ctrl+F11 首次打开新增 4 个输入补丁，收到 open、repaint、native input captured、closed，注册了佩丽卡 29 项和达妮娅 48 项。关闭面板后由 Blocks 控制透传，补丁在会话暂停时统一解除。未覆盖完整身体的三个按需补丁，日志不能确认画面亮度、手指位置或每个选项的视觉效果。
- 主视角核对开镜、换弹、移动、手臂倍率、武器着色、手部标记和返回第三人称后的恢复。外部视角另验治疗部位、投掷物脱手、空手交互、佩戴物隐藏、手持与背负物、地面台阶和坡度。没有对应日志或画面时不得声称已实测。

## P5.5 · 战局相机和环境

- 托管测试检查 129 个通用绑定，逐一组合三个开关，验证热成像优先、夜视和普通视图。Unity 6000.5.7f1 的 WORLD SENSOR PASS 在两名角色上切换普通、夜视、热成像、普通，检查夜视没有后置颜色覆盖、热成像只有一个 AfterGBuffer 接收命令、手动重复渲染与解除。只有主相机可应用身高视角偏移。瞄具独立读设备状态，两种传感器均跳过装备颜色覆盖。
- WORLD WEATHER PASS 使用测试天气输入和脚下水面。两名角色在 0.25 秒满雨量下均读得实际绘制材质的 _Wet 为 0.06250，同一采样重复更新不增加湿度，左右脚各一次采样，切换冬季世界时湿度归零。检查风向 XZ、移动相对来风以及独立关闭。摄像机不参与天气采样。
- 5.0 的 ISeasonsController 未提供旧版 SnowLevelOnTerrain。环境接口的地面积雪值保留 0，角色表面积雪仍按真实降水、温度和遮蔽独立更新。WaterContainer 列表与三角网格仅在首次需要时构建，水面添加和移除时失效，离场释放。
- 实机需要核对 Scene climate、Player camera、Portrait prepared 与 Unity 错误。分别验证裸眼和瞄具的夜视或热成像，关闭“跟随夜视与热成像”观察原色恢复。下雨时对照静止与移动、室内与室外，检查鞋面干燥、涉水和角色换装。使用普通天气进战局无法验收传感器和降雨效果。不要把模拟数据、菜单预览或仅有补丁启用记录计作实机通过。

## P5.6 · 角色语音口型

134 个通用工坊配置覆盖台词、游戏语音、离线快捷键、幅度和增益。托管测试验证默认不绑定离线麦克风、按下和松开、失焦后必须重新按下、两个音源独立开关和数值范围。没有启动录音设备。角色预览与没有兼容嘴型的网格不接入输入。视角隐藏、角色死亡、失焦、卸载和离场要释放本插件启动的设备。

WORLD SPEECH PASS 在两个真实网格上使用 48 kHz 合成双峰元音。30、60、120 Hz 各半秒，达妮娅网格最大位移 0.002666–0.002671，佩丽卡 0.008663，复原误差均小于 0.000001。检查静音、幅度为零、外部表情已接管时的恢复。SPEECH ALLOC PASS 覆盖频谱分析和口型混合 120 次更新，均为 0 B。该数据不含真实 IL2CPP 音源采样开销。

合并实机验收时使用可见的角色模型，检查命令台词、无语音、关闭台词以及角色切换。只有实际语音进入口型混合器后才会记录 Speech pose active。游戏语音取远端角色的播放源或本地正在发话、未静音的 Dissonance BasicMicrophoneCapture。非默认录音后端、游戏语音、真实音源的接口裁剪与按键设备释放仍需另验。离线输入由用户自愿设置，测试不要求启用麦克风。

## P5.7 · 单机动作插件

在仓库根使用 PowerShell 7，指定游戏目录、编辑器及两份已验收的 Unity 6 角色工作区。动作资源独立于角色模型，私有待机仅属于原角色。共享测试包可用 SDK 的 ActionBookBuilder 在独立工程生成。该样本应包含兼容原版骨架的无道具全身动作、面部轨道和循环音频。

```powershell
./SDK/Tools/TestUnity6Interactions.ps1 -Editor $editor -Workspaces @($perlica,$daniya) -WithRoles -WithDance -ManagedCloth -VerifyInputs -SharedActions $book -SharedDigest $sha256
./Build.ps1 -GameDir $game -WithRoles -WithDance -SkipUnity
```

- 使用同一 SDK 输入生成的 8 个资源，Core 内嵌 6 个，Dance ZIP 只增加独立插件及 library、preview 两个资源和许可。默认构建不包含 Dance。归档校验分别检查程序集、依赖方向、文件和资源散列。
- 2026-12-23 在隔离工程重建本地 32、33、34 号共享动作。加上佩丽卡私有待机，达妮娅匹配 3 个，佩丽卡匹配 4 个。实测 CX_32 旋转峰值分别为 75.699°、108.318°，两人表情权重峰值 96.641。96 × 96 卡片有效像素分别为 1408、1069。检查提前采样、淡出、停止、音频周期和距离增益。缺少共享包时会标记 fixture=True 的替代轨道，不能用它证明跨角色兼容。
- 在 30、60、120 Hz 下各检查 26 次环绕镜头捕获、退出、镜头接管和重新挂接。托管测试覆盖 BepInEx 发现、命令打断、账号轮盘备份与损坏文件保护。Unity 测试覆盖原版骨架的目录筛选，原版实机播放和挂点仍待测。
- 合并实机验收时先仅安装 Core，检查 N 不被接管。再使用匹配版本的 Dance 和已注册的动作包，检查日志 Dance add-on ready 和 Wheel catalog。在总览及手动战局长按 N，滚轮换页，R 编辑，测试搜索、缩略图、悬停、拖动、退出和重登。检查武器、视线、音量、表情策略、镜头、取消和切页恢复。没有远端输入时，距离滑块不改变本地音量。Fika 与跟跳另验。

## P5.8 · 离线回归与合并实机验收

按 P5.7 的共享动作测试命令执行。构建后用 `./Build.ps1 -GameDir $game -CoreOnly -SkipUnity` 再验无附属包。另运行 `dotnet run -c Release --project SDK/Tests/OutfitTests.csproj`、`dotnet run -c Release --project SDK/Tests/Compatibility/CompatibilityTests.csproj` 和工坊核对表的 TestWorkshopIndex。

离线记录（2026-12-23）

- 4.1 的 424 个基线键均唯一。已接通范围见 [逐项核对表](WORKSHOP-4.1.md)。测试实际注册 134 个通用键，另在独立进程使用真实配置绑定器核对附属插件加载前后 14 个开关或参数的有无、注视与装备开关的消费者。八个历史名称使用测试配置检查读取、优先级及重新加载。1,000 次查询仅读文件一次。当前不启用 ImprovedCustomizationUI。
- 角色包和动作包分开校验，动作包按 SPT 原始文件 CRC 校验并复查请求前后的路径、长度及写入时间。Unity 每次只接受一个动作包异步打开请求。资源反序列化、动画轨道解码和角色匹配仍在主线程执行，大动作库的实机峰值待测。
- 两个试点均通过 DETAIL PASS。12 米进入中距，低于 10 米退回近距。28 米进入远距，低于 24 米退出远距。按投影修正距离，中距 30、60、120 Hz 输入均步进 30 次，远距休眠。主角及菜单保持完整精度，菜单单次步长上限 50 ms。PLAYBACK PASS 检查同一面部通道在纯默认、纯动画和 25% 混合下的实际输出。
- 4,096 个装备掩码、8 个本地扩展、23 个补丁目标、角色元数据、输入、环境和光照回归均有独立检查。托管计时的禁用、空载、采样结束各 100 万次 Tick 预热后 0 B。诊断空载采样增加 low1，取最慢 1% 间隔的均值再求倒数。此数值衡量 LateUpdate 间隔，不能推算 GPU 耗时或游戏帧率收益。

合并实机检查由测试者操作，开发侧只核对本轮日志。测试前备份配置、插件及档案，并确认客户端与服务端读取同一批资源。

1. Core 单独启动，N 交还游戏，左 Ctrl + F11 打开、关闭、搜索与配置持久化正常。依次切换账号选择、自定义、总览、角色选择，观察首帧骨架、Portrait、图标、混搭、枪模缩放和装备恢复。
2. 增加同版 Dance 及独立共享动作包，验证两人动作数、转盘、编辑、表情、装备、相机及音乐。测试打开工坊、切换角色、焦点切出、跳跃打断和离场还原。检查配置与账号轮盘独立。
3. 在真实战局检查第一人称手臂、开镜、换弹、第三人称、视角跟随与正常离场。默认纯外观。按实际设备及天气分别记录夜视、热成像、瞄具、雨雪和涉水。检查台词及游戏语音，离线按键默认不绑定，麦克风行为需用户主动测试。
4. 固定地图、天气、分辨率、缩放、角色、动作和相机，用左 Ctrl + F8 进行交替对照，保留 CSV、日志与异常帧。未实测项目单独记录，Fika 和第三方模组兼容不纳入单机通过标准。

## P5 工坊

### 2026-12-24 P4/P5 Unity 6 角色矩阵回归

使用 5.0debug 当前已安装角色的只读副本，在 Unity 6000.5.7f1 独立工程运行 `TestUnity6Interactions.ps1 -VerifyInputs`。达妮娅和佩丽卡均通过 Portrait 同帧恢复、预览表面与首帧、双骨骼切换、第一人称手部体积、手部绑定、装备适配、镜头视口、语音口型、天气传感器、角色生命周期、枪械检查、道具检查和手腕恢复。30、60、120 Hz 的 `RIFLE`、`WORLD GRIP`、`PREVIEW INSPECT`、`WORKSHOP SCALE` 与 `PROPS` 均通过，`WRIST` 接缝和恢复也通过。

本轮还修正了 `PreviewGrip.NativeMotion` 的分类边界。双手枪械在原生检查期间继续跟随 `Firearm` 源骨骼，单手枪械保留 `Inspect` 动作分支，近战和投掷物仍走各自类别。Unity 测试工程增加了仅用于隔离编译的 EFT InventoryLogic 类型桩，不进入客户端发布包。该矩阵验证的是 Unity 资源、算法和生命周期，真实 EFT 原生回调、战局网络实体和第三方插件仍需实机或专门兼容阶段验收。

### 本地角色扩展

在仓库根执行 `./Build.ps1 -GameDir $game -Editor $env:CB_UNITY -WithRoles`。检查八个 `EXTENSION PASS`、两次注册与释放、六项达妮娅参数的极值及复位。扩展输出到各自项目的 `bin/Release/net10.0`，随单个角色包分发，不嵌入核心 ZIP。仅信任本地编译的插件。

使用 `./SDK/Tools/TestUnity6Interactions.ps1 -Workspaces @($p,$d) -Editor $env:CB_UNITY -VerifyInputs -ManagedCloth -WithRoles`，检查两条 `WORKSHOP EXTENSION PASS`，再去掉 `-WithRoles` 复核通用路径。前者检查角色专属求解器、外套副本网格与原始网格隔离。实机启用扩展后检查饰品运动和关窗恢复，另六个扩展仅验证编译和插件元数据。

参见 [4.1 工坊配置索引和待验证项](WORKSHOP-4.1.md)。检查两名角色的 `WORKSHOP FIRST CAMERA PASS`、`WORKSHOP MOTION PASS`、30 / 60 / 120 Hz 的 `WORKSHOP SCALE PASS`，以及延迟渲染下的 `WORKSHOP LENS PASS`。另在总览核对首次可见姿态、枪模缩放归零和 Ctrl+F6 至 Ctrl+F11 的交互。

在干净的 5.0 工作副本运行。将 `$game` 指向 5.0 游戏根目录，`$p` 和 `$d` 分别指向两名试点角色已回读的 Unity 6 构建工作区，`$env:CB_UNITY` 指向 6000.5.7f1 的 Unity.exe。

```powershell
$tests = './SDK/Tests/IL2CPP/ClientLifecycleTests.csproj'
dotnet run --project $tests -c Release "-p:GameDir=$game" -- $game
dotnet run --project $tests -c Release "-p:GameDir=$game" -- $game --rig $p $d
./SDK/Tools/TestUnity6Interactions.ps1 -Workspaces @($p,$d) -VerifyInputs -ManagedCloth
./Build.ps1 -GameDir $game -SkipUnity
```

- 检查导航、鼠标归属、原生输入过滤策略、菜单限制、装备隐藏优先级、角色配置与 API 重绑。两套角色分别检查装备和手部参数导入、保存和事件解除。托管空载计时不包含游戏输入和原生渲染。
- Unity D3D11 日志要求两套角色都有 `WORKSHOP RESIZE PASS` 和 `WORKSHOP FIT PASS`。逐次测试 80%、115%、100% 的绑定替换、异层头像、漏掉相机结束回调和混搭释放。这里用测试对象验证装备回调的次序，实际 EFT 槽位由游戏验证。
- `WORKSHOP GEAR PASS` 使用实际 Gear 着色器与不透明测试几何体，对照原版像素验证补光、半写实与完整 NPR，检查镜片、隐藏物件、视锥外物件、缓存和相机命令释放。生成的验证包位于 `SDK/Build/Packages/0.9.0-P5-Workshop-*`。

## 0.9.0 P6 · SPT_Runtime 服务端注册与客户端发现

使用 5.0debug 当前已安装的佩丽卡和达妮娅角色包生成隔离归档，只复制角色数据和 `CharacterBridge-Licenses` 声明，不改动游戏安装、服务端档案或运行中的服务端。`TestRoleZip -DataOnly` 两名角色均通过。服务端注册输出为 `Daniya bundles=5` 与 `Perlica bundles=6`，两名角色均完成 `Customizations 6/6, Ragman offers 2/2`。

注册回归核对 11 个 bundle 的路径、大小、CRC32 和依赖顺序。服务端现在额外拒绝不符合 bundle 键格式的清单项，并在解析文件前检查规范化路径仍位于角色 `bundles` 根目录内。第二次加载按角色得到 `CB701 existing customization`，模板、商人和 bundle 数量保持不变。隔离档案分别以 Usec 和 Bear 发送工坊请求，语音列表、错误档案、未知选择、整套换装和磁盘回读均通过。随后复用客户端生命周期测试核对资源索引、缓存恢复、取消、隔离和重启，结果为 `PASS SPTushonka manifest, cache recovery, isolation, cancellation and restart`。

本次使用的角色归档仅为本地验证输入，不代表新的发行包。正式发布仍需在 P9 阶段单独执行归档、升级和回退检查。

实机首轮已观察到工坊开关、1910×1002 重绘和当前总览刷新。首轮只列出已穿戴角色，已修正未穿戴角色的眼部资源初始化顺序，并将输入过滤移至 5.0 的 InputPreset。以下项目保留实机验收记录。

1. 备份 5.0debug 档案、配置和插件。在总览按左 Ctrl + F11，应有两张角色页、`Workshop native input captured` 和 `Workshop outfits available=2/2`。试验搜索、清除、折叠、缩放、拖动出界、背景操作、Esc 返回和 F12 重绑。切换参数页不触发换装。
2. 核对当前角色刷新、另一角色整套保存、重新进入总览后的外观和语音列表。核对服务端只变更头部、上衣、手套和下装。原生试穿期间拒绝提交。仅测试列表时不要点选其他语音。
3. 核对尺寸、表情、光照、装备幻化与分项、手持和穿戴物、关闭预览后的恢复。记录 `Workshop fitting` 和存在兼容材质时的 `Workshop gear`。没有穿戴物时不要求绘制。留意相机切换、池化复用、重复提交和角色失效。此次验证不进战局，单独记录未测的第一人称、战局及选装模块。

### Portrait 局部合成回归

- D3D11 透视相机必须有两条 `PORTRAIT SCISSOR PASS` 记录。佩丽卡在支持裁剪时的合成面积应小于完整目标的 80%，模拟缺少原生接口时应覆盖全图。达妮娅精修包的独立合成始终覆盖全图。两人来回切换时均要求 `differences=0`。单独验证正交相机无法覆盖这条分支。
- 实机保留“Portrait 2.0”和“局部合成”开关。若玩家构建缺少开启或关闭裁剪的任一接口，检查启动日志中的 `Portrait scissor unavailable`。从角色选择切换到总览和自定义，检查首次显示、换装和再次打开，确认无 `EnableScissorRect_Injected`、`DisableScissorRect_Injected` 或 `Skipped preview`，并核对画面。此时仅局部合成的性能对照应提示不可用。
- `Portrait post-render` 的 pixels 是合成工作量。排查绘制内容时可临时在客户端 DLL 同目录创建空文件 `PortraitTrace.enabled`，两小时内启动才启用诊断，每个预览运行实例最多回读 24 次自身颜色缓冲。查看 `Portrait capture` 的覆盖与亮度，结合实际 UI 判断最终合成。性能测试前移开标记并重启。

## 0.9.0 P3 · Unity 6 预检与资源验收

从全新检出的仓库根目录用 PowerShell 7 运行。指定 6000.5.7f1 的 Unity.exe 和 .NET SDK。第一条测试只读编辑器引用，不启动 Unity。后两条需要编辑器授权与可用的 D3D11 设备，分别在新的副本中构建并回读资源。

```powershell
$env:CB_UNITY = 'D:\Unity\6000.5.7f1\Editor\Unity.exe'
./SDK/Tools/TestUnity6.ps1 -VerifyInputs
./SDK/Tools/TestUnity6.ps1 -VerifyInputs -BuildBundles
./SDK/Tools/TestUnity6.ps1 -VerifyInputs -BuildBundles -WithDance
```

脚本按 SDK/SHA256SUMS.txt 中的路径复制 Unity 输入到独立的 SDK/Build/Unity6-<编号>，不打开源工程。-VerifyInputs 会逐字节核对输入，换行差异也会导致校验失败。开发中可省略该开关以检查有改动的已列出文件。新文件需要先加入输入清单才能参与检查。托管编译输出和 managed.log 保存在副本目录。构建模式另存 editor.log，检查退出码、回读结果、Shader 错误与 UnityFS 版本，成功后在副本的 Build/ClientResources 下写入校验清单。超时保留进程和日志，检查状态后再决定是否重试。

### P3a 验证记录

763 个工程输入，JigglePhysics、运行时、编辑器三个程序集使用 Unity 6000.5.7f1 托管引用编译通过。31 条 CS0649 来自序列化、JSON 读入或客户端赋值的字段。已检查版本误选、输入不符及旧包版本拒绝。预检当时使用 2022.3.43f1 工程输入。后续完整的编辑器结果见下文。

### P3b 角色制作脚本预检

本地有角色原工程时，可指定一份可信的 Recipes/<角色 ID>/Editor 目录。此模式仅编译顶层 C# 文件，同名脚本优先使用本仓库 RolePacks 的实现，保留原工程与副本的差异，不合并旧插件。检查实际使用的来源时可查看副本中的 role-sources.sha256。-VerifyInputs 只覆盖 SDK 清单。此模式不执行 Unity、不带入模型或角色数据，也不生成客户端扩展。

```powershell
./SDK/Tools/TestUnity6.ps1 -VerifyInputs -RecipeEditor ../CharacterBridge/Unity/Assets/Recipes/Perlica/Editor
./SDK/Tools/TestUnity6.ps1 -VerifyInputs -RecipeEditor ../Characters/Daniya/Unity/Assets/Recipes/Daniya/Editor
dotnet run -c Release --project SDK/Tests/Compatibility/CompatibilityTests.csproj
```

佩丽卡 7 个附加脚本与达妮娅 9 个附加脚本分别编译通过。前者与基础工程相同，后者另有 2 条调色输入 JSON 字段的 CS0649。恢复带材质的 BeforeBake 重载，保留只接收配方的调用。离线测试覆盖无扩展、材质引用一致性、旧接口调用次数及重复烘焙状态重置。实际 UV5、材质、动态表现仍需编辑器和游戏检查。

首次导入因授权连接失败而中止。后续在干净工程完成复测。

### P3c 隔离角色输入与网格检查

从干净检出运行，需要 PowerShell 7、Python 3.10 以上、.NET SDK 与前述 Unity 6 编辑器引用。下列路径采用本地工作区布局。仅使用可信的自有角色工程。工具复制选定的输入和制作脚本，在 SDK/Build 下准备新工程，检查网格并编译编辑器代码。此步骤不启动编辑器，不调用 Blender，不重写原工程，不生成可安装包。

```powershell
python -B SDK/Tests/TestHostMeshes.py
$tool = './SDK/Tools/New-Unity6RoleCheck.ps1'
$perlica = & $tool -Id Perlica -RoleRoot ../CharacterBridge -ExtendedHost ../Characters/Perlica/Skin/OriginalLook -VerifyInputs
$daniya = & $tool -Id Daniya -RoleRoot ../Characters/Daniya -LegacyRest -VerifyInputs
```

每个副本记录 role-inputs.sha256、role-sources.sha256、host-meshes.json 和 display-mesh.json。前两份列出附加输入及制作脚本，后两份记录宿主与展示网格。检查显示网格的顶点、骨骼层级、权重、三角形索引与形态键数据。读取形态键时使用二进制顶点数，不以源点数截断。合成负例覆盖越界、非有限值、循环父级、截断、错误布局与重复转换。

| 角色 | 渲染顶点 | 三角形 | 骨骼 | 形态键 | 单顶点最大权重数 | 宿主 |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Perlica | 25,718 | 40,459 | 323 | 82 | 8 | 96 字节顶点，4 件原样保留 |
| Daniya | 78,285 | 100,440 | 642 | 193 | 4 | 72 字节顶点，手部含 16,207 个静止顶点 |

佩丽卡原四件与 OriginalLook 的历史输出逐件核对 SHA-256，骨路径与 SDK 一致。扩展布局使用本地提供的专属 Build.Run，保留颜色、法线与分区数据，不能用 StarterHost 读取该布局。达妮娅的 -LegacyRest 仅适用于已确认的无头位置与法线流。只在副本插入 8 字节 CBH1 标识和顶点数，去除这 8 字节后验证与原件逐字节相同。已有 CBH1 的工程请省略此开关。

### Unity 6000.5.7f1 实际构建与注册回归

主线工程版本已迁至 6000.5.7f1（017862109af0）。仅使用原工程所需的模块及嵌入式 JigglePhysics。参考 WTT unity6 的序列化字段，保留原有内置渲染管线与 Gamma 设置。本机旧 Hub 的授权进程与批处理连接失败，退出 Hub 后编辑器自带的客户端成功连接。若包管理器显示注册 0 个包，先核对授权连接再诊断模块缺失。短路径副本还避免了升级时的包缓存长路径异常。

使用上面两条客户端资源构建命令后，可继续运行下列命令。只传入可信的作者工程，-BuildBundles 会执行副本中的编辑器代码。脚本通过独立的编辑器进程分别构建宿主、展示模型和回读，结果保存在每个副本的 host.log、display.log、verify.log 与 Build 目录。全程无需修改游戏安装。

```powershell
$tool = './SDK/Tools/New-Unity6RoleCheck.ps1'
$p = & $tool -Id Perlica -RoleRoot ../CharacterBridge -ExtendedHost ../Characters/Perlica/Skin/OriginalLook -VerifyInputs -BuildBundles -WithActions -HandRoute recovered
$d = & $tool -Id Daniya -RoleRoot ../Characters/Daniya -LegacyRest -VerifyInputs -BuildBundles -HandRoute rest
$fixtures = & ./SDK/Tools/New-Unity6Fixtures.ps1 -Workspaces $p,$d
./SDK/TestRegistration.ps1 -GameDir $env:CB_GAME -Archives $fixtures -KeepTest
```

两种构建的 6 个公共包 SHA-256 一致，含 Dance 的构建另有 2 包。逐包核对 UnityFS 版本及总长度。角色回读检查四件宿主、预制体脚本、第一人称网格、Shader、骨骼和渲染差分。达妮娅的私有材质引用按 RolePacks 中的 Unity6Includes.json 在副本内恢复，引入同目录的旧配方文件，避免与 SDK 的 _CBTint 声明冲突。role-inputs.sha256 记录原输入，role-adaptations.sha256 记录变更后的文件。

| Unity 编辑器实测 | 佩丽卡 | 达妮娅 |
| --- | ---: | ---: |
| 宿主 / 展示 / 动作包 | 4 / 1 / 1 | 4 / 1 / 0 |
| 关节数 | 52 | 52 |
| 预览差分像素 | 60,362 | 69,523 |
| 自由手腕与宿主间距（米） | 0.04299 | 0.18947 |
| 最大接触残差（米） | 0.000000401 | 0.0000968 |

佩丽卡验证彩色描线，达妮娅验证独立分区描线（16,537 像素）、透眉、眨眼、表情、232 项 PMX 形变及 30/60/120 Hz 动作采样。自由手腕间距与受约束目标残差含义不同，持枪、换弹和手部接触留给 P4 游戏实测。不同干净工程导出的角色包哈希发生变化，预览图可重复，按每次构建的 role-bundles.sha256 单独核对。

测试 ZIP 仅供隔离注册，不含角色插件。常规 TestRoleZip 仍拒绝缺失扩展的发行包。5.0.0 RELEASE 隔离服验证 11 个资源，两名角色各 6 项外观与 2 项商人供应，双阵营存盘、缓存、重复注册拒绝及正常退出通过。游戏内角色显示、客户端扩展、Dance 运行时和联机仍待验证。

## 0.9.0 P4a · 第一人称手部求解器

上面的两条角色构建命令分别指定 `-HandRoute host` 和 `-HandRoute rest`，只在本次独立工程中加入 GripCheck。第四个 Unity 进程从 ServerStage 打开指定角色，严格核对 grip.log 末尾的角色 ID 和绑定路径。省略参数只做 P3 验证。若需要测旧拓扑的精确恢复，可指定 `-HandRoute recovered`。不加载外部角色 DLL。

- 佩丽卡的扩展宿主没有 PMX_Rest，拓扑不可精确复原，沿用宿主手臂适配。达妮娅用 PMX_Rest。两者均核对 40 根宿主骨骼及 30 个指节，按 30、60、120 Hz 各模拟一秒弯指，遍历 5 档强度，对每个姿态重复采样。检查蒙皮顶点确实运动、宿主变换与原网格不变、切换接触等级、重复释放、权重恢复和外部换装。
- 达妮娅以掌心误差 ≤ 0.1 mm 为断言。强度 1 下，三轮指尖到宿主目标的平均距离分别为 15.85、15.86、15.86 mm。佩丽卡直接使用宿主骨骼，不报告独立掌心或指尖残差。这些是编辑器采样结果，不能据此推断持枪接触或战局帧率。
- 常规构建已用目标 IL2CPP 程序集编译两条路径，并验证绑定矩阵缓冲区类型和 v2 手部配置往返、重复键拒绝、失败不改旧值。当前正常启动仍只发现资源。尚未在游戏玩家对象上接入求解器，未验证装备切换、持枪、换弹和战局卸载。

## 0.9.0 P4b · 骨骼元数据

手部检查还会将包内 CharacterProfile、CharacterBridge 和 HandProfile 与当前导出文件逐项比对。从仓库根目录执行以下命令，`$p` 和 `$d` 是上面两条带 HandRoute 的新构建结果。测试程序用 5.0 客户端的解析器读取文件，以 grip.log 中实际回读的网格顶点数验证手部缓存。

```powershell
$tests = './SDK/Tests/IL2CPP/ClientLifecycleTests.csproj'
dotnet run --project $tests -c Release "-p:GameDir=$env:CB_GAME" -- $env:CB_GAME
dotnet run --project $tests -c Release --no-build -- $env:CB_GAME --rig $p $d
```

- 佩丽卡与达妮娅各有 52 个关节、4 条链和 2 个掌部定义。分别回读 25,718 和 78,285 个展示顶点。同时对本地 23 份作者配置跑了共享骨骼校验。此项只检查配置，不代表其他角色已完成移植。
- 仅缺少包描述时允许旧版格式。验证角色标识、版本依赖、必需功能、关节唯一性和骨骼引用。手部缓存与角色、尺度、网格或版本不匹配时，沿用按绑定姿态测量的路径。
- 客户端可从已加载的角色包按地址读取数据，调用方持有包的生命周期。编辑器回读与托管解析分别通过。游戏内尚未执行这一入口，正常启动仍不接管玩家。

## 0.9.0 P4 · 游戏内手部和全身检查工具

仅在本地使用。先运行带 HandRoute 的两条完整构建命令，随后在仓库根执行

```powershell
$check = & ./SDK/Tests/NativeRig/New-NativeRigCheck.ps1 -Workspaces $p,$d -GameDir $env:CB_GAME
```

脚本核对两份回读日志、手部及全身骨骼路径顺序、UnityFS 头及十个包的 SHA-256，输出独立目录。它链接共享求解器、绑定和元数据解析源码，使用独立的扩展状态，不含正常客户端入口和服务端模块。它不自动安装，不可分发或放入发布包。

游戏退出后，仅将 SHA256SUMS.txt 所列 14 个文件按相对路径复制到 5.0debug 的独立 BepInEx/plugins/CharacterBridge.RigCheck 目录。保留现有插件和配置。在原生角色总览页读取 `OverallScreen.PlayerModelWithStatsWindow._playerModelView`，要求视图已加载且关联的 PlayerBody 处于活动状态。主菜单 UI 模组展示的模型不作为原生预览证据。总览就绪后才独占创建 started 文件，记录 UTC、模块版本标识和各阶段的结果。已有记录时跳过测试。未打开总览时不消耗测试机会。

对照 started 和 BepInEx/LogOutput.log。手部两次运动采样和释放成功后才会出现 `P4 PASS both isolated hand rigs`。随后每名角色使用三个实际宿主网格，连续 31 帧平移 60 毫米，检查绑定、根骨误差、可见性恢复、内置材质验证和资源卸载。全部完成后才会出现 `P4 PASS both isolated bodies restored and unloaded`。缺少结束记录时按未确认处理。材质检查不包含实际画面合成。

每次检查使用新目录。退出游戏后核对文件清单、散列和 started 标记，将本次独立目录移出插件路径并保留日志。不要同时安装多份。默认隔离测试不修改玩家对象、档案或服务端，不覆盖战局持枪和换弹。

### 临时显示总览角色

独立检查插件在 `BepInEx/plugins/CharacterBridge.RigCheck` 旁载两个角色的测试文件。该目录不随正式包发布。制作中间目录 `Volcano-<ID>` 经打包后，注册器从 `SPT_Runtime/user/mods/CharacterBridge.Server/Roles/<ID>/bundles.json` 加载清单。客户端按 SPT 清单解析资源键，在 `SPT_Runtime/user/cache/bundles/<CRC>/<key>` 或角色目录的 `bundles/<key>` 读取经校验的文件。

只有为上述脚本显式添加 `-LiveOverview` 时，生成的 pilots.txt 才包含第三行 `live-overview-v1`。此模式跳过隐藏测试，在同一个已加载的原生角色总览中按输入顺序显示两人，每人约 5 秒。先检查独立记录里的视图、绑定关节、临时隐藏数量和图层，再核对每人更新帧数、Unity 报告可见的帧数、根骨最大偏差、恢复及卸载。完成标志为 `P4 PASS both live overview rigs restored and unloaded`。

检查插件从活动蒙皮确定唯一的骨盆，按名称读取真实关节，将角色包的三个参考网格放在独立临时对象上。它只临时设置当前 PlayerBody 下原本可见的渲染器的 forceRenderingOff，不改原网格、骨骼、装备、档案或服务端。离开页面、切换玩家、插件禁用或报错都会结束试验并释放临时覆盖。缺少必需关节或同名冲突时拒绝绑定。Unity 报告的可见性无法证明最终界面的像素正确，仍需人工核对遮挡、材质和恢复。

旧版实机记录（模块 fb444bd4-6dff-4c87-bd33-9aa24511c9b7）中，两名角色均绑定了 58/58 个关节，临时隐藏了 11 个渲染器，使用图层 19。达妮娅可见 594/595 帧，佩丽卡可见 573/574 帧，均恢复并卸载。该版本只校验了着色器，未执行 Portrait 合成。总览截图中脸部和下半身近黑，不能将该轮 PASS 计入渲染验收。

总览客户端和临时显示共用 `OverviewPortrait`。在 `onPreCull` 中按图层、视锥和相机类型准备绘制，在 `AfterForwardAlpha` 捕获可见部分，在 `AfterImageEffects` 合成。实机核对每名角色的 `Portrait prepared`、`Portrait post-render` 和结束记录中的 `prepared`、`post`。这些记录确认相机回调与绘制安排，仍要查看实际画面，确认眼睛、脸部和衣物明暗正常，切换时无残影，最后恢复原角色。

在 Unity 6 的 D3D11 交互测试中，`LIVE OVERVIEW PASS` 使用合成宿主和 512×768 相机，检查隐藏、显示、31 帧跟随、重复释放、宿主失活、重名关节和已有隐藏标记。`PORTRAIT OVERVIEW PASS` 对比同机位 Toon 与 Portrait，检查基线稳定、角色像素变化与提亮、错误色、移出视锥及重新入镜，释放后命令缓冲数量和全部像素必须恢复。试验目录保留各角色的 Toon、Portrait 和 Restored 三张 PNG。

实机模块 `6a69f75c-2aef-4698-b2d4-e96af079446e` 在达妮娅的 599 次候选回调中全部返回 `unsupported camera`，`prepared=0 post=0`，佩丽卡未执行。旧记录缺少具体相机参数。后续检查每个角色首次 `Portrait input` 的相机类型、路径、视口、缩放尺寸、目标纹理和立体状态，并在跳过时记录原因。

离线复现使用 DeferredShading 透视相机和带偏移的局部视口。Unity 6000.5.7f1 的相机像素尺寸为 266×607，深度附件为 512×768。按相机像素尺寸分配颜色附件会报尺寸不匹配。仅总览纹理路径允许此类视口，按完整纹理分配，按相机视口绘制。`PORTRAIT layout pixels` 要求视口外变化为零，移动视口再移回时画面一致，释放后恢复原图。检查 LayoutToon 和 LayoutPortrait 的眼睛、描线及衣物位置。该复现不能单独确定实机相机参数。

同一预览稳定 500 毫秒才开始或继续采样，隐藏或更换模型时暂停，丢失总览时每秒最多重查一次。五分钟总时限覆盖首次等待和中途暂停。探针只读总览宿主的渲染器数量，动作与材质测试使用独立隐藏骨架。各角色分开报告，单个失败后继续检查下一个，整组全部通过才记录 PASS。实际玩家模型替换和可见效果另行验收。佩丽卡的 recovered 路径和达妮娅的 rest 路径均逐帧检查双侧掌心误差不超过 0.1 毫米和每侧五指。旧版试验日志中佩丽卡的 host 路径标注 `palm=n/a`，只作为历史基线。

旧探针在游戏中已通过两名角色的手部检查和达妮娅的全身平移与恢复。随后因缺少 `Shader.GetPropertyType_Injected` 中止，佩丽卡全身未执行。打包时仍严格检查 ShaderLab 类型。游戏端用临时材质检查属性存在、浮点和纹理类别、四通道向量读写。此检查验证可用性，不区分底层同样按四个分量存储的 Color 和 Vector。

### P4 · 服务端套装与总览相机

5.0 正式版中，佩丽卡的实机 `Camera_inventory` 使用 DeferredShading，完整视口为 1248×1814。相机返回 `stereo=True`，但目标是单层 Tex2D，`vr=None` 且 `eye=Mono`。在旧的检查中，相机因此被跳过。只对已确认的总览单眼纹理接受这种组合。左右眼、XR 纹理、数组、多层目标和普通立体相机不适用。

本地提交 `75a649d` 对应的客户端在实机总览中记录了佩丽卡的 `Bound overview`、`Portrait prepared` 和 `Portrait post-render`。记录中的 2,263,872 是相机目标面积，不代表可见角色像素或最终 UI 合成结果。保留原机位截图核对，特别检查眼白、发丝、脸部阴影、下半身和装备边界。后续眼部与视线实现需用相应客户端重新核对 `Overview eyes` 日志、切换角色、离开和重新打开总览时的画面。

在隔离的 Unity 6 交互测试中，`PORTRAIT EYES PASS` 检查眼部材质、目影接收、同姿势开关差异和释放。Eyes.png 使用故意放大的眼部参数来检测差异，Portrait.png 才是基础光照对照。`PORTRAIT GAZE PASS` 检查转头上限、同帧重复渲染、关闭、切换相机和骨骼复原。材质测试通过黑白背景差值测量 Host、Toon 和 Portrait 的透过率。描边优先级和眼部校验逐角色读取，最后运行七组风格的面部光照矩阵。所有检查写入独立测试目录，不在已安装的插件下放置散装渲染资源。

### P4 · 预览相机与单件材质

保留配置键 `[诊断] 总览绑定`。启用后，客户端在资源清单验证成功时订阅相机回调。通过 `Skin.ApplySkin` 通知和新相机扫描发现宿主，定期复查漏掉的实例。按角色共享资源，只接入校验过的资源键、角色 ID 和部件名。首次头像可能只有一次渲染机会，当相机图层匹配待加载部件时会等待对应请求完成，冷启动耗时需在实机检查。

原来的总览限制只保留在独立探针中。相机合成可直接使用每个宿主材质的 `_Region` 对应到完整角色的调色板。只有三件齐全、同一骨架且由加载完毕的 `PlayerModelView.PlayerBody` 持有时才启用完整替身。宿主隐藏后不再重复提交。头像不要求躯干、动画或武器。头像生成器即使使用整套衣服和 MenuPlayerPoser，也保留自己的宿主。核对 EquippedCard 图片，再在游戏中分别穿两套衣服检查所有头像，尤其检查当前所穿角色。这里覆盖使用单眼预览纹理的 Game 和 Preview 相机，独立于战局输出链路。

运行 `TestUnity6Interactions.ps1` 时核对 `PREVIEW SURFACES PASS`。对比每名角色的 HeadHost、HeadPortrait 和 AccountPortrait 图片。检查单头首帧、图层排除、隐藏、对象池重新激活、换回原版网格、三件宿主、完整替身、混搭回退和缓冲区释放。

旧版 Unity 6 Host 着色器可能缺少 `_CBTint` 默认值。PMX 裁剪会使宿主深度缺失，即使合成改变了许多像素，头像仍可能不完整。预览阶段只给缺该属性的 CharacterBridge 宿主复制材质并补单位向量，离开时仅还原仍由预览占用的槽位。两名试点应分别用早期和修正后的资源测试。`PREVIEW LIGHT` 在 384×384 单头图上要求 R+2G+B 达到 480 的像素超过 1500 个，达到 640 的超过 150 个。

自定义左侧卡片有独立的 PlayerIcons 持久缓存。仅在头部路径匹配 `volcano_<id>/head.bundle` 且对应角色清单已通过校验时，给游戏原有的图标键混入 Portrait 版本和角色包 CRC。首次核对 `Portrait icon` 的键、游戏新生成的图标和实际 UI，重启后应复用同一个键。保留旧索引、旧图标和原版角色缓存。相机合成、图标请求和最终画面分别验收。

实机先看账号选择界面，再打开自定义，检查右侧特写与左侧缩略图，最后回总览。核对每个实际相机首次 `Portrait prepared` 和 `Portrait post-render`。单件预期 hosts=1，完整替身预期 hosts=0 且 rigs 大于零。已有缓存的静态图可能不会重新请求绘制，不能凭相机日志推断最终 UI 像素。保持未选中的原版角色和档案不变。

#### 试点卡片实机回归

5.0debug 的 `c2f634d` 能触发图标绘制，但全套角色会出现全透明卡片。换装后透明问题随完整套装切换。图标生成器也使用 PlayerBody 和 MenuPlayerPoser，判定为预览并不足以授予隐藏宿主的权限。`cc0746f` 将替身限制在实际拥有该身体的 PlayerModelView，其他预览继续逐部件应用 Portrait。

穿戴达妮娅时，`Camera_matchmaker` 的 780×1500 和 1766×1864、`Camera_inventory` 的 1248×1814 均有绘制与后处理记录。实机 `PlayerIconCamera` 在 1000×1000 目标上重新绘制了两张 500×500 的卡片。取样和人工看图都通过。达妮娅有 10598 个可见样本，其中 9283 个达到亮度阈值。佩丽卡分别为 8575 和 5435。账号、右侧大图和总览仍需另看最终画面。不同安装的文件编号和缓存键会变化。

下面的只读检查适用于本次两名试点的默认画风和图标尺寸。在 Windows PowerShell 7 中将 `CB_GAME` 指向游戏根目录，打开自定义头部页，等图片写入完成。每隔四个像素取样，排除空白、只剩衣领和大面积暗脸。人工检查裁切、五官及角色身份。脚本已用本轮两张正常图片、两张旧暗图和三张透明图验证。

```powershell
Add-Type -AssemblyName System.Drawing
$folder = Join-Path $env:CB_GAME 'SPT_Runtime/user/sptappdata/live/PlayerIcons'
$index = Get-Content -LiteralPath "$folder/index.json" -Raw | ConvertFrom-Json -AsHashtable
function Test-PilotCard([string]$key) {
    $number = $index[$key]
    if ("$number" -notmatch '^[0-9]+$') { throw 'Missing cache entry' }
    $data = [IO.MemoryStream]::new([IO.File]::ReadAllBytes("$folder/$number.png"))
    try {
        $image = [Drawing.Bitmap]::new($data)
        try {
            if ($image.Width -ne 500 -or $image.Height -ne 500) { throw 'Check sampling scale' }
            $visible = $lit = 0
            for ($y = 0; $y -lt 500; $y += 4) {
                for ($x = 0; $x -lt 500; $x += 4) {
                    $pixel = $image.GetPixel($x, $y)
                    if ($pixel.A -le 10) { continue }
                    $visible++
                    if ($pixel.R + 2 * $pixel.G + $pixel.B -ge 480) { $lit++ }
                }
            }
            "$number.png visible=$visible lit=$lit"
            if ($visible -lt 3000 -or $lit -lt 1000) { throw 'Missing or dark pilot card' }
        } finally { $image.Dispose() }
    } finally { $data.Dispose() }
}
$seen = @{}
foreach ($line in Get-Content -LiteralPath "$env:CB_GAME/BepInEx/LogOutput.log") {
    if ($line -match 'Portrait icon characterbridge/(daniya|perlica)\.bundle cache key=(-?\d+)$') {
        Test-PilotCard $Matches[2]
        $seen[$Matches[1]] = $true
    }
}
if ($seen.Count -ne 2) { throw 'Open both pilot cards first' }
```

### IL2CPP 形变缓冲区回归

达妮娅若出现 `Expected rest, got host`，先核对前一条 `Hand rest fallback`。旧版仅记录了空引用异常消息。目标 5.0debug 的 UnityEngine.CoreModule 互操作程序集在 `Mesh.GetBlendShapeFrameVertices` 内对三个输出数组分别调用 `AsSpan()`，传入空引用会在进入 Unity 原生函数之前失败。手部和眼睑现在用零长度原生数组表示省略的法线与切线。袖口逐帧写入形变时复用读出的顶点缓冲区。

客户端测试检查编译后的调用点及共享空数组的初始化。Unity 编辑器里的 `GripCheck.Run` 覆盖两名角色、三档帧率和宿主状态还原。两项检查均不能替代游戏原生复验。独立探针走共享手部求解器，不加载旧版 LocalRole.Daniya 扩展。迁移该扩展时还需核对 `RolePacks/Daniya/DaniyaHands.cs` 中的同类读取。

### P4 总览与可选资源

5.0debug 的独立记录（模块 f97f6222-f405-49b6-aaf5-06e6aba3c032）确认总览视图的 7 个蒙皮均有根骨。两名角色手部各完成 31 帧，达妮娅全身平移 60 毫米后恢复宿主并通过材质校验。佩丽卡在全身初始化时误入 PMX 加载，未完成该轮检查。其清单只要求 Portrait、EmbeddedRenderer、RoleSettings。

读取器按完整地址索引当前包，不再依赖 AssetBundle.Contains 判断可选文件。已列出的文件仍须按类型加载，声明必需却缺文件时拒绝加载。Unity 6 交互测试的 DISPLAY PASS 应分别显示佩丽卡 pmx=False 和达妮娅 pmx=True，并确认各自的 Portrait。游戏端另核对 PMX listed 与 loaded 以及两次卸载，不能用编辑器结果代替。

### P4 游戏复验通过 · 隔离骨架

SPT 5.0.0 / EFT 1.3.5.48982，检查模块 `11c3f0a0-1536-4fa1-a2d4-00327b0314ae`，DLL SHA256 `82698852A07432B4897883F8D9609BB69DC3467E90DD3EE1F1494CD8E3DF7C44`。总览 7/7 个蒙皮具有根骨，独立记录和 BepInEx 日志的 21 条事件逐项同序匹配。记录 SHA256 `8371F9703CB916B4C93CF6D403DC96B35EF17C82539A879C910B3CDE687DCC7F`。

| 角色 | 手部路径与运动 | PMX 列出/加载 | 全身平移 | 材质及卸载 |
| --- | --- | --- | --- | --- |
| 佩丽卡 | host，139.651 mm | 否/否 | 60 mm | Portrait 通过，宿主恢复并卸载 |
| 达妮娅 | rest，118.600 mm | 是/是 | 60 mm | Portrait 通过，宿主恢复并卸载 |

手部与全身各记录 31 帧。佩丽卡按预期采用宿主拓扑。此次仅由原生玩家总览触发，驱动骨架仍由测试生成。真实玩家骨架、着装、可见性和合成仍需另验。

## 0.9.0 P4 · 全身骨架与交互离线回归

执行前准备上面两份通过 Unity 6 回读的角色工作目录。脚本只复制已验证的展示包和头、上衣、下装及手部宿主包，使用副本中的 SPT_Runtime，运行完恢复本进程的环境变量。分别运行四次 Unity 批处理，将结果写入 Run.log、Rifles.log、Props.log、Wrists.log。

```powershell
$interactions = & ./SDK/Tools/TestUnity6Interactions.ps1 -Workspaces $p,$d -Editor $env:CB_UNITY -VerifyInputs
$managed = & ./SDK/Tools/TestUnity6Interactions.ps1 -Workspaces $p,$d -Editor $env:CB_UNITY -VerifyInputs -ManagedCloth -CompareCloth $interactions
```

- 使用实际网格、骨骼和合成的动作轨迹。逐角色核对 30、60、120 Hz 的交互、步枪、近战和道具，检查手腕扭转、菜单动作取消、临时显示物与原始可见性恢复。另测不完整套装、后到骨骼、重复槽位、对象池复用和失败重试。
- 同一次验证中，佩丽卡和达妮娅的手腕漂移与恢复读数均为 0.000。步枪主手姿势最大误差的日志读数为 0.001 mm。两名角色在预热后连续执行 120 次换弹姿态更新，编辑器当前线程分别增加 0 字节托管分配。此断言不覆盖 Unity 原生分配、IL2CPP 包装开销及整帧性能。
- 5.0 客户端编译全身求解器和共享运行时依赖，按原始骨长计算约束。默认仍只做资源发现。完整渲染管线、角色扩展、游戏内玩家装配及实战验收仍需独立验证。

### P4 总览动画与衣物

第二条命令在独立 Unity 工程中开启客户端使用的 `CB_MANAGED_CLOTH`。沿用 EZSoftBone 的骨链、兄弟约束、接触投影和 60 Hz 固定步长，直接计算展示层使用的默认曲线，保留 Unity 工程原有组件路径。仅接入总览的眨眼、待机、眼部微动、柔性区域和裙摆，脚底采样延迟到动作或地面接触需要时。角色显示包按完整地址读取 Tracks.bytes，不枚举其他动作库。

每个频率预热 32 帧后模拟 16 秒，记录眨眼、耳部动作、裙摆及当前线程托管分配。随后用 250 毫秒长帧检查恢复。比较两次运行中每个裙摆子节点的局部位置，按角色比例换算为毫米，偏差超过 0.1 毫米即失败。佩丽卡在 30、60、120 Hz 下共比较 53,760 个样本，最大偏差为 0 毫米。达妮娅没有裙摆链，单独验证无裙摆路径。两人的稳定采样均为 0 B。这些数据来自 Unity 编辑器，游戏内开销、观感和其他角色尚未验证。

### 角色绑定与异常恢复

Run.log 每名角色需有 `HAND BINDINGS PASS` 记录。手部检查覆盖空骨架、部分填充、同一根骨下的手指重绑、停用再启用、外部网格替换和释放。骨骼长期不完整时，读取骨骼数组的间隔逐步放宽至最多 16 次刷新。收到重新装配通知时立即复查。稳定状态预热后合计测量 120 次列表刷新和手部更新的编辑器托管分配。

同一条交互测试命令还会把客户端 BodyBindings、GearVisibility 和相应测试复制到隔离工程。Run.log 须分别包含两名角色的 `BINDINGS PASS` 和一次 `GEAR VISIBILITY PASS`。两名角色各用两套独立宿主骨架测试，检查同款角色并存、替换单个部件、重复部件、预隐藏、姿态及扩展异常、单个宿主退出和重复释放。装备检查覆盖当前相机、其他相机、手持瞄具和已销毁组件。

客户端 `--rig` 检查解析两份实际导出配置并验证装备缓存。缺失字段、顶点数变化、角色不匹配和重复键会使缓存失效。常规测试在托管数组上重复校验 32 组各 78,285 个顶点，检查末尾差异、长度错误和非有限数。性能读数仅覆盖比较循环，排除从 Unity 取得 UV 和颜色数据的成本。游戏内的角色加载、双角色同屏及相机回调仍待验证。

## 0.9.0 P4 Preview · SPT 5.0.0 IL2CPP

从项目根目录运行下列命令。常规构建含客户端、API 和独立服务端，`-CoreOnly` 仅含客户端与 API。验证 ZIP 在 `SDK/Build/Packages/0.9.0-P4-Preview-<编号>`。不含角色资源、旧版角色 DLL 或独立检查插件。

使用备份过的测试档。在配置的 `[General]` 中设置 `Enabled = true` 并在 `[诊断]` 中设置 `总览绑定 = true`。先由服务端注册整套角色包，核对客户端 Verified 记录。打开原生角色总览后，视图稳定 500 毫秒并且同一套头、上衣、下装齐全时才异步请求资源。加载前后复核清单、路径及文件状态。检查 Bound overview、换装、切换视图和退出恢复。默认关闭时及无有效角色包时均不查找视图。

实机模块 `4ae29013-5b30-434a-b664-f13369f7c5b6` 的 Camera_inventory 为 1248×1814 全视口延迟相机，595 次均因 stereoEnabled 被拒绝。当前总览对显式目标纹理检查实际眼别、Tex2D、单层和无 VR 用途。分层目标、打包双眼及单眼通道仍拒绝。检查 `Portrait input`、`Portrait prepared`、`Portrait post-render` 与实际画面，禁止单凭回调认定通过。

首次构建指定 6000.5.7f1 编辑器。Core 的 Edge、Scene、Render、Gear、Eyes、Lens 分别嵌入客户端，回读 ZIP 内的 DLL 与 Core.sha256 比较。仅无法解析内存加载接口时，按 SHA256 在 BepInEx 缓存中创建核心资源副本。打包时只在临时副本内处理 CRLF，转换后必须与 SDK 输入摘要完全一致。`-SkipUnity` 只复用同一 SDK 下经过核验且输入未改变的六包构建。直接 dotnet 构建不包含客户端资源，仅供托管测试。

交互回归的 `PORTRAIT CORE PASS` 验证共享及角色渲染器选择、摄影棚参数与资源释放。`SCENE FIXTURE PASS` 验证 Unity 内的可见光、热成像、夜视、遮挡和相机隔离。设备状态接入、RenderStack 缩放输出及战局仍须实测。资源打包通过不代表装备、镜片与眼神全部接入。

```powershell
$env:CB_GAME = 'D:\SPT-5.0.0'
$env:CB_UNITY = 'V:\Unity3D\6000.5.7f1\Editor\Unity.exe'
./Build.ps1
$archives = 'D:\Roles\Verified'
./SDK/Tools/TestRegistration5.ps1 -Archives $archives
./SDK/TestRegistration.ps1 -Archives $archives -KeepTest
```

将 $archives 指向含 Perlica.zip、Daniya.zip 和 SHA256SUMS.txt 的已验证角色目录。双端测试提取清单内的角色数据，排除旧插件，在 SDK/Build 下独立调用 SPT 的加载器、工坊路由和保存服务。测试档为当次生成的虚拟档案。客户端测试使用同一响应和 SPTushonka 索引，不建立真实游戏连接。

完整隔离服测试需要 PowerShell 7.4 以上。它会重新执行双端测试，在 SDK/LocalTest 下创建不含玩家档案的服务端副本，监听本机回环地址，默认端口 27943。测试探针仅存在于此副本，宿主启动完成后请求正常退出。保留运行日志。指定 `-KeepTest` 会保留完整副本，超时也保留现场，禁止强制终止。

### P4 总览生命周期复测

- `OVERVIEW OWNERSHIP PASS` 检查可见模型的启用标志、网格移出当前视图、拒绝其他视图的部件、重新进入和上衣禁用后的原状恢复。它不测最终画面像素。
- 角色声明的三个宿主网格必须与套装 ID 一致。缺骨导致暂时无法匹配时，重试间隔依次为 1、2、4、8 秒，上限 8 秒。单个包的异常只阻止当前视图中该版本的包继续重试，切换角色或视图、更新文件后可重新加载。
- 加载中关闭视图时，旧请求完成后只释放资源。托管测试在预热后单独采样 10,000 次稳定更新，不将 .NET 对采样循环的运行时重编译记作角色更新分配。

### P2 验证记录

两名角色各 6 项外观、2 项商人供应，合计 11 个资源。5.0.0 RELEASE 完整隔离服正常退出。双端测试核对重复注册拒绝、USEC/BEAR 换装及语音存盘、清单和缓存回退。佩丽卡主资源 CRC 为 973B21C7，达妮娅为 8B73E199。每 60 次回调最多检查一次调度，空索引至少间隔一秒，成功扫描后至少间隔五秒。后台任务按文件路径、CRC、大小与修改时间复用校验结果。启用后日志中的 Verified 仅代表文件校验通过。未在游戏内加载模型。

## 0.9.0 P1 归档说明 · SPT 5.0.0 IL2CPP

需要 Windows x64、PowerShell 7、支持 .NET 10 的 SDK 与 .NET 10 运行时。使用已完成首次启动的 SPT 5.0.0 正式版，EFT 1.3.5.48982、Unity Player 6000.5.7f1。请从同一次安装读取 BepInEx 6、Il2CppInterop、SPTushonka 和 interop。构建过程不会启动 Unity 编辑器、服务端或游戏。

```powershell
$env:CB_GAME = 'D:\SPT-5.0.0'
./Build.ps1 -GameDir $env:CB_GAME
dotnet run --project SDK/Tests/Compatibility -c Release
dotnet run --project SDK/Tests/OutfitTests.csproj -c Release
```

构建会运行 [ClientLifecycleTests](SDK/Tests/IL2CPP/Program.cs)。测试使用实际 BepInEx 插件元数据解析和配置文件，临时目录承载测试配置，托管测试替代 Unity 组件挂载与 SPT 索引访问。覆盖重复初始化、绑定失败后的恢复、旧配置迁移、禁用、重载、销毁和采样统计。计时只包含托管循环，检查当前线程的分配，不推算游戏 FPS。

在 `SDK/Build/Packages/0.9.0-P1-<编号>` 找到 ZIP 和 SHA256.txt。包中包含客户端、API 与许可。构建脚本从测试输出取 DLL，再与客户端编译输出比对。手工复验可运行 `./SDK/Tools/TestClientPackages.ps1 -Foundation -GameDir $env:CB_GAME -Directory <本次输出目录>`，使用同一份构建产物。

### 游戏验收

1. 关闭游戏，在独立 5.0 测试副本中确认没有其他 CharacterBridge 核心或旧角色扩展。将 P1 ZIP 解压至测试游戏根目录。无需安装角色或修改档案。
2. 启动后在本次 BepInEx 日志中核对 `CharacterBridge 0.9.0 IL2CPP P1 loaded` 和 `CharacterBridge LateUpdate active`。前者确认挂载，后者确认原生回调。若原配置的 `[General] Enabled` 为 false，启用后再核对第二条。
3. 在固定菜单场景开启 `[诊断] 空载采样`。预热 120 帧后统计 600 个连续 LateUpdate 间隔，查看日志 `P1 LateUpdate n=600`，记录 P50、P95、P99、最大值及前后 SPT 资源索引总数。索引包含所有模组。加载、切换场景、失焦或限帧都会影响结果。关闭再开启可重新测试。
4. 采样期间禁用客户端，确认出现 `CharacterBridge suspended`。重新启用应重新预热，旧窗口不计入新结果。检查退出和再次启动时没有重复组件或异常。回退时退出游戏，仅移出本次安装的两个 DLL，保留配置。

也可在启动游戏前保存 `$start = Get-Date`，在主菜单运行以下只读核验。将 `$archive` 设为本次安装的 ZIP 路径。若未开启采样，省略 `-RequireSample`。脚本核对两份 DLL、日志修改时间、最后一段启动记录和回调顺序。菜单是否显示、画面是否正确仍需人工确认。

```powershell
./SDK/Tools/TestClientStartup.ps1 -GameDir $env:CB_GAME -Archive $archive -StartedAfter $start -RequireSample
```

P1 不包含角色替换、Unity 6 资源、服务端、Dance、角色扩展和 Fika。请勿混装旧 Core。SDK 的 Scan 仍可离线使用，旧版 Unity 制作及下列历史流程请使用 `4.1-legacy`。

### P1 实机记录

在 EFT 1.3.5.48982、SPTushonka Custom 5.0.0 和 Unity 6000.5.7f1 下，2026-12-23 01:16 的主菜单会话已核对两份 DLL、BepInEx 加载顺序、BridgeDriver 原生注册与 LateUpdate。主插件和兼容入口各加载一次。启动日志中未发现 CharacterBridge 错误。

| 文件 | SHA256 |
| --- | --- |
| CharacterBridge.dll | `3CAD07FFF6C21956D7136CAAF5D9FD9602CE230D29FDE4B725597DD675BF1578` |
| CharacterBridge.API.dll | `64F5109A25EC5CBE4269B5C032D20C8E88C69E9C6629A964E4CD257D20293183` |

本次记录出现了采样开始和运行暂停，未输出完整的 600 帧窗口。托管测试的零分配结果不能代替实机帧率或原生调用开销。未进入战局。

## 4.1.6 历史验证说明

公开版基于 Volcano-CharacterBridge 0.8.68.34，使用独立工作目录构建。`-WithRoles` 编译并检查已登记的扩展，客户端构建不生成扩展合集。每个角色 ZIP 由 `SDK/Tools/TestRoleZip.ps1` 校验对应的扩展与许可。首次编译请运行根目录的 Build.ps1。它会调用 Unity 生成资源，然后编译 C# 项目。对比验证以资源名称、可加载性和测试结果为准，重新构建的 Unity 二进制文件可能有不同的哈希值。

## 资源回读

[ClientResources.Build](SDK/Unity/Assets/Editor/ClientResources.cs) 使用 Windows 64 位目标。每个包都要能够独立加载。测试按客户端实际读取路径核对 Shader 和文本资产，并检查 Shader 支持状态和编译错误。

| 文件名前缀为 characterbridge- | 用途 | 部署方式 |
| --- | --- | --- |
| edge、eyes、lens、scene、gear | 轮廓、眼部、镜头、场景受光、装备 | 嵌入 CharacterBridge.dll |
| render | 通用渲染 | 放在主插件旁 |
| library、preview | 动作库、预览卡片 | 仅随 Dance 提供，放在附属插件旁 |

每次构建自动执行 [安装包检查](SDK/Tools/TestClientPackages.ps1)，对照选项验证独立 ZIP 的文件列表、程序集引用、播放器类型和许可清单。先构建完整组合再构建默认版本，核对第二次输出仅有 Core。默认回读 6 个资源包，选装舞蹈回读 8 个。

## 在本机复核

在仓库根目录设置 README 中的环境变量。关闭已打开的 SDK 工程，依次运行下列命令。

```powershell
./Build.ps1 -WithRoles -WithDance
dotnet run --project SDK/Tests/Split -c Release
./Build.ps1
dotnet run --project SDK/Tests/Compatibility -c Release
dotnet run --project SDK/Tests/OutfitTests.csproj -c Release
foreach ($method in 'EyeSystemTests.Signals','InkDistanceRegression.Check','CBIsolationTests.Run','CBWave25Tests.CheckAll') {
    $log = Join-Path $PWD "$method.log"
    $arguments = "-batchmode -force-d3d11 -quit -projectPath `"$PWD/SDK/Unity`" -executeMethod $method -logFile `"$log`""
    $p = Start-Process $env:CB_UNITY -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "请检查 $log" }
    Select-String -Path $log -Pattern 'EYE_MODES|EYE_SIGNALS|EF43 CONFIG PASS|ISOLATION MATRIX PASS|WAVE25 SDK PASS|EF43 SELF PASS'
}
& $env:CB_BLENDER -b --factory-startup --disable-autoexec --python-exit-code 2 --python ./SDK/Tests/PmxMaterials.py
if ($LASTEXITCODE) { throw 'PMX material tests failed' }
```

- 眼部测试覆盖 10,201 组透明度组合，以及 30、60、120 帧率下的动态信号。
- 距离描边测试覆盖旧配置、错误数值、近远端点、相机移动、变焦、正交投影以及预览退出后的设置恢复。
- 鸣潮与终末地测试分别检查烘焙、预览、版本切换和缺图回退。首次运行需等待 Unity 编译着色器。
- Shader 测试检查 7 种预设、49 组依赖变更和 21 组基础变体下的渲染通道和贴图处理。
- PMX 测试检查 UV 覆盖、平铺、材质标记、手动覆盖和旧版规则。

如需编译 Fika，请在构建时传入自己的 Fika.Core.dll。编译通过只能验证引用和接口。实际联机同步、游戏内展示、角色注册、装备交互和现有存档兼容性需要配合本地游戏及角色资源另行验证。

## 换装和分发检查

在仓库根目录执行以下离线测试。

```powershell
dotnet run --project SDK/Tests/OutfitTests.csproj
python -B SDK/Tests/LicenseChecks.py
pwsh -NoProfile -File SDK/Tests/Test-Notices.ps1
```

测试枚举 4096 个部位组合，检查许可文件缺失、冲突与篡改。上面的兼容性测试还会验证旧配置迁移和新配置优先。

游戏内另行核对未保存的手动试穿、同名角色、缺件、战局禁用、快速切页、重登持久化和断网后的档案状态。检查第一人称、本人第三人称、队友、手持武器和原本已隐藏的装备。使用独立服务端验证整套换装、单独切换语音和重登后的保存结果。

验证装备渲染器时，将 SDK/Tests/GearVisibilityTests.cs 与 SDK/Client/GearVisibility.cs 复制到隔离 Unity 工程的 Assets/Editor/，运行 GearVisibilityTests.Run，检查隐藏、按相机恢复、瞄具排除、预隐藏与销毁。另将 SDK/Tests/LicenseSmoke.cs 复制到独立 SDK 副本的 Unity/Assets/Editor/，运行 LicenseSmoke.Run 检查完整包和模型包。两个测试都无需真实角色素材。

## 4.1 历史舞蹈联机回归测试

下列命令仅用于 4.1-legacy。当前 5.0 构建暂不支持 Fika。

指定本机 Fika.Core.dll 后，用以下命令验证命令判定、转盘再次触发、主从时钟、跟跳和停止。测试使用模拟数据包，实际局域网联机和游戏内画面请按[验收清单](SDK/Docs/Dance.md)检查。

```powershell
$env:CB_TEST_FIKA = "$env:CB_GAME/BepInEx/plugins/Fika/Fika.Core.dll"
./Build.ps1 -WithDance -FikaDll $env:CB_TEST_FIKA
dotnet run --project SDK/Tests/Split -c Release "-p:FikaDll=$env:CB_TEST_FIKA"
```

## P5.8 藏身处动作回归

5.0debug 实测日志里达妮娅从第一人称播放 32、34，切换到全身后主镜头仍提交 Portrait，停舞后恢复手部。旧日志没有场景剔除列表或光源测量，不能据此断言是哪一层剔除了地图物件。

离线使用 Unity 6000.5.7f1 的 OrbitTests 复现原视锥漏掉身后目标，核对反向视锥的六个平面、相机隔离、跨一帧有效期和释放。PreviewStageTests 使用两名角色验证 Performance 灯光进入与退出，角色仍是世界对象。只在藏身处本地舞者使用主相机普通视觉时启用。附加视锥由可选 Dance 扩展在 ObjectCulling.Culling.CollectViews 收集后提供，保留原视野，不改全局开关。

待合并实机验证时，在藏身处对着明显的家具从第一人称开舞，环绕 180 度、缩放、停舞，再转为自由镜头。核对家具及其灯光、眼睛和面部、停舞后的双手。记录 Hideout orbit visibility 和 Hideout Portrait studio 切换。缺少前者时需确认本机 CollectViews 是否被调用。若仍缺物件，需继续区分 PerfectCulling 和 RenderStack 等其他可见性路径。

## P5.8 第一人称持枪与手型回归

两名角色分别使用 40 根原生输入骨骼。独立的模型关节按源模型掌宽和各段指骨长度求解，再将结果写到私有手部网格。工坊“第一人称手臂放大”仍控制等比放大，零强度为模型原尺寸。旧包的完整手型恢复按有向三角形、UV 和两手的解剖侧别核验。遇到矛盾位置、明显不同的法线或缺失顶点时保留安全回退。不同于手部，旧下装的还原规则未变。

Unity 6000.5.7f1 在四个屈指、转腕姿势中对两骨混合且位于指关节附近的顶点采样。基线由相同姿势和权重的线性蒙皮计算，修正值取自 BakeMesh。误差是顶点至关节距离相对等比静止手型的绝对差均值。该指标不测枪械穿插，也不代表所有顶点或游戏帧率。

| 角色 | 驱动 | 采样数 | 原线性混合 | 修正后 | 掌宽及指节最大误差（除去倍率） |
| --- | --- | ---: | ---: | ---: | ---: |
| 达妮娅 | rest | 4008 | 0.2281 mm | 0.0001 mm | 0.00015 mm |
| 佩丽卡 | recovered | 1960 | 0.3050 mm | 0.0038 mm | 0.00019 mm |

两人各 120 次动态弯指测得 0 B 托管分配。关节修正复用顶点缓冲，形变变化时仍需向 Unity 提交私有网格。另测同帧静止权重被覆盖、倍率最大再归零、错误 UV 拒绝、复用骨架和停用恢复。旧角色导出日志可以记录 host，当前原生探针仍严格要求佩丽卡绑定为 recovered。

合并实机验证时，由测试者依次持枪、开镜、换弹及切换武器，检查虎口、扳机指、托枪手和袖口。对照 First person hands 的 route 和 Hand pose 的 camera、scale、knuckles、rest。打开 Ctrl+F11 将第一人称手臂放大调到零对照原比例，再恢复原设置。切换视角和停舞后核对重新绑定及日志。

## 0.9.0 P5.8 菜单武器检视跟随（历史回调版）

5.0debug 的 MenuPlayerPoser 在开始、结束武器操作和回到待机时分别通知对应预览实例。双手枪与单手枪使用主握点，检视期间允许副手脱离。菜单预览在相机剔除前读最终姿势，同帧多个相机只推进一次。释放预览时还原原动画器的剔除模式。

Unity 6000.5.7f1 隔离测试中，佩丽卡和达妮娅在 30、60、120 Hz 的模拟检视均通过 PREVIEW INSPECT，枪模末次修正后主握点误差小于 0.001 mm。PREVIEW LATE POSE、多相机、枪械、手腕、动作、表情及 IL2CPP 客户端包检查通过。模拟动作不验证原生事件的实际派发。

合并复测时在总览、成就、PMC 选择和加载界面等到检视开始，核对 Preview weapon 的 operation=start 和 end、右手握把、左手脱离及复位。检视中切换页面，确认下一次预览无残留。

## 0.9.0 P5.8 旧动作水平位移

`-WithDance -TravelDirectory $travel` 使用本地 CBX 目录。打包检查 94 条共 244220 字节，逐条核对源文件和 ZIP 内字节。另用独立样本验证错误标识、帧数、非数、无穷值、半径越界、首尾不闭合、高度越界、长度不符和非法文件名均被拒绝。原始动作和位移文件不入库。

Unity 6000.5.7f1 读取与 5.0debug 相同的 pilot-common 动作包（SHA256 `83BC6F402FEAB81150B960DA0F200033559F4EBB0406871B29662AA1D71839EC`），核对无附加数据、Dance 路径和逐文件回退三种读取方式。验证动作签名、周期、原有高度、玩家锚点及停舞归位。展示骨盆按 0° 和 90° 朝向各采样一周期，以下为还原到动作朝向后的局部 X 范围，单位为米。

| 动作 | 达妮娅 | 佩丽卡 |
| --- | --- | --- |
| CX_32 | −0.0676 至 0.1183 | −0.0740 至 0.1295 |
| CX_33 | −0.2411 至 0.1433 | −0.2640 至 0.1569 |
| CX_34 | −0.0806 至 0.0778 | −0.0883 至 0.0852 |

两名角色均为 `TRAVEL PASS tracks=3 restored=3`，最大水平误差 0.0004 mm。其余位移数据只验证文件，未逐舞播放。合并实测时检查 pilot-common 的 `Action library ready` 含 `travel=3`，观察跨步、转向、循环、停止及藏身处镜头。

## 0.9.0 P5.8 加载页骨架及战局自由视角

2026-12-24 的 5.0debug，原客户端对应 `a28935b`。达妮娅在 Camera_timehascome0 的第一次提交为 `draws=1 hosts=0 rigs=1`，握持倍率 0.720。Player roster active 之后同名加载相机变为 `draws=3 hosts=3 rigs=0`，仍有 Portrait 输出。战局切换后为 `rigs=1 hands=0` 和 `view=FreeCamera`，此处 hands 统计第一人称手臂。

旧版在 Unity 6000.5.7f1 中将展示模型移入独立预览场景并在 LateUpdate 与绘制之间卸载，保留原驱动、装备和相机，不派发换装事件，复现 `Scene handoff lost display rig actors=0 hosts=3`。现场日志未记录 Unity 销毁对象的调用者。修复后运行时仅将受控菜单克隆随绑定保留，仍由 BodyBindings 负责销毁。原驱动不再拥有完整套装时仍需解除绑定。若单独丢失克隆，绘制前重新判定归属。PREVIEW HANDOFF PASS 覆盖两名角色丢失模型后的当帧恢复、旧装备释放、新装备绘制和多次绘制只采样一次。编辑器不覆盖运行时 DontDestroyOnLoad 的执行。

本机 IL2CPP 枚举测试覆盖 ThirdPerson、FreeCamera、FirstPerson 和未知值。菜单与战局在绘制前共用 HeldGrip 检查。两名角色在 30、60、120 Hz 的 WORLD GRIP PASS 中模拟采样后再改变物品位置、旋转和展示根位置，主握点最大误差 0.0004 mm。另验武器子相机、停用和换父节点拒绝，绘制后还原。PROPS、WRIST、PREVIEW INSPECT 一并复测。模拟器不运行 EFT 控制器。

实机回归由测试者操作。开发侧只读日志。

1. 从 PMC 选择到战局加载结束观察体型、手指及握持。加载相机应保持完整角色，不应在世界创建后持续回落到三件原始蒙皮。若出现 display lost，结合后续握持和画面判断重建。相机日志仅在首次准备及重新建立记录。
2. 同局第一人称切到自由镜头，核对 `Player grip` 的 view、motion、camera 和 scale。测试检视、换弹、切枪、治疗和投掷。恢复第一人称后核对手臂与瞄具，正常离场检查释放。切换视角不改变玩家碰撞或操作输入。
3. 旧实机日志提示 MenuPlayerPoser.OnWeaponOperationEnd 存在内联调用，OnWeaponIdleStart 有共享实现。此次视角分支不依赖这两个事件。菜单检视仍须单独核对原生事件实际派发和动作结束后的手势。

## 0.9.0 P5.8 原生动画采样、双骨架重绑和外部视角隔离

2026-12-24。此节取代前文依赖 MenuPlayerPoser 事件的检视判据。5.0debug 上一轮客户端为 `b809768`。日志提示 OnWeaponOperationEnd 内联到 OnWeaponOperationStart，OnWeaponIdleStart 与 IEventsConsumer.OnIdleStart 共享实现。该轮没有记录检视事件。加载相机曾记录完整骨架，未见重复回落记录。舞蹈环绕镜头对应的 FirstPerson 记录不能验证 Freecam。

### 实现依据

- 本地 4.1 客户端中，开始回调内可直接取消，首次 idle 也可能只清除延迟标记。操作期间动画器维护 UI_WEAPON_OPERATION。武器类别来自 WEAPON_TYPE，_weaponAnimationType 为动作索引。5.0 客户端删除三个事件补丁，在可绘制当前模型的首个相机读取该模型动画器及最终手腕姿势。控制器更换时归还旧剔除设置。无法读取操作位时保留有效的武器类别，缺少类别时仅对加载器仍持有的同一物品尝试分类。
- 皮肤重新应用后即使骨盆、网格及渲染器未变，也按骨骼对象逐一核对。仅绑定和重新核对时读取骨骼数组。Skin.Apply 通知按当前装备归属分发，已登记的玩家在关闭菜单预览时也接收更新。战局相机绘制前处理晚到的皮肤通知。
- 核心保留原生 ThirdPerson。单独的 [外部视角适配](SDK/Client/Compatibility/ExternalViewAdapters.cs) 仅对已加载的 com.terkoiz.freecam 1.4.9 接受额外的 FreeCamera 枚举。不更改游戏视角、控制器或镜头。未安装、版本不符及重置后都关闭额外识别。

### 离线验证

- 5.0debug 互操作程序集、核心包及带舞蹈和角色扩展的组合包通过构建。检查增量包内的核心 DLL，共 23 个 ModulePatch，未引用三个旧回调及动作索引。确认两个参数的读取方法存在。核心无 Freecam、Fika 或 Dance 程序集依赖。
- Unity 6000.5.7f1 的 AnimatorController 覆盖检视中途接入、延迟 idle、同帧取消、控制器替换、单手枪及近战切换。1000 次稳定读取测得托管分配 0 B。此用例使用测试控制器，无法证明原生游戏对参数的写入时序。
- 达妮娅和佩丽卡均通过 PALM REBIND、PREVIEW LATE POSE、PREVIEW HANDOFF 和 WORLD REBIND。保持旧骨存活，更换同名手掌并旋转 35°，确认新手掌驱动展示模型。战局模拟在 Tick 与 Collect 之间向场景提交重绑并检查当帧接管和恢复。稳定绑定更新 120 次测得托管分配 0 B。
- 30、60、120 Hz 的 PREVIEW INSPECT 及 WORLD GRIP 模拟中，两人主握点最大误差分别为 0.0005 mm 和 0.0004 mm。持续跟随、物品换父、武器子相机排除和绘制后恢复均在离线场景核对。

### 合并实测判据

由测试者操作，开发侧只读日志。按总览、成就、PMC 选择和加载页连续观察手腕、手指和枪械。对照 `Preview weapon … operation=start/end source=animator`，确认检视、取消、再检视和切枪时手势随动作变化。只在观察到状态变化时记录，跨画面销毁或同帧取消不要求日志成对。保留原生 ThirdPerson 与可选 Freecam 的分组记录，核对 `Player grip` 的 view、motion、camera、scale 以及回到第一人称和正常离场的恢复。实机还需确认原生 Skin.Apply 回调、动画器参数和第三方实际加载顺序。

## 0.9.0 P5.9 动态适配跨视角状态边界

本阶段补齐原生玩家路径中与菜单预览不同的状态。战局枪械不再统一视为双手枪，按 `Pistol`、`ThrowWeap` 和普通 `Weapon` 依次解析为单手枪、投掷物和双手枪。这样第一人称手部倍率、第三人称握持倍率、背负武器选择和菜单预览共用同一类别规则。手持控制器发生换枪、近战、投掷或治疗切换时清空上一控制器的换弹与检视状态，避免旧状态进入新动作。

舞蹈期间仍由 Dance 扩展决定是否隐藏收纳物。战局中的当前手持物不再因为舞蹈状态跳过最终绘制校验，仍会验证原生控制器、父节点、活动状态、归属骨架和武器相机关系，并在绘制后恢复临时偏移。菜单舞蹈继续使用独立的 `HeldVisuals` 暂存路径，不把战局物品状态写回菜单模型。

### 离线验证

- 5.0 互操作程序集编译通过，IL2CPP 生命周期与工坊方法签名测试通过。
- 现有 Unity 6000.5.7f1 交互回归保持通过，包含双骨架、手腕替换、加载场景交接、30/60/120 Hz 握持和菜单检视。
- 当前代码没有覆盖真实 EFT `FirearmController` 的每一种原生子类实例，仍需在实机中检查手枪、双手枪、投掷物、治疗、近战和舞蹈中持枪的画面表现。

### 合并实测判据

按第一人称、原生第三人称和可选 Freecam 分组操作。每次换枪后先观察 `Player grip` 的 `motion`、`scale` 和 `view`，再执行换弹、检查、近战、投掷和治疗。舞蹈中切换动作并观察手持物是否跟随自定义双骨骼，停舞后确认收纳武器、挂件和临时偏移全部恢复。出现异常时保留同一启动的完整日志，不用旧启动日志替代。

## 0.9.0 P5.10 双骨骼视角路由

`PreviewStage` 在玩家骨架更新时记录低频 `Dual skeleton <role> view=FirstPerson|External hands=<count> lower=adapted|native-or-hidden`。该记录用于区分第一人称独立手网格、第一人称下装替换和第三人称全身展示。它不会在每帧读取骨骼数组，也不会把菜单预览的展示模型当作战局玩家。

第一人称的 `HandBindings` 只接管被识别的第一人称手网格，并按完整骨骼对象数组重绑定。第三人称的 `BodyBindings` 继续接管头、上装和下装宿主。返回外部视角时，手网格从 `HandBindings` 释放，完整身体恢复原生宿主，临时的下装网格也恢复原始 Mesh。日志中的 `hands` 和 `lower` 只表示当前路由结果，不能单独代替画面验收。

Unity 6000.5.7f1 和 IL2CPP 生命周期回归保持通过。实机需要在同一局内完成第一人称、第三人称、Freecam、开镜和离场切换，检查路由日志只在状态变化时出现，并确认手指、下装、枪械和装备没有重复绘制。

## 0.9.0 P5.11 藏身处舞蹈可见性生命周期

`DanceVisibility` 针对 5.0 `ObjectCulling` 的限制集合语义维护一个保守 `CullingView`。舞蹈期间不再追加方向性额外视锥，而是暂时替换为覆盖藏身处范围的六平面视图，避免角色转身时剔除身后的地图物品。同一帧的重复 `CollectViews` 不会重复替换，舞蹈结束、暂停、卸载和相机不再有效时会移除该视图，下一次原生收集会重建正常视图。藏身处判定同时使用 `is` 和 IL2CPP `TryCast`，兼容场景切换时包装对象尚未稳定的帧。失败时保持原生剔除路径，不关闭全局 ObjectCulling。离线构建、客户端回归和 OrbitFrustum 的相机隔离测试通过。

## 0.9.0 P5.12 原生检视与动态握持

`PreviewGrip.NativeMotion` 保留 MenuPlayerPoser 原生检查动画的手腕源变换。枪械检查期间不再进入会重新分配支撑手的自定义 `Inspect` IK 分支，枪械仍通过最终相机握点校验应用一次动态缩放和偏移，并在相机结束后恢复。离线交互回归额外检查双手枪检视走 `Firearm`，近战和投掷仍保持专用动作。

## 0.9.0 P5.13 第一人称手网格绑定隔离

`FirstPersonHands.Binding` 在私有渲染 Mesh 上更新 bindposes，不再修改宿主共享 Mesh 的矩阵数组。手部回归增加源 Mesh bindposes 快照，经过 120 次手指、手掌和角色池重绑更新后必须保持逐项一致。该阶段同时保留 0 B 稳定更新要求，并继续检查 PMX_Rest 权重和释放回滚。

## 0.9.0 P5.14 动态装备适配失败恢复

`WorkshopFit.Equipment` 遇到换装或加载页的临时不完整 SlotView 时只进入安全回退，并以 250ms 起步、4s 封顶的退避重新尝试 `WearableFit` 和绑定集合。恢复后会重新采集装备、重建轮廓和挂件绑定，手持物最终握点路径独立保留。客户端回归保持通过，实机仍需观察角色池快速换装和加载页交接。

## 0.9.0 P5.15 动态装备可见性恢复

`WearableBinding` 的非蒙皮代理记录接管前的隐藏状态，`After`、`Restore` 和 `Dispose` 只恢复自己设置的临时标记。已有装备、枪械和相机恢复测试保持通过，新增静态检查确认代理不会将外部隐藏的渲染器强制打开。

## 0.9.0 P5.17 角色资源就绪状态机

5.0 客户端现在为每个角色资源维护 `Loading`、`Bound`、`Ready`、`Failed` 和 `Retired` 状态。已通过资源校验的宿主在异步 AssetBundle 完成前只对当前目标相机临时设置 `forceRenderingOff`，相机回调结束立即恢复原值。这样原版骨骼不会在等待自定义资源时先绘制一帧，加载失败也不会留下隐藏状态。

资源清单时间戳或角色 ID 变化时，旧角色实例会先释放再创建新实例，旧异步请求不能继续覆盖新状态。异步加载超过 15 秒会进入失败状态并释放等待集合。`RoleReadiness` 状态转换由 IL2CPP 生命周期测试覆盖，Daniya 和 Perlica 的 Unity 6 交互矩阵继续通过。真实 EFT 首帧仍需在游戏日志和画面中复核。
