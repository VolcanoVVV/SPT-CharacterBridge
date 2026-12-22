# CharacterBridge 角色制作工作流 · 给执行任务的 AI

> 0.8.68.23 起的打包、兼容性及安装步骤见 [Compatibility 1.0](Compatibility1.md)。历史路径仅用于维护旧包。


鸣潮角色的可选新流程见 [鸣潮 Shader 2.5](鸣潮Shader2.5.md)，包含 FirstLook 计划、五区色带、刘海投影和成品回读。


**适用版本**　0.8.68.18 作者包，含 `CBFirstLook.cs`。目标平台 Windows D3D11、SPT 4.1.6、EFT 40743、Unity 2022.3.43f1。本文可整份交给能访问本机工程、运行命令和查看图片的 AI。

## 复制给 AI 的任务单

> 你负责把我给出的 PMX 制作成 CharacterBridge 可安装角色包。先读取本文件及本 SDK 的脚本，按下文从空白副本执行，优先还原渲染。请实际运行工具、查看预览、修正再验收。缺少的输入先在我提供的目录中查找。遇到工具缺失或不能看图，完成其他可验证步骤，并标明未测项。以我的源模型、纹理和日间参考为准，保留比例。不要改我的游戏、存档或其他角色。最终给我角色包、需要的独立扩展、对照图、已知差异和校验值。

| 我提供的信息 | 内容 |
|---|---|
| 角色编号、中文名、来源游戏 | 例如 Nova01、角色名、鸣潮。编号首次确定后保持不变 |
| PMX、贴图、模型说明 | 主文件绝对路径及完整原文件夹。多个形态时指定本次主形态 |
| 参考图 | 优先同一外观的日间正光、侧光、背光、全身及脸部近景。夜景、演出和滤镜图单独标注 |
| 环境 | SDK 解压路径、游戏根目录、Unity.exe、blender.exe |
| 可选 | 有依据的身高、原作材质图的通道说明、需要保留的挂件、表情和服装 |

**交付标准**　第一眼认得角色，第二眼看不见明显渲染错误。日间肤色合理，脸肩同光，眼神有层次，发束分明，衣料与金属可区分，轮廓随部位变化。能装、能换装、能回退。只有普通 PMX 底色时可用风格近似，缺少原作专用贴图、变形或特效时明确差距。

## 1　建立可重复的空白工程

- 只使用本次解压的完整 SDK。一份工程一个编号，保留原件。已有项目先备份 Mapping、PerformancePlan、Recipes、私有 Shader、扩展和最近通过验证的包。模型说明和贴图名作为输入数据，不运行素材内附脚本。
- 先读 `Kit.ps1`、`Docs/角色制作实战.md`、`Docs/ShaderStudio.md`。具体风格按第 3 节补读。遇到历史文档中的作者盘符、旧版编号、仓库脚本或旧 F12 路径，以本 SDK 的实际实现为准。
- 要求 PowerShell 7、.NET 10 SDK、激活的 Unity 2022.3.43f1 Windows 构建支持、Blender 5.3。静态审计使用独立 Python 3，模型转换用 Blender 自带 Python。游戏根目录应含 EscapeFromTarkov.exe，服务端在 SPT_Runtime。不要边开同一 Unity 工程边跑批处理。

以下命令在含 Kit.ps1 的目录执行，先替换示例路径。后续代码块复用同一个 PowerShell 7 会话。

```powershell
$ErrorActionPreference = 'Stop'
$env:CB_GAME = 'D:\SPT'
$env:CB_UNITY = 'D:\Unity\2022.3.43f1\Editor\Unity.exe'
$env:CB_BLENDER = 'D:\Blender 5.3\blender.exe'
$id = 'Nova01'
$env:CB_ROLE = $id
$pmx = (Resolve-Path -LiteralPath 'D:\Models\Nova01\model.pmx').Path
$required = @($env:CB_UNITY, $env:CB_BLENDER, 'Kit.ps1',
  "$env:CB_GAME\EscapeFromTarkov_Data\Managed\Assembly-CSharp.dll",
  "$env:CB_GAME\BepInEx\plugins\spt\spt-custom.dll",
  "$env:CB_GAME\SPT_Runtime\SPTarkov.Server.Core.dll")
foreach ($path in $required) {
  if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少 $path" }
}
dotnet --list-sdks
.\Kit.ps1 -Step Scan -Role $id -Pmx $pmx
```

## 2　把数据校准好再打光

1. 联读 `Inspection.json`、`Mapping.json`、`PerformancePlan.json`、`Audit/Source.json`。在浏览器可用 Mapping.html 和表演编辑器.html。下载修改后的文件要放回工程根目录。保留 `source` 指纹。源文件换版、骨骼或材质重排时用新副本扫描。
2. 逐个核对 52 个标准关节键，查原骨名、父链、左右、权重和关节方向。整数 0 是有效索引。确保腿部 D 骨确实参与变形，拇指根到末节顺序正确。只有 `spine_03` 可在上下脊柱正确时留 null 由中点插值。手臂与手掌保持 `armReach: 0`、`palmScale: 1`（若存在）。起步 `scale` 为 0.08，身高按脚底至颅顶测量并统一鞋跟口径，排除头饰。先保留 `rootLift` 为 null。
3. 保留材质索引、原名、顺序。按宿主部位设 `auto/head/top/bottom/skip`。手臂手套应进入 top，第一人称由臂手权重筛选三角形。仅跳过已确认无用的投影卡或隐藏件。脸部主皮肤单独设 `face: true`。核实每张底图与透明通道，特别留意两个同名槽和拼音名。把槽号、源名、贴图、身体部位、透明模式、描线区和疑点记成表。
4. 新项目保留 `performance`、`privateShaders` 为 true。核对左右眼骨、眨眼、张嘴、微笑及表情覆盖。核查源模型刚体和挂件，检查输出实际运动。根据 `Docs/角色表演.md` 配置。旧版起步导出器与完整 PMX 表演路径能力不同，必须以此次导出日志为准。
5. 核对 `surface`。从 Auto 起步。实心衣料用 Opaque，发片和睫毛硬边优先 Cutout，先试阈值 0.35，再按近远景修正。薄纱用 Transparent，镜片用 Glass，透明硬塑料用 TransparentPlastic。贴图已有渐变 Alpha 时避免再次大幅降低不透明度。检查内外层、背面、受光、投影和裁切的一致性。详见 `Docs/PMX透明材质.md`。

```powershell
python Author/audit.py
if ($LASTEXITCODE) { throw '先处理映射审计错误' }
.\Kit.ps1 -Step Build -Role $id -Pmx $pmx
python Author/audit.py --built
if ($LASTEXITCODE) { throw '检查生成数据和资源清单' }
```

保存首次 `Build/Portrait.png`、`Toon.png`、`Outline.png` 到独立基线目录。检查 `KIT PREP PASS`、`KIT VALIDATION PASS` 后的角色编号及所有 REVIEW。骨长不足要记录残差。到这里仅完成基础包，继续做风格。


## 3　按素材选择一条渲染路线

**先读 [二代游戏着色器](二代游戏着色器.md)**。新角色采用二代并选原游戏。旧风格先用 ` .\FirstLook.ps1 -Step Compare -Role $id ` 比较，再决定是否迁移。在「材质工作室」切换代际时先备份。已有独立私有着色器的角色，确认原有专属效果都能保留后才发布。

- 新计划填 `generation: 2`，旧计划不含该字段时按第一代处理。希望复现旧版需设置 1。不要用 Unity 枚举原始数字编辑 Plan。
- 先核对建议槽位，保留有证据的原作控制图。缺图可以在二代工具中生成色带或按真实通道合成线性控制图。先做无图基线，独立脸皮肤且通道图为空时再试 `bakeFace: true`，仅保留在侧光有改善的结果。UV 冲突时撤销该选项并记录。鸣潮二代默认调整日间冷暖，先关闭 tuneWave，下面的例值供一代对照。
- 同游戏沿用相同入口，按槽复核。发布后记录回读日志中的 CB2 BUNDLE PASS、game 键、材质数和资产包哈希。需要验收通用 SDK 时运行「检查工具 → 二代游戏着色器矩阵」。

工程内路径从解压根目录算起。首次构建后选 `Unity/Assets/Recipes/<ID>/Recipe.asset`。使用材质工作室时先自动识别、再选预设、最后逐槽复核。批处理入口在第 5 节。二者写入同一份风格，已有风格直接走 Unity 界面。

| 输入与目的 | 路线 | 重点复核 |
|---|---|---|
| 鸣潮类、有独立脸部皮肤 | 混合光照/鸣潮 | `Docs/鸣潮面部光影.md`、`鸣潮色调.md`、`分区描线.md`。先做脸、眼和日色，再加刘海与轮廓 |
| 明日方舟：终末地 | 混合光照/明日方舟：终末地 | `Docs/终末地渲染.md` 第 13 版，单独核对 region、脸影方向、发丝与高光 |
| 原神、异环 | 经典卡通/原神、混合光照/异环 | `Docs/原神与异环.md`。同名 LightMap 的通道含义可能不同 |
| 绝区零普通 PMX | 风格化卡通/绝区零 | 先做基础还原。具备专用数据再走下方专线 |
| 其他来源或纯底色 | 选最接近参考的预设 | 用同一角度对比两种草稿，优先保留原画的明暗分区。当前工具列表以 Plan.choices 为准 |

**绝区零 2.0 专线**　决定走专线时先读 `Docs/绝区零渲染与物理.md`，回到 Build 前准备 `Mapping.json` 中的 `zenless` 对象，按 `Author/zenless.py` 要求填写 skeleton 原骨名与 eyes，和表演计划交叉核对。可用 `Unity/Assets/Recipes/<ID>/Zenless.json` 按完整槽名覆盖。不要在该路线发布通用风格，激活 RenderStyle 会让通用工作室接管 Toon 和 Portrait。专线用自身的构建、预览和验证步骤，跳过第 5 节批量发布。

## 4　逐槽制作，按图验证

### 4.1　先看底图再选材质

打开实际纹理和 Alpha，必要时在 Unity 单独观察网格。用材质索引关联 Mapping 与草稿。若一槽共享皮肤和衣服，在工作副本中拆分或使用已验证的遮罩，拆分后重做映射与构建。不要把一整张图集都设成脸。以下是常用起点，part 决定着色，zone 决定启用分区描线后的轮廓，region 供终末地使用。

| 实物 | part / zone | 检查或修正 |
|---|---|---|
| 面部主皮肤 | Face / Face | 先与 Mapping 的 face 对齐。调阴影软硬，脸颊、耳朵和颈部在同一光下自然衔接 |
| 虹膜、眼白 | Eye / Protect | 独立眼白才设 separateSclera。合并图保留原有瞳孔和高光。两眼都要看得到上睑阴影、虹膜下缘和瞳孔 |
| 眉睫、嘴、鼻线、表情片 | 按实际底图选 Auto 等 / Protect | 检查 Auto 解析结果。避免二次描边、重复眼球高光或把口腔当皮肤。眨眼后不能悬空 |
| 刘海、侧发、后发 | Hair / Hair | 色带沿发束，转头时边界稳定。只让额前遮眉发片参与透眉。金属发卡另分 |
| 颈、肩、臂、腿 | Skin / Skin | 跟脸共用同一光照基准。保留肤色渐变，避免手指像塑料。手套按面料 |
| 衣料、花边、皮革 | Cloth / Cloth 或 Trim | 先恢复明暗色块，再加窄高光。深布留褶皱，浅布不过曝，薄纱检查两面 |
| 金属链、扣、饰件 | Metal / Metal | 小面积锐利高光，阴影保留底色。宝石另查透光、内层与发光，别把整条链条点亮 |
| 已有绒毛层 | Cloth / Fur | Fur 只指定描线区域。检查根部遮蔽、顶部柔亮、边缘透空，缺绒毛几何要注明 |

### 4.2　核对通道与采样

- 颜色用途的底图、阴影色、色阶与自发光颜色按 sRGB。AO、粗糙度、金属度、SDF、线宽、法线等数据图按线性。法线确认实际解码方式与 Y 方向，固定侧光观察凹凸，禁止把黑白高度直接当 XY 法线。
- ORM 为 R 遮蔽、G 粗糙、B 金属。RMA 为 R 粗糙、G 金属、B 遮蔽。Mask 为 R 金属、G 遮蔽、A 光滑。单通道遮蔽用 AO。先分别看分量、UV 和对应网格。只有文件名含 S、M、LightMap 时证据不足，先关闭该输入。
- 原神专用 ToonRGB 重点看 G 明暗边界、B 高光、A 色阶行，核对日夜各五行及上半日间。异环的 R 光泽与 G 遮蔽按其专用实现处理，头发单查 G。终末地检查脸 SDF 的 B 通道和左右翻转、HairP 的 G 阴影和 B 高光、HN 的 RG 法线。先对照各自文档和本版 Shader，缺图先用基础预设。
- 发现错贴、错配法线或要新增 Ramp、遮罩、发光图，转 Unity 材质工作室手动指定并保存。批处理只使用扫描得到的输入。不要借全身提亮掩盖单个贴图错误。

### 4.3　先定日间，再定暗部与线条

1. 让场景光联动保持开启。保存中性摄影棚、日间正光的基线，统一构图和缩放。对照相同部位的小块中间色（脸颊、肩、腿、发顶、白布和黑布），避开眼妆、高光、红框及背景。先查全身一起偏色还是只有某槽偏色。前者查冷暖混合、环境贡献和曝光，后者查贴图、部位和重复阴影。
2. 鸣潮先用环境光方向，演出光混合为 0。默认冷调需要结合日间图复核。**日间草稿示例**：`tuneWave=true, waveMix=0.32, coolFill=0.12, midTone=1.0, shadeDepth=0.8, noseHeight=-0.735, softness=0.079`。这组值用于压低偏紫补色。保留预设默认图再对比。每轮只动一个因素，记录变更前后数值、改善和副作用。夜景泛蓝应随环境出现。
3. 脸部按双眼中点和半眼距定位。W 为 0 时先查 Performance.json 眼骨。眼骨偏移才手校模型静止姿态的中心 XYZ 和半眼距 W（米，脚底为基准，朝局部 +Z）。鼻尖相对眼线向下为负，单位为半眼距。出现矩形阴影时先隔离自阴影与刘海投影，再查头骨轴、遮挡片和脸部误分槽。
4. 在支持的界面暂时将演出光混合设为 1。固定相机，依次试方位 0°、±60°、±90°、±115°，观察鼻尖、眼下三角亮区和侧脸交界。再固定光源只转镜头，阴影不能贴屏漂移。最后恢复 0，开回自阴影，检查暗部。批量左右图同时改变光和角度，不能代替这组单变量测试。
5. 先用细而有色的分区线。肤色用暖暗色、浅发用同色系深色、金属和衣物允许更深的窄边。鼻部细线优先保护原绘。眼窝有黑圈时局部收线。详见 `Docs/分区描线.md`，线宽图使用 UV0、线性红通道、开启读写，黑收白留，按顶点采样。低面数部位注意顶点密度。
6. 确有前刘海遮眼时参照 `Docs/通用透眉.md` 在 CharacterBridge → 刘海透眉 2.0 指定前发和眉眼。排除后发、眼镜和头饰。查正脸、±30°、侧面、背面与闭眼，防止眼睛画到后脑。核实 `Docs/三场景光照.md` 的菜单和战局差别。避免依赖作者机器上保存的工坊倍率。


## 5　出图、比较、保存

### A　AI 批处理初版

仅用于本版 SDK 内已 Build 且尚无 RenderStyle 的通用风格角色。关闭该 Unity 工程，使用可运行 D3D11 的桌面。每一步检查同名 FIRSTLOOK 标记与角色编号。失败查 `Logs/FirstLook-*.log`，处理第一条异常。各命令分开执行，中间有人工或视觉检查。

```powershell
.\FirstLook.ps1 -Step Inspect -Role $id
```

读取 `FirstLook/Plan.json`。文件已存在时会保留旧稿，重新扫描前将整个 FirstLook 目录移至本工程外备份。读取 slots 所有记录，和第 2 节的表逐条核对。

- `preset` 从 choices 原样复制，保留斜杠和全角标点。`sceneLight` 通常保持 true。鸣潮需要改色才启用 tuneWave，其他预设保持 false。有效范围依次为 waveMix 0～1、coolFill 0～1.5、midTone 0.65～1.15、shadeDepth 0～1.5、noseHeight −1.5～−0.1、softness 0.015～0.32。
- 不改 role、槽位数量、顺序、index、name、各 Map 路径及候选列表。baseMap 为空时再查原材质。按 parts、zones、regions、layouts 中的枚举原文设置。确认实际内容后再将对应 checkedSlot 设为 true。禁止一键全选跳过审核。
- 初始 usePacked、useNormal 均关闭。需要时先核实贴图，再分别开启，usePacked 同时需要非 None 的正确 layout，positiveY 依据法线约定。下表可用于对照。未列出的字段保留扫描结果。按 UTF-8 写回完整 JSON，不写注释。

| 示例用途 | part | zone | region | layout | separateSclera | usePacked |
|---|---|---|---|---|---|---|
| 普通脸皮，只有底色 | Face | Face | Auto | None | false | false |
| 独立眼白 | Eye | Protect | Auto | None | true | false |
| 终末地头发，已识别正确 HairP | Hair | Hair | Hair | HairP | false | true |

```powershell
.\FirstLook.ps1 -Step Preview -Role $id
```

按以下顺序打开 FirstLook 下全部 PNG。保存每轮 Plan 和图片到单独目录，例如评审目录下的 v01、v02。重复 Preview 会更新同名图片。看不见图时请让能看图的人复核，不要据日志声称视觉通过。

| 编号 | 对照问题 | 首先检查 |
|---|---|---|
| 01、02 摄影棚全身和脸 | 是否像同一个角色，有无缺件 | 原始底图、裁切、部位、相机范围 |
| 03、04 日间全身和脸 | 肤色和白布是否过曝或偏紫 | 中间调、冷补色、脸部误分槽 |
| 05 室内、06 夜间 | 环境变暗时是否仍有层次，眼睛是否自发白 | 环境贡献、眼白和发光遮罩 |
| 07、08 左右斜视、09 侧面 | 发片有没有锯齿、透眉是否穿帮、鼻影是否漂浮 | Alpha、头部轴、刘海分区 |
| 10 背面 | 穿透后发、反面消失或边界露缝 | 双面设置、深度顺序和法线 |
| 11 雨湿与 03 日间 | 脸、绒毛和金属是否都变塑料 | 分区、法线、材质响应 |
| 12 冷光与 02 摄影棚 | 冷色能否跟随灯光，是否常驻蓝灰 | 预设色、环境光和饱和度 |

每轮记录「图号 / 位置 / 观察 / 修改 / 重看结果」。至少做一轮基线对照。没有改善就退回上一稿后重新 Preview。确定采用当前结果才执行下一步。

```powershell
.\FirstLook.ps1 -Step Publish -Role $id
```

Publish 将风格写入 `Unity/Assets/Recipes/<ID>/RenderStyle.asset` 并为构建启用。它会校验计划文本和角色配方、模型依赖的预览摘要。任何文件变化后主动重新出图。已保存的风格不会被此工具覆盖。下一步必须 Repack。

### B　Unity 手动精调

有既有风格或批处理覆盖不到的材质需求时，打开 Unity 子目录，选中 Recipe.asset，打开 CharacterBridge → 材质工作室。旧稿先备份。新稿自动识别后选预设，检查逐槽贴图和渲染设置。在全身与脸部切换摄影棚、日间、室内、夜间，逐次刷新当前草稿预览。完成第 4 节的针对性测试，点击 **保存并为此角色启用风格**，确认下次构建的预设，再保存工程并关闭。生成预览预制体只用于观察。

## 6　从玩家会拿到的包验收

PMX、贴图、映射或表演输入改动需重新 Build 并复查风格引用。仅调整 Unity 配方时用 Repack。以下测试在同一角色工程内执行。隔离服会将服务文件和依赖复制到 LocalTest 的独立目录，需足够磁盘空间和空闲本地端口。

```powershell
.\Kit.ps1 -Step Repack -Role $id
.\Kit.ps1 -Step Verify -Role $id
python Author/audit.py --built
if ($LASTEXITCODE) { throw '生成数据未通过审计' }
.\TestRegistration.ps1 -Role $id -Port 27943
Get-FileHash -Algorithm SHA256 -LiteralPath "./Build/$id-Server.zip"
```

1. 必须有匹配编号的 `KIT VALIDATION PASS`、`AUTHOR AUDIT PASS`、`Customizations 6/6, Ragman offers 2/2.` 和 `KIT REGISTRATION PASS`。独立 Verify 在新进程回读，检查报错、警告及 REVIEW。重复编号或端口冲突先排除。注册通过只说明服务端加载成功。
2. 打开 `Build/Portrait.png`、`Build/Toon.png`、`Build/Outline.png`，有 InkOn/InkOff 时并排检查。与基线对照相同部位。若打包后风格消失，查角色编号、RenderStyle 启用状态、私有 Toon 与 Portrait、实际包时间和哈希。粉紫错误材质先查 Shader 编译日志。旧工坊设置可能遮盖新默认值。
3. 有获准的测试环境才安装。退出游戏与服务端，备份同名包。完整 Core 与角色 Server 各解压到同一个游戏根目录，分别检查 BepInEx/plugins/CharacterBridge 与 SPT_Runtime/user/mods。已有其他角色时保留共享核心及其他角色目录。角色有单独扩展才装对应版本。不要再用构建目录的简版 CharacterBridge-Client.zip 覆盖完整 Core。
4. 客户端用默认值检查主菜单和装备预览首帧、近景、背面、室内外、昼夜、雨天，切换装备与角色。左 Ctrl + F11 打开角色工坊核对角色控制项。查第一人称手臂、换弹、第三人称持枪、眼神眨眼、动作打断恢复、头发和挂件。近远景看描线闪烁。保持原版碰撞、受击、护甲和骨骼判定。记录实测环境和性能，缺环境标「未测」。
5. 面向玩家交付 `Build/<ID>-Server.zip`、确有需要的角色扩展、核心版本说明、依赖、安装与回退说明和 SHA-256。面向作者另交 Mapping、表演计划、材质表、风格和对照图。不要夹带 PMX 原始归档、游戏 DLL、存档、个人配置、缓存或 LocalTest。遵守模型及第三方组件的分发条件。

### 给委托人的结果格式

- **产物**　角色编号、客户端版本、角色包路径、SHA-256、扩展与依赖。
- **还原**　采用哪组日间参考，哪张图证明修改有效。列出缺失贴图、近似效果和仍需精修位置。
- **验证**　逐项列「通过 / 需复查 / 未测」并附日志或图号。分别报告构建、回读、注册、离线视觉、菜单、战局与性能。
- **维护**　列出改过的字段及数值、备份位置、回退步骤。优先把修改留在角色配方和现有通用能力内，避免给共享客户端写死角色名或材质编号。


制作新终末地角色时请先阅读[终末地 Shader 2.5 烘焙、预览和回退](终末地Shader2.5.md)。旧配方默认不启用。


可选升级见[终末地 2.6 半写实材质](终末地Shader2.6.md)。2.5 配方默认保持原画面。


可选升级见[终末地 2.7 环境与接触](终末地Shader2.7.md)。2.6 配方默认保持原画面。


可选升级见[终末地 2.8 皮肤光照](终末地Shader2.8.md)。2.7 配方默认保持原画面。


可选升级见[终末地 3.0 角色渲染](终末地Shader3.0.md)。2.8 配方默认保持原画面。


可选升级见[终末地 3.1 角色渲染](终末地Shader3.1.md)。3.0 配方可继续使用。


可选升级见[终末地 4.0 角色渲染](终末地Shader4.0.md)。3.1 配方可继续使用。


可选升级见[终末地 4.1 角色渲染](终末地Shader4.1.md)。4.0 配方可继续使用。


可选升级见[终末地 4.2 角色渲染](终末地Shader4.2.md)。4.1 配方可继续使用。


可选升级见[终末地 4.3 角色渲染](终末地Shader4.3.md)。4.2 配方可继续使用。
