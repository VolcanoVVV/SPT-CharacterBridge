# 4.1 客户端工坊逐项核对

范围为 `4.1-legacy`（fd2d39a）客户端源码与本地 4.1 配置中出现的通用键、佩丽卡和达妮娅专属键。仅记录键名，不含玩家设置、路径或档案。共 424 条，按共同入口归组。其他角色专属键及只在特定扩展加载后生成的控件另验。用户已确认旧一次构建的账号选择、自定义和总览能显示 Portrait，本表的新增行为仍需新构建实机核验。

## 判读

- **菜单** 98 条，能定位到菜单执行路径。**条件** 261 条，需要对应材质、装备、表情、动作或动态骨等输入。这两类均未逐项实机验收。
- **场景** 54 条，当前菜单没有相应输入或维持预览专用策略。保留绑定不代表已在战局生效。
- **待接** 0 条。**历史** 9 条，旧配置留存项，其中 8 项使用旧名称迁移，另 1 项在 4.1-legacy 中已无同名绑定。**暂缓** 2 条，Fika 不在本轮。
- 134 个启动时通用绑定由 [WorkshopParity.cs](SDK/Tests/IL2CPP/WorkshopParity.cs) 检查。其余项包含窗口首次创建时注册的参数、角色动态参数、启用开关和待处理项。该测试只检查注册。控件的联动和渲染结果另见[验证步骤](VERIFY.md)。
- 代码入口按 [Client](SDK/Client)、[IL2CPP](SDK/Client/IL2CPP)、[Diagnostics](SDK/Client/Diagnostics) 和 [Runtime](SDK/Unity/Assets/Runtime) 下的文件名或类型标识。表中提到 4.1 的入口仅供追溯。

## P5.2 分工与复核

运行 `SDK/Tools/TestWorkshopIndex.ps1 -LegacyConfig <4.1 配置> -CurrentConfig <5.0 配置>` 核对索引。只报告分组计数，SameKey 仅反映配置文件是否出现同名键。额外角色、不同年代的历史配置可能导致基线不匹配。托管绑定测试与 Unity 行为测试分开执行。旧版未加载 Dance 时不会提供舞蹈专用选项。

| 负责阶段 | 待接键数 | 验证条件 |
| --- | ---: | --- |
| P5.4 | 0 | 手臂倍率、双脚地形和身体模式已接入，游戏验收范围见 VERIFY.md |
| P5.5 | 0 | 主相机和瞄具的传感器状态、风向、移动与降水已接入，实机设备和天气另验 |
| P5.6 | 0 | 台词、游戏语音、离线按键、幅度及灵敏度已接入，实际音频来源和释放另验 |
| P5.7 | 0 | 动作开关、预览、音频、镜头、注视、装备隐藏、两名角色的表情模式与混合、手臂避让，需要可选动作模块 |

P5.7 的 19 项随 Dance 加载和角色能力注册。远端距离衰减已有音频消费者和曲线测试，本地独舞距离恒为零，等待联机后实测多人距离。外部插件适配见 [Compatibility](SDK/Client/Compatibility/README.md)。

## P5.8 复核范围

表中 98 个菜单键、261 个条件键和 54 个场景键合计 413 项。数字表示源码已经接入的选项范围。按键注册、离线行为和实机表现分别验收。旧版菜单或装备插件提供的额外入口等待 5.0 版本，当前只通过兼容目录接入。旧配置的五个描边键按角色标签迁移，佩丽卡三个键依赖角色包的 legacySection 声明。已有新键时优先使用新键。

## 回归

1. 完整角色首次显示。旧插件还监听身体蒙皮更新与预览加载完成。5.0 补回这些入口，并在相机裁剪前检查装配状态。未完成的整身模型只在本次相机绘制时暂时隐藏，渲染结束还原。已完成的模型立即对齐，不等低频重试。单件与图标仍允许单独渲染。验收要包括首次进入、换装、退回重开和原版角色。
2. 枪模动态缩放。沿 4.1 的 `PresentationLayer` 路径，用预览动画器当前武器类型和胸前挂点识别手持物。按臂展调整手持物和背负长枪，保留枪套尺寸。旧实例或挂点失效后不写回新实例。总览中持长枪操作 0 → 1 → 2.5 → 1 → 0，松手后看 `Workshop grip` 日志和画面，同时检查双手跟随与归零。达妮娅通用适配的臂展比例约 0.776，安装本地扩展后按手掌校准为 0.720，变化比佩丽卡的 0.960 明显。没有手持枪的相机不能证明手持缩放。
3. 区分渲染与绑定。Unity 6 回归检查首个相机回调、枪模真实 Transform、物理步进、延迟渲染镜片像素及恢复。实机还需验证 EFT 回调时序和武器识别。Ctrl+F6 打开光照面板，Ctrl+F7 临时对比，Ctrl+F8 开始或取消性能对照，Ctrl+F9 查看角色包，Ctrl+F10 查看骨骼与物理。默认均使用左 Ctrl，允许重绑。

## 角色输入

维护者已实测达妮娅总览，确认骨架闪现和枪模缩放两项回归均已消失。该次为通用适配，首次记录的总览相机有一个展示实例，无原版宿主绘制。滑杆从 1.00 到 1.54 时，实际缩放从 0.776 到 0.654。本地扩展另验。六项物理参数已分别验证最小值、最大值和重置对求解器字段的影响。

以 Unity 生成的角色 bundle 清单为准。佩丽卡通用配方不含这些专属参数。重新制作的 V8 试点包包含 28 个材质通道和 1 个眼动控制，三个历史名称通过 `legacySection` 首次迁移。达妮娅基础包的 `ArtSettings.json` 含 46 个材质通道和 1 个眼动控制。4.1 鸣潮精修版保留全部 47 项并增加 `wave25Mix`，另有 21 个 Performance 参数。两名角色的材质实例和动作参数分别通过 Unity 与客户端极值、复位验证，仍需实机核对画面。

复验精修版时，将 [Unity 6 构建命令](VERIFY.md) 中达妮娅的输入切换到可信的 `../Characters/Daniya-Wave2` 工程，保留 `-LegacyRest -HandRoute rest`。检查成品导出的 48 项定义，再运行 `TestUnity6Interactions.ps1 -Workspaces $p,$d -VerifyInputs -ManagedCloth -WithRoles`。核对 `WORKSHOP WAVE25` 的 15 个槽、画面变化和复位误差，检查同目录下的 `Daniya-Wave25Min.png` 和 `Daniya-Wave25Max.png`。仅有基础配方时不显示这个控件，也不会生成这组证据。

## 配置索引

| 分组 | 键 | 状态 | 生效入口或缺口 |
| --- | --- | --- | --- |
| 场景切换 | `多光源响应`、`过渡时间`、`兼容旧角色`、`三场景光照`、`屋顶遮光` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| 动作 | `第三人称枪模缩放` | 菜单 | WorkshopFit.Pose → WeaponType / FindHeld → PreviewGrip → UpdateInteraction，战局通过 PlayerHands，背负走 WorkshopCarry |
| 动作 | `第一人称手臂放大` | 场景 | PreviewStage → HandBindings → ArmSkin.Set，要求本机第一人称手部 |
| 动作 | `发丝迎风` | 条件 | PortraitRoleSettings.ApplyMotion → SecondaryMotion.HairDrag，需有动态骨与运动输入 |
| 动作 | `切换舞步`、`原版与兼容骨架` | 条件 | WheelController.Block / WheelTick → ChooseAction → HostActions.StartHost 或 OverviewMotion.Animate |
| 动作 | `身体惯性` | 条件 | PortraitRoleSettings.ApplyMotion → SecondaryMotion.BodyGain，需有动态骨与运动输入 |
| 动作 | `手部高度适配` | 菜单 | WorkshopFit.Pose / PlayerHands.PlayerPose → Rig.UpdateInteraction / UpdateRelaxedPose |
| 动作 | `双脚地形适配` | 场景 | OverviewMotion.Plant → Presentation.PlantFeet，要求地面探测和可见模型 |
| 动作 | `眨眼回弹` | 菜单 | PortraitConfiguration → OverviewGaze.Step → recoil |
| 动作仓库 | `白模缩略图`、`悬停预览` | 条件 | LibraryPreview.UpdateActionPreview → ActionPreview.Step / Capture，需编辑模式和预览资源 |
| 动作镜头 | `第三人称舞蹈沿用游戏镜头`、`视角过渡时长（秒）`、`跳舞朝向` | 条件 | DanceSession.DanceTick / StageDanceView → DanceOrbit.Stage，BridgeDriver 在帧尾还原 |
| 动作视线 | `跟随速度`、`开始转头的夹角（度）`、`启用镜头注视`、`所有场景看向摄像机`、`头部跟随强度`、`眼球跟随强度`、`主界面待机注视`、`最大转头角度（度）` | 菜单 | PortraitConfiguration.Gaze → OverviewGaze.Step / Observed，含预览待机、全场景和可选动作策略 |
| 动作视线 | `佩丽卡眼神微动强度` | 历史 | V8 legacySection → Role.Perlica.motion → OverviewMotion.EyeMotion |
| 动作视线 | `跳舞时看向摄像机`、`战局舞蹈注视`、`主界面舞蹈注视` | 条件 | IPerformance.Gaze → OverviewMotion.Animate → OverviewGaze.Step，受总注视策略控制 |
| 动作音频 | `静音距离 (米)`、`开始衰减距离 (米)`、`音量 (%)` | 条件 | PartyTick → Sound → DanceTime.Gain / LoopVoice.Sync，距离衰减需要远端动作输入 |
| 环境光照 | `场景融合`、`脚底接触`、`局部灯光` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| 环境光照 | `跟随夜视与热成像` | 场景 | OverviewRuntime.PlayerCamera → SceneWeather.Mode → PreparePlayer，夜视提前合成，热成像写入 G-buffer |
| 环境响应 | `积雪强度`、`角色雾化`、`远景起点`、`远景响应`、`远景终点` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| 角色切换 | `使用 ImprovedCustomizationUI 服务端换头` | 历史 | 在 4.1-legacy 客户端未找到同名绑定，当前换装走 WorkshopRuntime.Queue |
| 界面 | `工坊横向位置` | 菜单 | StudioPanel.anchorX → Open |
| 界面 | `工坊快捷键` | 菜单 | StudioPanel.BindStudio → WorkshopRuntime.Tick → Open / Close |
| 界面 | `工坊外操作` | 菜单 | StudioPanel → WorkshopInput.OwnsPointer |
| 界面 | `工坊纵向位置` | 菜单 | StudioPanel.anchorY → Open |
| 界面 | `面板不透明度` | 菜单 | StudioPanel.BindStudio → Draw |
| 界面 | `面板缩放` | 菜单 | StudioPanel.zoom → Draw |
| 界面 | `切换板块保留搜索` | 菜单 | StudioPanel.keepSearch → SelectPage |
| 联机跟跳 | `跟跳按键`、`邀请距离 (米)` | 暂缓 | Fika 联机邀请与同步 |
| 日间室外 | `日间轮廓光`、`日照倍率`、`室外曝光`、`天光倍率` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| 身体适配 | `模式` | 场景 | PlayerSizing.TickBody / RenderLift，完整身体需本地碰撞区、头部、武器及位移控制器通过检查 |
| 室内与夜间 | `暗部反射`、`暗处曝光`、`暗处最低可见度`、`灯光倍率` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| 外轮廓 | `发束与折线`、`混合强度`、`宽度`、`色块分界`、`受光淡化`、`线条抗锯齿`、`颜色`、`颜色模式`、`折线宽度` | 菜单 | PortraitConfiguration → PortraitStyle.Apply → Portrait，依赖材质通道 |
| 渲染 | `安魂曲描边宽度`、`枫糖描边宽度`、`乌拉拉描边宽度`、`星姐描边宽度`、`伊冯描边宽度` | 历史 | RoleBindings.Migrate → Outline.<角色 ID>.width，要求标签匹配且角色声明 outline |
| 渲染 | `佩丽卡虹膜凹陷`、`佩丽卡金瞳纵深` | 历史 | V8 legacySection → Role.Perlica.iris / pupil → Portrait.SetControl |
| 渲染 | `分材质描边宽度`、`角色自阴影`、`近景描边倍率`、`刘海透眼强度`、`刘海阴影清晰度`、`描边渐细起点`、`描边渐细终点`、`描边随距离变化`、`远景描边倍率`、`自阴影精度`、`自阴影柔和度` | 菜单 | PortraitConfiguration → PortraitStyle.Apply → Portrait，依赖材质通道 |
| 渲染 | `平滑眼镜镜片` | 条件 | OverviewLenses.SubmitLenses → LensPass.Stage / Submit / End，限延迟渲染及匹配材质 |
| 渲染 | `雨滴随风偏转`、`雨滴随移动偏转` | 场景 | WorldEnvironment.Refresh → PreviewStage.EnvironmentStep → RainMotion，输入为降雨风速和玩家位置变化 |
| 优化 | `角色距离分级` | 场景 | PortraitStyle.lod → Portrait.DistanceLod 与 OverviewMotion.AdvanceDetail，控制次级物理、接触和装备更新，菜单与本人保留全精度 |
| 优化 | `角色碰撞精度` | 条件 | PortraitRoleSettings.ApplyMotion → SecondaryMotion.CollisionQuality / WorkshopFit |
| 优化 | `局部合成` | 菜单 | OverviewRuntime.Before → Batch.LocalComposite → PortraitInput，需共享合成 |
| 优化 | `暂停不可见模型的二次运动` | 场景 | OverviewMotion.Tick 对 rig.Preview 保持物理更新 |
| 优化 | `Portrait 2.0` | 菜单 | OverviewRuntime.Before → PortraitPass → PreviewStage.Draw，共享异常时同帧改独立绘制 |
| 语音口型 | `角色台词`、`口型幅度`、`离线口型按键`、`声音灵敏度`、`游戏语音` | 场景 | PlayerSpeech → SceneSpeech → SpeechPose，要求可见的玩家角色、有效嘴型与独立语音源 |
| 预览摄影棚 | `边缘光`、`柔光补偿`、`预览曝光`、`主光水平角`、`主光塑形`、`主光仰角`、`自阴影倍率` | 菜单 | PortraitConfiguration → PortraitStyle.Apply → 预览光照 |
| 诊断 | `对照测试`、`对照项目`、`每轮采样秒数` | 菜单 | DiagnosticTick → FrameBench → UsePortrait2 / UseLocal → ExportBenchmark |
| 诊断 | `骨骼与物理调试` | 菜单 | PreviewStage.Snapshots → FoundationTick → FoundationGUI |
| 诊断 | `光照对比按键`、`光照面板按键`、`显示光照面板` | 菜单 | LightingPanel → Portrait.ObserveLight / CompareV2 |
| 诊断 | `角色包兼容报告` | 菜单 | OverviewRuntime.Role → CompatibilityRecord → CompatibilityGUI |
| 诊断 | `显示帧时间` | 菜单 | ObserveCamera / ObserveLens → DiagnosticOverlay |
| 装备适配 | `前后厚度`、`躯干轮廓修正`、`上下高度`、`识别独立腰腿挂件`、`胸挂叠穿留量`、`自动适配穿戴装备`、`左右宽度` | 菜单 | WorkshopFit → WearableFit / WorkshopCarry，依赖匹配装备槽 |
| 装备适配 | `跳舞时隐藏枪械装备` | 条件 | Presentation.BodyAction → WorkshopFit.Before → WorkshopCarry.ShowCarried，含淡出 |
| 装备适配 | `装备幻化` | 菜单 | WorkshopEquipment → OutfitPolicy.Hidden → GearVisibility.Hide / Restore，战局仅本机角色走 WorkshopFit.Skip |
| 装备显示 | `一键隐藏装备`、`隐藏背包`、`隐藏背负副武器`、`隐藏背负主武器`、`隐藏臂带`、`隐藏耳机`、`隐藏护甲`、`隐藏口袋与狗牌`、`隐藏面罩`、`隐藏手枪与刀鞘`、`隐藏头盔`、`隐藏胸挂`、`隐藏眼镜` | 菜单 | WorkshopEquipment → OutfitPolicy.Hidden → GearVisibility.Hide / Restore，战局仅本机角色走 WorkshopFit.Skip |
| 装备渲染 | `暗部补光`、`材质细节`、`穿戴装备`、`第三人称与预览`、`环境色影响`、`金属高光`、`轮廓光`、`每相机绘制上限`、`描边宽度`、`描边强度`、`配色融合`、`手持与背负武器`、`效果混合`、`渲染模式`、`游戏风格`、`装备亮度`、`自动配色` | 菜单 | GearRendering.GearOptions / WorkshopShading.Shade → GearPass |
| 装备渲染 | `第一人称武器`、`最远距离` | 场景 | WorkshopShading.ShadeHands / Shade，前者按本机手部处理，后者按三维距离淡出 |
| 装备渲染 | `装备渲染诊断` | 菜单 | WorkshopShading.CommitShading → 日志 |
| Body.Daniya | `Size` | 菜单 | RoleBindings.Size → PreviewStage.Resize，停止拖动后应用 |
| Body.Perlica | `Size` | 菜单 | RoleBindings.Size → PreviewStage.Resize，停止拖动后应用 |
| Equipment.Daniya | `armor`、`arms`、`clearance`、`compress`、`conform`、`damping`、`earLift`、`earWidth`、`faceForward`、`glassesForward`、`glassesLift`、`glassesWidth`、`helmetDepth`、`helmetForward`、`helmetHeight`、`helmetLift`、`helmetWidth`、`mask`、`stack`、`tilt`、`vest` | 条件 | Tuning.equipment → WorkshopFit / WearableFit，需装备与对应槽位 |
| Equipment.Perlica | `armor`、`arms`、`clearance`、`compress`、`conform`、`damping`、`earLift`、`earWidth`、`faceForward`、`glassesForward`、`glassesLift`、`glassesWidth`、`helmetDepth`、`helmetForward`、`helmetHeight`、`helmetLift`、`helmetWidth`、`mask`、`stack`、`tilt`、`vest` | 条件 | Tuning.equipment → WorkshopFit / WearableFit，需装备与对应槽位 |
| Face.Daniya | `animation`、`mode` | 条件 | FaceControls.PrepareFace → Presentation.Animate → FaceMix / PmxPlayer.Step |
| Face.Daniya | `browDown`、`browFirm`、`browJoy`、`browMad`、`browSad`、`browUp`、`closeL`、`closeR`、`enabled`、`grin`、`halfEye`、`lift`、`lower`、`lowerL`、`lowerR`、`narrow`、`open`、`pupilSize`、`raiseL`、`raiseR`、`sharpEye`、`softEye`、`tongue`、`wide`、`wideEye` | 条件 | FaceControls.SyncFace / PrepareFace → Presentation，需表情通道 |
| Face.Perlica | `animation`、`mode` | 条件 | FaceControls.PrepareFace → Presentation.Animate → FaceMix / PmxPlayer.Step |
| Face.Perlica | `closeL`、`closeR`、`enabled`、`lowerL`、`lowerR`、`open`、`raiseL`、`raiseR` | 条件 | FaceControls.SyncFace / PrepareFace → Presentation，需表情通道 |
| Gaze.Daniya | `intervalMax`、`intervalMin` | 条件 | FaceControls → PrepareFace → Presentation，需微表情 |
| General | `Enabled` | 菜单 | ClientSession.Tick → Suspend / OverviewRuntime |
| Hands.Daniya | `blend`、`depth`、`fingers`、`palm`、`thumb` | 条件 | Tuning.hands → Rig.UpdateInteraction，需持物或对应手姿 |
| Hands.Daniya | `cuff`、`fp` | 场景 | HandControls → HandBindings → ArmSkin / FirstPersonHands，需可读手部 |
| Hands.Daniya | `debug` | 场景 | ContactMarkers.DrawContacts，第三人称持物或第一人称具有掌心采样点的绑定，依赖游戏 GL |
| Hands.Perlica | `blend`、`depth`、`fingers`、`palm`、`thumb` | 条件 | Tuning.hands → Rig.UpdateInteraction，需持物或对应手姿 |
| Hands.Perlica | `cuff`、`fp` | 场景 | HandControls → HandBindings → ArmSkin / FirstPersonHands，需可读手部 |
| Hands.Perlica | `debug` | 场景 | ContactMarkers.DrawContacts，第三人称持物或第一人称具有掌心采样点的绑定，依赖游戏 GL |
| Lighting 3.0 | `画面测光`、`间接光权重`、`自适应光照`、`自适应强度` | 场景 | WorldEnvironment 与 PortraitStyle → BindWeather，需兼容材质，冬季降雪按表面积累 |
| Optics.Daniya | `arc`、`bend`、`blur`、`catchlight`、`cornea`、`cover`、`depth`、`enabled`、`eyeShadowOpacity`、`guard`、`irisChroma`、`irisGain`、`irisShade`、`lash`、`offset`、`reaction`、`shade`、`shadowColor`、`shadowMode`、`shadowTint`、`socket`、`sphere`、`tear`、`whiteChroma`、`whiteGain`、`whiteShade` | 条件 | OpticsConfiguration → OverviewOptics.Prepare / Apply → EyeDriver，需眼部通道 |
| Optics.Daniya | `fatigue`、`focus`、`hit`、`sprint` | 场景 | OpticsConfiguration → PlayerEyes → OverviewOptics → EyeResponse。Unity 以合成信号验证，仍需真实角色宿主与游戏事件实测 |
| Optics.Perlica | `arc`、`blur`、`cover`、`enabled`、`eyeShadowOpacity`、`guard`、`irisShade`、`lash`、`offset`、`reaction`、`shade`、`shadowColor`、`shadowMode`、`shadowTint`、`socket`、`sphere`、`tear`、`whiteShade` | 条件 | OpticsConfiguration → OverviewOptics.Prepare / Apply → EyeDriver，需眼部通道 |
| Optics.Perlica | `fatigue`、`focus`、`hit`、`sprint` | 场景 | OpticsConfiguration → PlayerEyes → OverviewOptics → EyeResponse。Unity 以合成信号验证，仍需真实角色宿主与游戏事件实测 |
| Performance.Daniya | `anger`、`blush`、`breath`、`doubt`、`fade`、`heart`、`index`、`joy`、`laugh`、`motion`、`pace`、`pupil`、`sad`、`squint`、`star`、`stare`、`surface`、`surprise`、`talk`、`weight`、`wink` | 条件 | RoleBindings.Sync → PmxPerformance.Set → OverviewMotion.Tick → PmxPlayer.Step，依赖对应表情或动作 |
| Physics.Daniya | `compression`、`pressSpeed`、`releaseSpeed` | 条件 | RoleBindings.ApplyContact → UpperContactProfile，需有效接触网格 |
| Physics.Daniya | `deflect` | 条件 | PortraitRoleSettings.ApplyContact → UpperContactSolver，Presentation.contactDance 驱动 |
| Physics.Daniya | `drag`、`flex`、`gem`、`link`、`swing`、`wind` | 条件 | RoleBindings.SyncModule → DaniyaModule.SetParameter → DaniyaPendant / DaniyaDrape，需本地插件 |
| Role.Daniya | `altitude`、`artInkCloth`、`artInkFace`、`artInkHair`、`artInkMetal`、`artInkSkin`、`artInkTrim`、`azimuth`、`bias`、`cheek`、`dayPreview`、`dayTone`、`direct`、`fringe`、`irisDepth`、`lash`、`menuIris`、`menuSkin`、`micro`、`napContact`、`napLock`、`napScatter`、`napShade`、`nose`、`referenceFill`、`satinBlue`、`shape`、`skinBody`、`skinFace`、`skinForm`、`soft`、`sunRim`、`triangle`、`veilAngle`、`veilBrow`、`veilDensity`、`veilFeather`、`veilGlint`、`veilIris`、`veilLash`、`veilRetention`、`veilStrength`、`veilWhite`、`waveCool`、`waveDepth`、`waveMix`、`waveValue` | 条件 | RoleBindings.Sync → RoleControl.Apply → 对应材质槽或角色参数 |
| Role.Daniya | `wave25Mix` | 条件 | 鸣潮精修版专属，RoleBindings.Sync → Portrait.SetControl → _CB25Art.w。与旧版 waveMix 独立 |
| Role.Perlica | `density`、`densityRain`、`direction`、`ef20`、`ef21`、`ef23`、`ef3Eye`、`ef3Face`、`ef3Hair`、`ef5Eye1`、`ef5Face1`、`ef5Strand3`、`ef5Surface0`、`ef8Body`、`ef8Eye`、`ef8Face`、`ef8Hair`、`gloss`、`glossRain`、`iris`、`lengthRain`、`motion`、`pupil`、`rainFloor`、`roughness`、`stretch`、`surfaceMix`、`transmission`、`weave` | 条件 | V8 包 RoleBindings.Sync → Portrait.SetControl，motion → OverviewMotion.EyeMotion |
