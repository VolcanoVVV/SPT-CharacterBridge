> 新版可选 [4.0 面部光照](绝区零Shader4.0.md)。保留本页基础材质配方。

# 绝区零 Shader 3.0 使用手册

本版供 CharacterBridge 的 PMX 角色使用。验证平台为 Windows、Unity 2022.3.43f1、D3D11。版本号只指角色渲染器。客户端、服务端和角色编号沿用原工程。先在独立副本操作，保留旧角色包与作者许可。

## 在已有项目启用

1. 确认 [2.0 基础配方和表演](绝区零渲染与物理.md) 能通过验证。Input/<角色编号>/ 下应有 renderer.json 的 embedded 为 true、Performance.json、source.json、source.bin。需要 UV5 绑定坐标、有效双眼锚点、脸与头发材质语义。原项目若使用其他游戏风格，先在独立副本确认导入计划，勿直接套用。
2. 使用本版 SDK。迁移旧副本时同步 Unity/ShaderSources（包括校验锁）、Unity/Assets/Editor 下 Z30Bake、Z30Studio、Z30Compiler、BuildBridge、Starter、CBShaderIsolation、CBIsolationTests 和对应 meta，以及 Kit.ps1。勿覆盖自己修改过的 Private、角色配置或素材。勿复制别人项目里的 Library 或 CBGenerated。
3. 打开 Unity 菜单 **CharacterBridge → 绝区零 → 3.0 材质工作室**。输入区分大小写的角色编号，载入草稿。用 Input 下 source.json 对照材质名、顺序、透明模式、眼部标记与 Performance.json 中的 kind 和 power。每项核对后勾选。调整槽位参数后需要重新确认。
4. 保存会创建 Unity/Assets/Recipes/<角色编号>/Zenless30.json。文件存在才切换到 3.0。保留 Zenless.json 的布光、材质 finish 和 response。旧版依赖的 Private 文件原样保留。已启用的通用风格工作室配方会阻止构建。
5. 已有导出数据只改配方或贴图时，用 PowerShell 7 在角色 SDK 副本根目录执行以下命令。示例假设已设置 CB_GAME 与 CB_UNITY。先关闭该 Unity 项目。

```powershell
pwsh -NoProfile -File ./Kit.ps1 -Step Repack -Role Nova01
pwsh -NoProfile -File ./Kit.ps1 -Step Verify -Role Nova01
```

新项目先按 [角色制作实战](角色制作实战.md) Scan、确认 52 关节、检查映射与 PMX 表演，再 Build。改了权重、材质含义、表演或贴图导出逻辑时重新 Build。Nova01 仅为示例。Kit 会重建本地输出，请按 [发布检查](../../THIRD_PARTY.md) 核对素材使用范围。

## 贴图约定

文件仅限 Zenless30.json 同目录的 PNG 文件名，最大 4096 × 4096。文件名使用文字、数字、空格、下划线、点、短横线和圆括号。所有曲线均按 Unity UV，左下为原点。下表约定属于本 SDK，不能假定任意外部贴图的通道相同。

| 参数 | 读取规则 | 留空时 |
| --- | --- | --- |
| d | sRGB 颜色，替换 MainTex 与 Shade，Alpha 沿用 PMX 裁切或混合规则 | 项目原图 |
| n | 线性，RG 为切线法线 XY，0.5 居中，B 围绕 0.5 移动明暗分界 | 保留原法线，不叠加 |
| m | 线性，R 等分五区，G 金属度，B 光泽强度 | 128² 代理图，由语义、finish、颜色亮度生成 |
| a | 线性。auxMode 1 对应反射弯曲、粗糙度、MatCap 遮罩。2 对应透射响应、次金属、MatCap 遮罩，透眉密度也读 R | auxMode 必须为 0 |
| facePair | 线性，脸部 UV 的 RG 各自描述头部局部光 X 负侧和正侧的明暗阈值，取代旧版镜像单通道 | 256² 眼间距归一化的脸部阈值与前发投影 |
| iris | 线性 256 × 1，以虹膜 D.r 索引 RGB，保留独立眼白和高光层 | 按原彩色虹膜明度调制 |
| caps | 线性 64 × 320，由下往上五个 64² MatCap | 程序生成的五种反光 |
| grade | 线性 256 × 16，16³ 调色表，格内横 R 纵 G，蓝切片从左至右 | 轻量对比和冷暖曲线 |

- M.r 推荐使用 0.1、0.3、0.5、0.7、0.9，依次对应 0 肤色、1 布料、2 皮革、3 金属、4 发丝与缎光。区域决定响应，表演 kind 决定执行哪个分支。脸、眼、皮肤分别使用专用路径，头发不走衣物 MatCap。无 power 的槽保留原表现。请勿用 region 代替 kind。
- 每槽 region、metal、gloss 的 -1 表示自动推导。有自绘 m 时三项均设为 -1。normalStrength 取 0 到 2，作用于 n 的 RG。使用 A 必须选择布局。控制图按线性数据读取，无须再用 Unity 的法线贴图编码。
- mix 的 xyzw 依次控制主光修正与色阶混入、附加发光带、材质反光、调色。look 依次控制发影、边缘光、局部高亮和虹膜处理。范围 0 到 2，1 是默认值。超过 1 可能使色彩过饱和。局部高亮在材质内计算，不增加全屏 Bloom。
- 工作室可以导出最近构建所依赖的控制图到 ZenlessReview。Z30_Control 的编号从 0 开始。Z30_Face 使用眼部坐标，不能直接当作脸部 UV 的 facePair。导出后先另存，手绘修改再填入配方，勿编辑生成资产。
- 旧配方备份位于 ZenlessBackups。按“停用 3.0 并保留配方”将当前文件移为带时间戳的 .disabled 副本，再重打包和回读即可恢复原渲染器。只停用不会改变现有成品。恢复时核对角色编号和槽位后再启用。

## 验收和排错

在 Logs/Starter.Build.log 和 Logs/Starter.Validate.log 核对角色编号、Z30 BAKE PASS、Z30 BUNDLE PASS、KIT VALIDATION PASS。检查所有 Shader error 和 Shader warning。地图弱光先看脸影方向，再看虹膜和布料，最后调 grade。发丝过曝先降 mix.y，深色皮革发灰先查 M 的色彩空间和光泽。更换 D 发现裁切异常时检查 Alpha 与 PMX 模式。粉色或缺失着色器时不要覆盖在用包，检查 D3D11、采样器数、Host1 校验和独立编译日志。

[开发与复盘](绝区零3.0制作复盘.md) 记录模块、回归测试和外部资料的边界。模型及其作者说明独立管理，SDK 不包含验证角色。
