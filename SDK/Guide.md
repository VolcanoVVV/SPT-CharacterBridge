# 从 PMX 到第一个双骨架角色

> 这是起步流程的图文补充。当前版本使用 [角色制作实战](Docs/角色制作实战.md)，包括次级骨保留、私有配方、独立角色扩展与回读验收。

[基础框架与扩展指南](Docs/Foundation1.md) · Windows x64 · SPT 4.1.6 / EFT 40743

目标是拿自己的 PMX 做出能在角色界面选择、购买并穿戴的角色。先得到四个原生分件、一个展示包、可回读的预览图和服务端注册记录。随后再处理头发动力学、脸部表情、衣物穿插和专属着色。

> 本教程以 Nova01 为演示 ID。发布前换成自己的英文 ID 和唯一命名空间。每个新角色从干净的工程副本开始。原始模型、动作、贴图和游戏依赖由制作者自行准备，示范模型没有随包分发。

## 01　准备环境

|准备项|本次验证环境|检查方法|
|---|---|---|
|系统与命令行|Windows 64 位、PowerShell 7、.NET 10 SDK|在 pwsh 运行 dotnet --list-sdks，应有 10.x|
|模型处理|Blender 5.3，随附 Python、NumPy、mathutils|使用 blender.exe。直接读 PMX，无需在 Blender 安装 MMD 插件|
|打包|Unity 2022.3.43f1，Windows Standalone，D3D11|安装并激活对应编辑器。脚本运行时关闭占用此项目的编辑器窗口|
|游戏引用|SPT 4.1.6、EFT 40743、BepInEx、SPT 客户端插件|游戏目录下应同时有 BepInEx、EscapeFromTarkov_Data 和 SPT_Runtime|
|服务端依赖|CharacterBridge.Server 2.0.0|确认 SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll 存在|
|可选联机|与目标客户端版本一致的 Fika.Core.dll|不传 -FikaDll 时跳过联机扩展|

把完整源码包解压到短路径，例如 D:\ModKit。进入含 Kit.ps1 的文件夹。每次新开 PowerShell 会话先运行下列命令，把路径换成自己的。首次导入 Unity 会建立 Library 缓存，可能需要数分钟。脚本不向正式游戏目录写入。

~~~powershell
Set-Location 'D:\ModKit'
$env:CB_GAME = 'D:\Games\SPT416'
$env:CB_UNITY = 'D:\Unity\2022.3.43f1\Editor\Unity.exe'
$env:CB_BLENDER = 'D:\Blender 5.3\blender.exe'
$pmx = 'D:\Models\Nova\Nova.pmx'
$id = 'Nova01'
dotnet --list-sdks
Test-Path "$env:CB_GAME\SPT_Runtime\user\mods\CharacterBridge.Server\CharacterBridge.Server.dll"
~~~

- [ ] 确认源模型和贴图可用于计划的用途。保留作者说明和署名。不要把整份工作目录交给其他人。
- [ ] 确认模型为直立的双足人形，左右肢体分开，手指有独立骨，贴图可在 PMX 所在目录或其子目录找到。
- [ ] 将原始输入放在工程之外。需要改动休止姿势、权重、材质时，先复制源文件和贴图目录。

## 02　扫描与映射

~~~powershell
.\Kit.ps1 -Step Scan -Role $id -Pmx $pmx
~~~

扫描生成两个文件。Inspection.json 是模型的骨序号、父级、材质、纹理路径和顶点表情清单。Mapping.json 是允许编辑的转换配置。再次 Scan 会保留现有 Mapping.json，避免覆盖手工修改。换了模型、角色 ID 或骨序后请使用新副本。

打开同目录的 Mapping.html，同时选择这两个 JSON。将缺失项指向正确的 PMX 骨，检查材质和表情，再下载配置替换根目录的 Mapping.json。也可直接用文本编辑器编辑。不要把浏览器下载的 Mapping (1).json 留在下载目录就开始构建。

|字段|如何填写|验证重点|
|---|---|---|
|id|2 到 30 个英文字母或数字，首字符为字母，在 Scan 指定|目录、网格名、动作归属、服务端路径使用同一拼写。仅大小写不同也会冲突|
|namespace|例如 studio.river，使用小写字母、数字和点|它和小写角色 ID 共同生成 23 位十六进制前缀，发布后不要改|
|label|商店显示名，例如 星河|可以使用中文。与专属设置中的 label 分开|
|scale|每个 PMX 单位对应多少米。初值 0.08|例如 20 单位高，目标 1.70 米，填 0.085。不要把头饰高度当作身高|
|rootLift|首次留空，对应 JSON null|按两套骨盆高度差估算。手填以米为单位，绝对值须小于 0.35|
|armReach|只允许 0，保留原始比例|用动作重定向和限长 IK 适配目标。旧配置先备份再迁移|
|privateShaders|初学先关，专属渲染再打开|默认共享 Toon 与 Portrait，打开后导出两份角色私有 Shader|

### 骨名对照

|展示骨|PMX 示例|宿主驱动示例|
|---|---|---|
|pelvis|下半身，通常不是全亲或中心|Base HumanPelvis|
|spine_01、spine_03、spine_05|上半身、上半身1、上半身2|Base HumanSpine1、Spine2、Spine3|
|neck_01、head|首、頭|Base HumanNeck、Head|
|clavicle_l、upperarm_l、lowerarm_l、hand_l|左肩、左腕、左ひじ、左手首|Base HumanLCollarbone、LUpperarm、LForearm1、LPalm|
|thigh_l、calf_l、foot_l、ball_l|左足、左ひざ、左足首、左つま先。实际蒙皮可能用 D 链和足先EX|Base HumanLThigh1、LCalf、LFoot、LToe|
|thumb_01_l 至 pinky_03_l|每手五指各三节。拇指常从 ０ 开始|Base HumanLDigit11 到 LDigit53|

右侧用 _r。左右以角色自身为准。转换器先规范全半角，再按常见日文名和标准英文名匹配。若存在同名骨，自动取首个，必须结合权重核实。不要把 IK 控制器或扭转辅助骨当成小腿和小臂的主关节。

仅缺 spine_03 时允许保留 null，程序会在 spine_01 与 spine_05 中间插值。其他主骨缺失，先在制模软件补齐并赋权，或在 Mapping.json 中重设准确的零起始索引。不要把多个关节映射到同一根骨。没有标准手指链的模型需要先补骨。

### 材质、贴图与表情

按 PMX 原顺序保留每行。设为 head 的材质进入头部，top 进入上装，bottom 进入下装，auto 依据三角形顶点的主要权重分配。skip 会把该槽的三角面从分件和完整展示网格同时排除。耳朵、发束可归头部，长裙可归下装。混合皮肤槽建议先用 auto。

第一人称 hands 自动从 top 中筛选，要求三角形的三个顶点都以手臂、手或手指为主，相关权重和大于 0.6。手套或袖子误标为 bottom 会造成第一人称缺面。头发和饰品误绑骨盆，即使改成 head 分件也不会自动改正它们的权重。

texture 只能指向 PMX 同目录树内的 PNG、JPG、JPEG、TGA 或 BMP。把 DDS 等不支持的贴图先另存为支持格式，再更新路径。face 勾选脸和眼部需要面部着色的槽。新版在 Mapping.html 提供自动、裁切、透明硬塑料、玻璃与薄纱等模式。请复核眼影、发片、表情卡与特殊遮罩，只有确认无用才设 skip。详见 Docs/PMX透明材质.md。

morphs 把标准目标名映射到 PMX 顶点表情。默认尝试まばたき、あ、笑い。左右眨眼使用同一表情时按 X 中线拆分。可改为两个独立表情。骨表情、组合表情和材质表情要先烘焙为顶点形变。没有有效来源的项会在转换日志中跳过。

- [ ] 清点 52 个主体关节，核对膝盖、脚踝、手腕和拇指。检查左右及父子连续性。
- [ ] 检查贴图大小写、相对路径和重复材质。确认贴图与 PMX 是同一版。
- [ ] 第一次 Build 前确定需要保留的材质和表情。保存最新 Mapping.json。

## 03　构建并检查结果

~~~powershell
.\Kit.ps1 -Step Build -Role $id -Pmx $pmx
~~~

程序依次执行 Blender 后台转换、客户端编译、服务端编译、四件宿主构建、角色展示包构建、回读和渲染对比。成功标记是 KIT VALIDATION PASS 加角色 ID。制作过程中可以在 Logs/convert.log、convert.err、Starter.Build.log 查阅进度。构建失败时不要安装残留的上一次 ZIP。

|生成路径|用途|
|---|---|
|Input/Nova01/source.json 和 source.bin|展示骨架、材质描述、顶点、权重、三角形和表情数据|
|Profiles/Nova01.json|宿主与展示骨对应表、IK 链、手掌、脚底和渲染参数|
|head.meshdata、top.meshdata、bottom.meshdata、hands.meshdata|已转换到游戏绑定姿势的四份宿主网格|
|Unity/Assets/Sources/Nova01|复制后的贴图和 View.png 色表|
|Unity/Assets/Recipes/Nova01/Recipe.asset|可编辑的材质、动画、动力学、天气、绑定配方|
|ServerTemplates/Nova01|生成的角色数据和四分件模板|
|Build/Toon.png、Build/Portrait.png|同一相机、同一姿势的基础层和覆盖层|
|Build/Nova01-Server.zip|角色数据、注册清单、四个宿主包和展示包|
|独立发布的客户端核心|框架维护者单独提供，勿随角色打包|
|Build/SHA256.txt|以上两个 ZIP 的散列值|

### 修改后如何重建

~~~powershell
# 仅改 Unity 配方、私有 Shader 或生成后的服务端代码
.\Kit.ps1 -Step Repack -Role $id
# 只回读上次构建并再次拍摄
.\Kit.ps1 -Step Verify -Role $id
# 单独编译客户端，可传本机 Fika 引用
.\Kit.ps1 -Step Client -FikaDll 'D:\Mods\Fika.Core.dll'
~~~

改过 PMX、贴图源、Mapping.json 或 Author 下的转换器应重跑 Build。Build 会重新生成模板数据、源材质和 Profile。注册逻辑位于 SharedServer，数据模板位于 ServerTemplate/Data。Repack 从现存中间结果构建并重新编译，不读取 PMX。Client 同时编译客户端与独立服务端 DLL，首次安装仍要完成一次 Build。可选联机扩展单独输出在 Build/CharacterBridge.Fika.dll，不自动放进通用客户端 ZIP。

## 04　怎样把一个模型做成双骨架

项目保留两套独立用途的骨骼。原生角色驱动装备、原版动画、外观分件和第一人称手臂。展示骨架保留角色自己的体型、表情和可选附属骨。二者在客户端通过绑定姿势和实时关节映射连接，作者不必在 Blender 中手工叠两份网格一起输出。

~~~text
同一份 PMX 与 Mapping.json
├─ 姿势 A　游戏宿主空间
│  ├─ 58 个路径　head / top / bottom  →  三件共用骨盆
│  └─ 40 个路径　hands               →  第一人称独立分件
└─ 姿势 B　展示模型空间
   └─ root + 52 个主体关节 + 可扩展附属骨  →  Avatar.prefab
                ↓
         Matcher 检查网格名和骨盆实例
                ↓
         Rig 同步旋转与根位置，四条 IK 链修正末端
                ↓
         Toon 写入场景深度，Portrait 覆盖可见部分
~~~

### A　制作游戏宿主

Author/upper.paths 和 hand.paths 给出游戏所需的完整层级路径及顺序，配套的 upper.json、hand.json 是本项目 40743 宿主分件的绑定位置与旋转标定。起步工程不需要额外游戏 FBX。换游戏版本时要重新核对路径、顺序和姿势，不能只按名称排序。

Author/prepare.py 将 PMX 的 X、Z 取反，Y 保持向上，乘 scale，并翻转 UV 的 V。按法线检查三角面方向。它将非主骨的权重回溯至已映射的祖先，合并重复权重并归一化。找不到已映射祖先的权重回退到骨盆。遇到悬空饰品，应优先检查此处的父链。

宿主分件要取得与原版一致的休止姿态。对于每个受影响的关节，先减去源关节位置，按对应骨段的方向差旋转，再加上宿主关节的位置。每个顶点对不同关节的结果按权重求和。第一人称重新按 hand.paths 过滤、索引和归一化。手工修正袖口时同步改网格和绑定关系，不要移动游戏公共骨架。

StarterHost.cs 使用标定表生成反向绑定矩阵，在 Skin 写入 _bonePaths、_rootBonePath 和渲染器引用，在 LoddedSkin 写入 _lods。宿主材质的 _Region 记录展示材质槽号。宿主可以只用其中几个材质，不能把局部顺序误写成展示槽号。

### B　制作展示骨架

以 root 为容器，pelvis 为跟随原生骨盆的主体根。Author/binding.json 保存 source 到 driver 的映射，axes.json 保存标准静止旋转。source.json 的 p、q 是模型空间位置和四元数，parent 是骨数组序号。BuildBridge 先设置空间变换，再保持世界姿势建立父子层级，最后写 bindposes。

运行时 Rig.cs 对每个已映射关节计算偏移。绑定旋转差等于宿主绑定旋转的逆乘展示绑定旋转，每帧用宿主当前旋转乘这个差。按父到子顺序更新。根位置用原版骨盆位置加上向上的 rootLift。上臂、小臂、手腕和大腿、小腿、脚踝分别构成两段 IK。手掌再用中指方向和掌宽参考校准。

完整展示模型只有在三个 selector 都命中、来源为同一个骨盆且没有重复分件时才启用。例子中的 Mesh.name 必须是 Nova01_head、Nova01_top、Nova01_bottom。Nova01_hands 不参与三件套判定。少一件时保留原生外观，脱装后恢复宿主可见性。

### C　校准与细化

先看侧面脚底和肩高，再看肘膝，最后看手指。保留手臂及指骨全长，记录腕部不可达距离。脚部 tipLift 根据展示踝高与宿主踝高差估算。如果长尾或隐藏几何低于鞋底，自动地面估计可能失真。先修最低点，再调 rootLift。

测试日志中 restError 表示宿主网格休止姿态误差，要求小于 0.0001 米。moved 应大于零。endpoint 是当前参考姿态的最大末端误差，单位为米。本工具把超过 0.03 米标为 REVIEW，便于安排人工复查。单帧误差小仍需测试下蹲、转身、抬腿和手指弯曲。

- [ ] 三件齐全触发展示，缺一件正确回退。换装后没有双层人形。
- [ ] 第一人称双臂存在，肩线稳定，手掌不反转，左右指链不交错。
- [ ] 检查静止、转身、下蹲、楼梯与动作切换时的脚底、袖口和裙摆。

## 05　让 Toon 和 Portrait 接管角色渲染

### 第一次做角色

关闭脚本占用的 Unity 实例后，用 Hub 打开工程的 Unity 子目录。选择 Assets/Recipes/Nova01/Recipe.asset，先看「材质」页。用 Input/Nova01/source.json 中的 materials 顺序对照材质槽。试调一个面部槽，再单独检查头发、皮肤、服装和金属。保存工程并关闭编辑器后运行 Repack。也可在已完成一次 Build 的工程里使用 CharacterBridge → 构建并回读验证，菜单只重建 Unity 相关产物，最终打包仍以 Kit.ps1 为准。

|层次|可修改的内容|定位文件|
|---|---|---|
|输入|亮贴图、暗贴图、线稿、法线、区域标志、颜色和亮度|Author/prepare.py、Input/角色ID/source.json|
|材质|阴影层、边缘光、材质响应、雨湿、织物、眼部与局部遮罩|CharacterRecipe.cs、RecipeInspector.cs、LilStyle.cs|
|底层绘制|基础着色和实际场景遮挡|Toon.shader、Palette.cginc、Host.shader|
|角色覆盖|可见像素、角色阴影、合成、玻璃通道|Portrait.shader、PortraitSurface.cginc、ActorShadows.cginc|
|运行时|选择 Shader、按相机准备缓冲、修复及释放|CharacterAsset.cs、Portrait.cs、ActorShadows.cs、Client/Plugin.cs|

颜色贴图按 sRGB 导入。法线数据、遮罩、查找表使用线性采样。View.png 是 1089 × 33 的调色查找表，使用无压缩、无 mipmap、Clamp。不要用面部贴图覆盖它。配方里的各材质层参数可以参考 Docs/Notes 下的专题笔记。起步版没有自动把 MMD 的 toon、球面贴图或所有透明效果还原到 Unity。

### 为什么需要两次绘制

Toon 先在普通场景中写深度。Portrait 在 AfterForwardAlpha 期间用相机场景深度筛出可见的角色表面，执行角色自己的着色、自阴影与材质响应。常规相机在 AfterImageEffects 合成。使用外部缩放输出时由客户端的独立解析路径完成合成。墙、服装等更靠前的遮挡物仍然可见。

保持 VisiblePortrait 为第 0 个 Pass，CompositePortrait 为第 1 个 Pass，同时保留 _Fabric 和深度相关 Pass。不要直接把可见性比较改成 Always。角色穿墙或者覆盖装备时，先核对深度和绘制顺序。若第三方菜单预览发黑，到 BepInEx/LogOutput.log 搜索 Portrait active。延迟渲染配对单采样场景深度，目标纹理是多采样也应看到 captureAA=1。

### 只覆盖新角色

1. 把 Mapping.json 的 privateShaders 设为 true，运行 Build。工具在 Unity/Assets/Recipes/Nova01/Private 下初始化两个 Shader 和 cginc 副本，并创建 RoleSettings.json。
2. 先保持 Shader 名称 CharacterBridge/Role/Nova01/Toon 和 CharacterBridge/Role/Nova01/Portrait。修改私有目录内的材质算法。已有私有文件不会被自动覆盖。保持两个 Shader 的表面几何、裁切、UV 和同名属性类型一致。
3. 运行 Repack。BuildBridge 把私有资源按 assets/toon.shader 和 assets/portrait.shader 的寻址名写进角色包。私有展示包应没有外部 Shader 依赖。共享模式则只依赖 characterbridge-render.bundle。
4. 检查 KIT renderer 日志。共享模式应为 CharacterBridge/Portrait，私有模式应为 CharacterBridge/Role/Nova01/Portrait。比较两张预览图，查看眼部、轮廓、额前发影与遮挡。改回 false 后重新 Build 即可回到共享路径。若此前定义了私有 outline，先去掉该项。
5. 改动仅涉及角色私有 Shader 或配方时，重新部署该角色服务端包。修改了公共 Shader、运行时逻辑或新增了客户端控件类型时，需要同步对应客户端文件。

### 做一个可调的 F12 参数

使用 Examples/RoleSettings.json 作为模板，复制到 Assets/Recipes/Nova01/RoleSettings.json。下例演示一个已测试的材质浮点参数。把 label 改成不会与其他角色冲突的值。slot 使用剔除 skip 之后的展示槽序号，从 0 开始。若第一槽不是脸部，替换 slot 和参数名。

~~~json
{
  "version": 1,
  "label": "Nova01",
  "controls": [
    {
      "id": "faceGain",
      "name": "面部亮度",
      "group": "材质",
      "description": "调节第一个材质的明度",
      "target": "float",
      "slot": 0,
      "property": "_Brightness",
      "min": 0.6,
      "max": 1.4,
      "value": 1.04
    }
  ]
}
~~~

RoleControl 同时检查 Toon 和 Portrait 上的属性。浮点值使用 float，向量用 vector 并指定 x、y、z 或 w。标签、控件 ID 和同一组内名称保持唯一。需要描边时还要在私有 Shader 中实现对应的额外 Pass，把名称写入 outline.pass。只填 JSON 不会增加渲染通道。

## 06　服务端注册和游戏内安装

ServerTemplate 是生成器的源模板。Build 会将模板中的示例 ID、GUID、名称、目录和数据库键替换为当前角色，生成 ServerTemplates/Nova01/Volcano-Nova01。长期修改写回模板，单次调试可改生成目录后 Repack。

CharacterBridge.Server 直接向 SPT 注册角色，安装目录为 SPT_Runtime/user/mods/CharacterBridge.Server/Roles/Nova01。随包声音请参考 Docs/Independent.md。头部数据库在 db/CustomHeads，下装、上装、双臂和套装在 db/CustomClothing。前缀来自 namespace 加小写 ID 的 SHA-256 前 23 位。不要随意改已发布的 ID。测试服内多个作者若用相同 ID，资源路径也会冲突。

|末位|含义|
|---|---|
|0|头部外观|
|1、2、3、4|上装套装、outfit、上装、第一人称双臂|
|5、6、7|下装套装、outfit、下装|

模板清单只列出 volcano_nova01/head.bundle、top.bundle、bottom.bundle 和 hands.bundle。PackExporter 在 ServerStage 中加入 characterbridge/nova01.bundle。不要把五项成品清单复制回只有四项的模板。动作库按需独立发布。

~~~powershell
# 可选。只在自己信任的本地构建产物上运行
.\TestRegistration.ps1 -Role $id -Port 27943
~~~

脚本复制运行文件、SPT_Data 和独立服务端 到独立 LocalTest 子目录，使用本机回环地址并只启动测试副本，不导入正式存档。确认端口空闲、磁盘空间足够。日志出现 Customizations 6/6, Ragman offers 2/2. 表示六个自定义外观和两个商店报价已注册。完成或超时后脚本停止自己创建的进程。测试目录可能含服务端文件和测试证书，请勿打包。

### 部署、验收和卸载

- [ ] 关闭客户端和服务端，备份当前存档、同名角色模组、BepInEx/plugins/CharacterBridge。不要将开发工程复制到游戏目录。
- [ ] 将 Build/Nova01-Server.zip 解压合并到服务端游戏根目录。检查 SPT_Runtime/user/mods/CharacterBridge.Server/Roles/Nova01 下包含 CharacterBridge.Server.json、db、bundles 和 bundles.json。
- [ ] 将 独立发布的客户端核心 解压合并到客户端游戏根目录。确保 CharacterBridge.dll 和 CharacterBridge.API.dll 各只加载一份，共享服务端单独安装。已有其他更新版本时先核对兼容性。联机时只在使用 Fika 的客户端按需加装相符扩展。
- [ ] 先启动服务器检查注册，再进入游戏选择对应头部，在 Ragman 购买相应上装和下装并穿戴。模板默认两个阵营可选，每件 1 卢布。先确认三件名称相符，再到角色界面看完整模型。
- [ ] 查看 BepInEx/LogOutput.log 的 Renderer、Bound、Portrait active。分别测试预览、第三人称、第一人称、重新登录和切换其他服装。
- [ ] 卸载前换回原版头部、上装、下装，退出并备份。移出对应角色目录。其他角色仍在用共享客户端时保留公共文件。

## 07　从起步角色往正式版发展

开源版使用通用流程，参阅 [角色制作实战](Docs/角色制作实战.md)。

### 发束、裙摆、尾巴和脸部

起步转换器将非主体权重归并到主骨。完整动力学需要保留附属骨本身。先从一条发束开始，在 Author/prepare.py 的 rig 中追加节点，写唯一名称、父索引、模型空间 p 和四元数 q。在展示权重 G 中将对应顶点保留给新骨。宿主网格仍使用归并后的 52 关节权重，因此要给两套权重使用独立变量，并且只让展示数据写入新增骨的索引。

将附属骨写入 Profile.secondary，指定 bone、group 和以米表示的 tip 方向向量，配方 outfit.springs 添加同名分组。参考 Hair、Side、Fringe、Coat、Strap、Sleeve、Metal。检查父级顺序，避免把同一节点同时交给多个驱动器。裙摆闭环至少要三条根链，接触对必须是成对存在的骨名。分别观察 30、60、120 帧下的惯性与回弹，记录转头、转身和急停后的穿插。不要照搬示例里的 PMX 数字索引。

模型没有顶点口型时，先制作对应形态键，再将动作曲线映射到真实存在的通道。角色有左右眼骨并需要注视时，保留眼骨及权重，再按 RoleSettings.gaze 指定头、眼与通道。仅映射 52 主关节的入门模式不会自动创建独立眼球。开关眨眼、表情和视线层逐一排查互相覆盖。

### 动作仓库和专属待机

默认的角色构建走 ModelOnly，保留基础表情轨道，不带独立舞蹈包。已有共享动作包由客户端按兼容性合并。新增动作的独立入口为 Unity/Assets/Editor/ActionBookBuilder.cs。为自己的动作创建 ActionPacks/nova-idle/Emotes.json，并放入匹配的 .motion。下面仅示范目录中的描述文件，clip 要与轨道内名称一致。不要使用已经占用的公共动作编号。

~~~json
{"profile":"Nova01","items":[{"id":150,"name":"休息","clip":"Nova01_Idle","icon":"idle","characterIdle":true}]}
~~~

已有自己的 .motion 和 Emotes.json 时，推荐用下面的打包脚本。它会同时生成 SPT 需要的元数据 DLL 和清单。单独一个 bundles 文件夹不构成完整的服务端模组。该扩展命令依赖你的动作数据，不在本次自动验收范围内。

~~~powershell
.\Tools\New-ActionPack.ps1 -Pack nova-idle -Editor $env:CB_UNITY -GameDir $env:CB_GAME
~~~

阅读脚本时，关注它如何设置 CB_BOOK 为 nova-idle，调用 Unity 的 ActionBookBuilder.Run。回读通过会打印 CB BOOK PASS，成品见 Build/Books/nova-idle/cb-actions-nova-idle.bundle。把它放入独立模组的 bundles/characterbridge/actions，并在该模组 bundles.json 的 manifest 中登记 key 为 characterbridge/actions/cb-actions-nova-idle.bundle、dependencyKeys 为空数组的记录。等待机出现在指定角色的动作仓库后，再验证换角色时自动隐藏。

普通轮盘在本机按账号共享，私有待机按角色与 clip 保存。角色私有待机可覆盖共享格，清除后露出原共享动作。不要随开发包发送他人的轮盘数据。附带的动画导入代码用于阅读扩展流程，不包含动作源、配乐或完整的历史 Blender 工作文件。

## 08　常见问题与交付清单

|现象|优先检查|修复后验证|
|---|---|---|
|Scan 出现 unmapped|对照 Inspection 的名称、父级与骨序号。仅 spine_03 允许插值|核对左右、指节，重跑 Build|
|空分件或 hands 为空|材质是否全部指定到同一分件，袖子和手套是否在 top，蒙皮权重是否过低|四条 KIT PART 均有三角形|
|头发出现黑片，饰品悬空|检查重复高光片、阴影卡、贴图 Alpha 和回退到骨盆的饰品骨|逐槽检查，修权重或剔除确认无用的面。只改分件名称无法修复形变|
|Recipe material slots|保留材质数量或顺序与旧配方不一致|保留旧工程，在新副本重建并逐项迁移配方|
|只有宿主，完整模型不出现|检查头、上装、下装的 Mesh.name 和共用骨盆，以及服务端第五个清单项|出现 Bound 记录，换装时能恢复|
|粉色或渲染包缺失|公共包是否加载，私有 Shader 名称、寻址路径、RoleSettings 和槽号是否匹配|检查 KIT renderer 与 Shader 编译信息|
|有颜色但脸暗、覆盖消失|比较 Toon 与 Portrait，检查 ZTest、遮罩、场景深度和采样数|用菜单预览、第一人称、战局相机分别复测|
|旧模型仍出现|检查部署目录、重复 DLL、清单键、服务器分发记录和缓存 CRC|完全重启两端，核对 SHA256.txt 对应 ZIP|
|商店只有头或没有套装|检查 CharacterBridge.Server 版本、注册前缀、db 名称、套装 ID 和报价|隔离服应报 6/6、2/2|
|起步角色抬手过长、袖口裂开|核对 KIT SOURCE LOCK 和 endpoint，检查原始肩、肘和腕点|检查侧面与弯肘，必要时调整源模型权重|

### 开源版验证

见[构建与验证](../VERIFY.md)。

- [ ] 分发给玩家时只取所需成品，附署名、版本、依赖、校验和与卸载流程。
- [ ] 分享给开发者时使用干净源码包。不要包含 LocalTest、个人存档、日志、服务器证书、游戏 DLL 或未经许可的模型和配套资源。
- [ ] 在另一份干净安装中验证注册、预览、实际穿戴与卸载。留存源 PMX 的版本、映射文件、材质配方及测试结果。
