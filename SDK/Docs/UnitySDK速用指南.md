# Unity SDK 速用指南

**CharacterBridge 0.8.68.18 · Windows D3D11 · SPT 4.1.6 / EFT 40743**

玩现成角色只需客户端、对应角色包及其依赖。制作新角色才需要 SDK。用 AI 制作时，把同包的《AI 角色制作工作流》、解压后的 SDK、PMX 和参考图一起交给能读写本机文件的 AI。

## 1　准备

- 安装 PowerShell 7、.NET 10 SDK、已激活的 Unity 2022.3.43f1（Windows 构建支持）、Blender 5.3。游戏应已有 BepInEx、SPT 和 WTT-ServerCommonLib。
- 每个角色单独解压一份完整 SDK 到短路径，例如 `D:\CB\Nova01`。保留 PMX 原始贴图目录。双击 `开始制作.html` 可以生成命令。
- 以下命令在 **含 Kit.ps1 的目录** 用同一个 PowerShell 7 窗口执行。改好五个值。编号用 2～30 位英文字母或数字，首位为字母，建好后保持一致。

```powershell
$env:CB_GAME = 'D:\SPT'
$env:CB_UNITY = 'D:\Unity\2022.3.43f1\Editor\Unity.exe'
$env:CB_BLENDER = 'D:\Blender 5.3\blender.exe'
$id = 'Nova01'
$pmx = 'D:\Models\Nova01\model.pmx'
.\Kit.ps1 -Step Scan -Role $id -Pmx $pmx
```

## 2　检查映射并首次构建

打开 `Mapping.html`，载入 `Inspection.json` 和 `Mapping.json`。核对左右手指、腿和脊柱，勾选真正的脸部皮肤，眼睛、眉睫和头发单独保留。检查贴图与眨眼。保存下载结果并替换当前工程的 `Mapping.json`。缺骨先修，只有 `spine_03` 可在上下脊柱确认后留空插值。

关闭占用本工程的 Unity 窗口，再运行以下命令。首次导入会比较慢。

```powershell
.\Kit.ps1 -Step Build -Role $id -Pmx $pmx
```

## 3　把渲染风格写进角色包

1. 用 Unity Hub 打开解压目录里的 **Unity 子目录**。选中 `Assets/Recipes/<ID>/Recipe.asset`，打开 **CharacterBridge → 材质工作室**。
2. 点「自动识别贴图」，确认着色器版本及游戏参考。新角色默认二代，旧风格保留原代际，详见[二代游戏着色器与回退](二代游戏着色器.md)。例「混合光照/鸣潮」。逐槽确认脸、眼睛、头发、皮肤、布料、金属。只有单独的眼白才勾眼白投影。
3. 开启场景光照联动。依次试摄影棚、日间、室内、夜间，切换脸部和全身，每次点「刷新当前草稿预览」。先看脸肩同色、眼白有层次、发梢透明正确。
4. **点「保存并为此角色启用风格」**，确认「下次构建」显示所选预设。仅生成预览预制体不会导出风格。保存并关闭 Unity。

## 4　重打包和验证

```powershell
.\Kit.ps1 -Step Repack -Role $id
.\Kit.ps1 -Step Verify -Role $id
```

看到 `KIT VALIDATION PASS` 和正确编号，再看 `Build/Portrait.png`、`Toon.png`、`Outline.png`。修改 PMX、原贴图或 Mapping 后重新用 **Build**。只改 Unity 配方时用 **Repack**。失败时先查 `Logs/convert.err`、`Logs/Starter.Build.log` 和 `Logs/Starter.Validate.log`。

## 5　安装

退出游戏和服务端。将 **完整客户端 Core.zip** 和 `Build/<ID>-Server.zip` 分别解压到含 `EscapeFromTarkov.exe` 的游戏根目录。检查顶层分别是 `BepInEx`、`SPT_Runtime`。所有角色共用一份核心，保留完整客户端，跳过工程自动生成的简版 `CharacterBridge-Client.zip`。有独立角色扩展时按该包说明另装。

启动后用 **左 Ctrl + F11** 打开角色工坊，也可从 F12 进入。先用默认值看菜单和战局，再调角色页。首发前按 AI 工作流做隔离服注册测试。人物发粉、丢贴图或面部发白时，先核对风格保存、材质分区和独立回读结果。
