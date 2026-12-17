# PMX 透明材质 · SDK 0.8.38

适用于空白 AuthorKit 的 PMX 导入流程。原件和贴图留在原处。每个角色在单独的新版 SDK 副本制作，先运行 Kit.ps1 的 Scan，再用 Mapping.html 同时打开 Mapping.json 和 Inspection.json。新建映射默认启用专属 Shader，角色包能携带此次材质逻辑。选择共用 Shader 时，客户端也需使用这版构建的 characterbridge-render.bundle。

## 先试一件 PVC 雨衣

1. 在「材质和分件」找到雨衣外壳，检查扫描建议、原始 α 和悬浮统计。若扣子、领口、拉链和薄膜共用一个槽，先在模型副本中拆开。保留原材质顺序或重新 Scan。
2. 外壳选「透明硬塑料」。不透明度留空继承 PMX。若原值为 1 且贴图没有透明度，可从 0.25 开始。贴图已经有合适的半透明度时，不要再无条件乘 0.25。若 Alpha 存放其他遮罩，可取消「使用贴图 Alpha」。
3. 单层外壳需要从里面看时选双面。已有独立内衬、重复壳层时试正面，减少叠色。Portrait 在前壁之前绘制双面透明件的内壁，PVC 内壁减弱。反射随视角增强，边缘比正面更亮。雨水默认采用塑料响应。拉链、扣子保持不透明。
4. 下载映射并替换副本内的 Mapping.json。改映射、原贴图或 PMX 后执行 Build，再执行 Verify。只改配方时可以 Repack。用 Build/Toon.png 与 Build/Portrait.png 比较同一视角，检查抬臂、转身、前后遮挡。游戏还需检查主菜单、战局和低画质。
5. 旧 Mapping 缺少 surface 时使用 Legacy。建议把旧映射放进全新副本，保留骨骼与槽位，逐槽改 Auto 或手动选定。专属 Shader 文件只在缺失时生成。已有自定义副本须先备份并合并更新，不会自动覆盖。只更新 DLL 不会改变旧角色包。

## 可用模式

| surface | 适用部位 | 处理 |
|---|---|---|
| Legacy | 原有配方 | 沿用此前材质路径 |
| Auto | 普通 PMX 导入 | 区分不透明、硬边裁切和连续半透明。透明槽名含 PVC、雨衣、玻璃或薄纱等提示时再推荐专用模式 |
| Opaque | 普通布料、皮肤 | 忽略透明度，写入深度 |
| Cutout | 睫毛、发片、网眼 | 根据阈值裁切，同时处理颜色、投影、自阴影、描边 |
| Transparent | 通用半透明 | 按 Alpha 预乘合成，不写实体深度 |
| TransparentPlastic | PVC 外壳 | 视角相关的透光和反射、塑料雨水响应 |
| Glass | 镜片 | 较窄高光与边缘反射 |
| SheerFabric | 薄纱 | 侧面略增厚，默认织物雨水响应 |

单槽示例，保留原有 index、name、texture、face 和 part。在 JSON 中将下列字段加到同一条记录。

```json
{"surface":"TransparentPlastic","opacity":0.25,"cutoff":0.35,"textureAlpha":true,"side":"Double"}
```

opacity 为 0 到 1，null 表示继承。cutoff 需大于 0 且不超过 1。side 可选 Auto、Double、Front。Auto 沿用 PMX 双面标记。纹理透明和材质不透明度相乘。硬边裁切默认阈值为 0.35。完全透明的槽保留并提示核查，不会自动跳过网格。纠正贴图路径后重新 Scan 查看建议。

## 检测依据与限制

- [UnityMMDTools 的 PMXMaterialBuilder](https://github.com/CandidumGames/UnityMMDTools/blob/db35d9cb80ad57a8b2cbd40ad737a3c7bbe2d6c4/Runtime/PMX/PMXMaterialBuilder.cs) 中 DetectAlphaJob 和 SampleAlpha 已移植到 Author/materials.py。使用 Blender 的原始图片解码和 NumPy，按槽采样实际顶点和三角形中心，处理 V 轴和重复 UV。保留 MIT 声明和许可。无需在玩家端安装 UnityMMDTools、Burst 或 Bullet。
- 采样和模式判断只在制作期运行。采样统计为近似值，小面积孔洞可能漏检，非透明遮罩可能被误判。Inspection.json 的 surfaces 保留原 RGBA、双面标志、镜面参数、球面贴图名和模式、Toon 引用。球面贴图、专用 Toon、MME 和材质 Morph 没有自动还原。当前没有屏幕折射或多层透明的逐像素排序。需要加色特效时另做专属配方。
- 测试入口为 Blender 的 Tests/PmxMaterials.py 与 Unity 菜单 CharacterBridge → 检查工具 → 验证 PMX 透明材质。Verify 检查打包后的展示材质、双面、贴图 Alpha 开关、透明队列、深度写入和 Portrait 参数复制。
