# 客户端可选适配

核心使用原生 EFT 组件和已验证的角色包。无外部模组时，预览适配列表为空。工坊换装、装备幻化、预览刷新、角色骨骼和 Portrait 不依赖额外插件。

- `OptionalPlugins.cs` 集中查询可选插件。独立镜片插件存在时让出镜片绘制。外部设置窗口仅在打开工坊时尝试连接，接口变化只关闭该联动。
- `PreviewAdapters.cs` 提供内部适配接口。新适配在本目录实现 `PreviewAdapters.Register`，按已核实的插件标识与版本创建实例。编译时不要引用缺失的第三方类型。独立插件的强类型适配应另建可选程序集。
- 原生预览优先。当原生查找失败，`FindView` 可以返回归属明确、已激活的原生角色视图。禁止把一个角色绑定到另一个玩家的骨架。整身装配仍要求加载完成且蒙皮属于该视图的 PlayerBody。
- 确认外观切换并刷新原生预览后通知 `AppearanceChanged`。处理程序不得再次发起换装或写档。禁用或异常时释放事件与补丁。不要每帧反射扫描或执行角色包中的代码。

## 外部视角

原生第三人称始终由核心负责。ExternalViewAdapters 只在加载了 `com.terkoiz.freecam` 1.4.9 时识别该插件的 FreeCamera 状态。已核对本机插件会先设置玩家视角，再设置身体视角。适配器只读，不修改摄像机或玩家视角。未安装、版本不匹配和停用时不扩大适配范围。托管测试覆盖这些分支，游戏内切换和恢复仍需实测。

## 待有 5.0 实现后验证

| 项目 | 后续核查 |
| --- | --- |
| [SPT-Menu-Overhaul](https://github.com/emilanderss0n/SPT-Menu-Overhaul/) | 菜单视图归属、相机重用及退出后的解绑 |
| [SPT-LiveGearPreview](https://github.com/SakurabaMio/SPT-LiveGearPreview) | 装备预览刷新、重复调用和换装恢复 |
| [WTT-CommonLib](https://github.com/WelcomeToTarkov/WTT-CommonLib/) | 先核实是否需要客户端适配。资源注册仍由服务端负责 |

以上三项均未启用专用适配。4.1 的 MenuPlayerPoser 是游戏类型，按宿主骨骼计算阴影和更新原生 PlayerModelView 均保留。无需按模组名猜测相机、插件 GUID 或方法签名。
