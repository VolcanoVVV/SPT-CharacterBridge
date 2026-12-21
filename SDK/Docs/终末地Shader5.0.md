# 终末地 Shader 5.0 使用手册

适用 Unity 2022.3.43f1、Windows D3D11 和二代 CharacterBridge 制作工程。5.0 是本项目的着色版本。它有独立的角色光照和材质模型，画面仍受环境输入、镜头、曝光、遮挡和后期影响。游戏原版的通道定义和画面一致性尚未得到逐项证明。

## 先选对入口

- **已有角色**　在工程副本中保留角色自己的 Recipes、模型、原图、控制表和 GUID。使用本版 SDK 的完整 Unity 目录结构，尤其要保留和 Assets 同级的 ShaderSources。只复制 Editor 会缺少宿主快照。已发布的旧包不会自动变化。
- **材质工作室**　扫描或读取原 RenderStyle，选「第二代 · 游戏独立」和「混合光照/明日方舟：终末地」。旧草稿先按「升级草稿到 4.3 并复查贴图」。保留一份可回退的 4.3 工程。勾选「5.0 独立材质与光照」。若当前模型没有发束表、控制图和眼距，先完成[基础烘焙](终末地Shader4.3.md)。逐槽确认后再预览并保存。
- **新角色**　从空白 SDK 副本完成 Build。运行下列命令，Role 改成实际角色编号，CB_UNITY 设为编辑器路径。已存在 RenderStyle.asset 的角色走工作室。保留 Inspect 生成的全部槽位及原始贴图路径，不可用示例替换整个计划。

```powershell
pwsh -NoProfile -File ./FirstLook.ps1 -Step Inspect -Role MyRole
```

编辑 FirstLook/Plan.json。合并下列顶层字段。默认二代终末地为 4.3，显式选择 ef50 会同时启用所需的 4.3 数据布局。仅声明 4.2 或更早版本的计划会被拒绝。

```json
{
  "generation": 2,
  "preset": "混合光照/明日方舟：终末地",
  "sceneLight": true,
  "lightModule": "StyleV2",
  "rainModule": "Recipe",
  "ef50": true,
  "ef50Mix": { "x": 1, "y": 1, "z": 1, "w": 1 }
}
```

四个权重均为 0 至 1，分别控制环境主光对颜色和强度的影响、发丝反光、材质反射、亮部压缩。调成零仍有基础着色。角色实例水滴使用 `Actor`，另需本角色的表面设置与支持该接口的客户端，见[表面雨水](表面雨水.md)。使用 Off 对照干燥结果。不要在已有项目中直接替换客户端。

## AI 和美术逐槽核对

所有路径均是当前工程的 Assets/ 相对路径。先核对槽号、原名、贴图和 UV，再将该槽的 checkedSlot 设为 true。确认 Alpha 作为数据保留，控制图选 Default、关闭 sRGB 和 Alpha Is Transparency。只有通道来源与实际内容都确认时才启用特殊解码。无依据的选项保持 false、Auto 或空路径。

| 位置 | 写入该槽的字段 | 处理与回退 |
| --- | --- | --- |
| 发束 | `region=Hair`、`useNormal=true`、`ef50Split=true` | HN 的 RG 影响大面法线，BA 影响反光法线。必须为有 Alpha 的线性图，强度大于零。未启用时反光沿用大面法线。普通 RGB 法线和单通道遮罩不得启用。 |
| 前发 | `efBangs=true`，需要面部接收槽 | 使用原有投影、sw_M 遮罩及 ST 细节，保留眼睛前方透明顺序。确认遮挡用的视角、发梢和眼睑。 |
| 面部 | `region=Face`、`usePacked=true`、`layout=FaceSDF`、`ef50Sdf=true` | 在头部坐标中按光向镜像 U，以 RG 平均值做阈值，B 给出横向法线。普通 FacePair 和程序投影图不要启用这个开关。关闭时按原布局或投影控制图处理。 |
| 面部可选图 | `ef50Mask`、`ef50Highlight` | 本项目定义 Mask 的 R 为边缘、G 为几何光照比例、B 为散射、A 为镜面。Highlight 为局部 RGB 高光。未知 cm_M、hl_M 需要逐通道对照，不能按文件名直接装入。 |
| 虹膜与眼白 | `region=Iris`、`Detail` 或 `Glint` | 虹膜保留折射和眼球反光。有效的眼睛细节表提供局部上睑遮光和下虹膜回光。缺表用眼距与视线驱动。眼白、眉睫和高光片独立确认。 |
| 身体 | `region=Skin` | 皮肤使用漫反射、散射与接触阴影。不会读取仅供 Face 使用的贴图。 |
| 衣物、硬表面、绒毛 | `region=Cloth`、`Metal` 或 `Fur`，按需填 `ef50Layer` | Auto 读取原区域与材质。可选 Cloth、Metal、Silk、Coat、Fur、Liquid、Emission。Liquid 调整涂层和反射，不提供流体模拟。Emission 需要已有自发光贴图。Fur 的细绒外壳仍需原绒毛分区和几何烘焙。 |
| 工业材质 | 已确认的 P 图用 `layout=Mask` 并导入原角色资源表 | 通过来源匹配后才按 R 金属、G 高光、B 遮蔽、A 光滑度解码。RD 控制明暗色带，RS 调制反光，缺表回退到解析计算。普通遮罩不会自动获得工业材质身份。 |

烘焙接收脸用 bakeFace，其他需要投影的区用 bakeRegion。换网格、眼距、UV、材质顺序或刘海后重新烘焙。原始脸影图和烘焙接收图可同时保留。efSkip 关闭槽位精修，不会切换到其他游戏。4.3 材质表沿用 EF40Maps / EF41Maps 的导入入口，制作副本内使用 `CB_EF40_SOURCE` 指定对应原角色素材目录，批处理方法为 `CBFirstLook.Import40`。没有匹配的表就保持回退。

```powershell
pwsh -NoProfile -File ./FirstLook.ps1 -Step Preview -Role MyRole
# 逐张检查 12 张图，改动计划、控制图或模型后重新预览
pwsh -NoProfile -File ./FirstLook.ps1 -Step Publish -Role MyRole
```

发布配方后按项目原工作流 Repack，再单独 Verify。不要混用不同角色的同名材质。检查 Assets/CBGenerated/Roles/角色编号/RenderModules.json 中的 game、shader、light、rain。Toon 和 Portrait 均需带 CBGameShader=Endfield、CBEndfieldShader=5.0 和 _EF50Input。CBEndfieldVersion=4.3 表示旧客户端所需的雨水和描边数据布局。切回 4.3 时关闭 ef50，重编译两个 Shader，重新打包并验证。切换已装包时使用与角色完全匹配的原包。

## 故障定位和交接

1. 出现粉色、黑块或材质缺失，先查完整日志中的 Shader error、error CS、Exception、缺失 include 和导入错误。检查 ShaderSources 是否随工程复制。返回码为零也需要检查这些行。
2. 头发高光方向异常，先关闭双法线，检查 RG、BA、法线 Y 方向、切线、发束控制图和头部轴。面部左右颠倒先检查眼骨和镜像，再检查 SDF 的正反。不要用全局曝光掩盖局部错误。
3. 对比同一角色同一帧的正面、侧面、逆光、近身、背面、雨天和暗处。验收眼球四向、眨眼、帽檐、发梢、玻璃、绒毛、涂层和自发光。静态图不能证明雨滴运动、运行帧率或联机同步。
4. AI 交接需提供模型版本、槽号与用途、贴图来源及通道证据、旧新包摘要、双通路版本、测试日志和未测项。角色特例写到角色自己的扩展，禁止在共享渲染器按角色名分支。

另见[游戏着色隔离与制作复盘](游戏着色隔离与制作复盘.md)。
