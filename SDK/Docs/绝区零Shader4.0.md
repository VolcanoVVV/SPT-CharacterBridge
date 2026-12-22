# CharacterBridge 0.8.68.20 · 绝区零脸影 4.0

本机 GPL 源码分支。Unity 2022.3.43f1，Windows D3D11。保留 CharacterBridge 命名空间以兼容本机现有 LocalRole 扩展。原有非商业工程与 GitHub 工作区均独立保留。此处不包含角色、原始游戏文件或第三方模型许可。

## 给制作者

1. 先复制完整工程。使用与模型相符的 PMX 表演配方、双眼骨、面部与头发分区、绑定姿态 UV5 和已验证的 [3.0 材质](绝区零Shader3.0.md)。停用通用工作室 RenderStyle，完成一次正常的基础导出。保持原有网格、原始骨长和宿主分离。
2. 在 Unity 菜单 CharacterBridge → 绝区零 → 4.0 面部遮罩中载入角色。若没有条目，请核对 Assets/Recipes/角色编号/Zenless30.json 和 Assets/Output/角色编号/Avatar.prefab。双眼中点是原点，半眼距是单位，范围为正负 3.5。
3. R 与 G 分别控制从头部负 X 和正 X 入射的明暗阈值，增大数值会延迟该处亮起。B 为头发与脸部深度比较得到的投影，A 为远侧眼下亮区。调节三角宽高、位置和侧面宽度。左键增加，Shift 左键减少，支持撤销最后一笔。已有 facePair 时原有 UV 图的 RG 优先，B 和 A 仍用生成图。预览展示数据通道，最终明暗请看 Portrait。
4. 保存写入 Zenless40.json。覆盖前在工程上级 ZenlessBackups 留档。文件最小示例如下，替换角色编号。只有同时存在 3.0 材质配方和 4.0 脸影配方才进入新版。配方与角色编号不一致会拒绝构建。

   `{"version":4,"role":"Sample","strokes":[]}`

5. 在 SDK 根用 PowerShell 7 执行 `./Kit.ps1 -Step Repack -Role Sample`，再单独执行 `./Kit.ps1 -Step Verify -Role Sample`。事先设置 CB_GAME 和 CB_UNITY。改了模型、绑定或 UV 要先重新 Build。确认 Toon 与 Portrait 同为 4.0，安装时配套使用 .20 客户端。回退可在遮罩窗口保留配方并退至 3.0，重打并回读。历史模型数据无需迁移。
6. 建议先调侧面宽度和眼下亮区，再调羽化，最后才改曝光。翻转光源方向后若两边不对称，先查双眼、半眼距和绑定坐标。眼球错色先查眼白、虹膜、高光分类。脸和身体同时过暗先检查场景光、遮蔽和最低可见值。仅脸暗则查版本标签、主光与重复受光。

## 给开发者与 AI

- P0。原 PMX 流程混合旧脸影、法线光、角色自阴影及环境响应。旧 3.0 在部分暗场将至多 91% 的点光转移到面部补光，补光又被限制到 0.082。强点光下身体受光充足，脸部对比失配。保留原分支给旧包，4.0 在 PortraitSurface 中完成一次面部受光就返回，保留透明裁切和预乘透明度。
- P1–P2。Portrait 根据 CBFaceLighting=1 和 CBSceneResponse=2 为实例分配 FaceLighting。SceneLights 复用场景灯的可见列表、范围和锥角。选择世界空间主光，按时间平滑，头部坐标即时更新。_CBFaceKeyV1.xyz 为主光方向，w 为有效标记，_CBFaceEnergyV1.rgb 为宽光源漫射估计。聚光不进入全脸补光。Shared/FaceLightV1.cginc 只处理输入、代理法线和曝光下限，不能存放角色名、游戏脸型或固定 UV。没有客户端输入时使用已有光轴。时间重置、切换传感器或重建实例时重新采样。夜视交给宿主。
- P3–P5。ShaderSources/Games/Zenless/4.0 复用 3.0 的身体、头发和眼睛材质。Zenless40.cginc 在头部空间连续读取双侧阈值，极点附近降低左右方向影响，结合俯仰、鼻尖锚点、刘海、侧脸和逆光边界。脸影共用强度上限，眼睛另行保护。此实现为自制近似，使用双向阈值场，不依赖官方 SDF 贴图或游戏代码。刘海投影来自绑定姿态，不会逐发丝模拟动态投影。
- P6。Z40Recipe 记录参数和最多 512 笔局部修正。Z30Bake 复用 256×256 线性遮罩，不增加每材质采样器。Z40Studio 只写角色配方。保持 Host1/lock.txt 和已锁定的可见度模块原样，编辑源码后重新生成，不手改 CBGenerated。
- P7。以相同灯、机位、姿势和相机曝光比较，切换包时不要在同一编辑器帧销毁并重建缓存中的灯。绕头每 15° 取样，复查顶光、底光、点光、手电、雨、暗场、舞蹈、眨眼和四向眼神。转头测试和转灯测试均有必要。
- P8。执行 FaceLightingTests.Run 与 CBIsolationTests.Run，单独回读角色包。检查 CBGameShader 归属、版本、贴图颜色空间、原始数据、释放后切换。旧角色可有私有着色和雨滴 UV，不从同名工程目录猜测最新版。无完整工程时单独登记。禁止把角色专用条件塞进客户端或通用着色器。

构建核心可在解压根目录执行 `./Build.ps1 -GameDir $env:CB_GAME -Editor $env:CB_UNITY -CoreOnly`。本地 .20 没有改服务端协议。打包前使用 Tools/cb_licenses.py 核验全部原始声明。
