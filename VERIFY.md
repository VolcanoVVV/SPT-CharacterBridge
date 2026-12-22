# 构建与验证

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

## 舞蹈联机回归测试

指定本机 Fika.Core.dll 后，用以下命令验证命令判定、转盘再次触发、主从时钟、跟跳和停止。测试使用模拟数据包，实际局域网联机和游戏内画面请按[验收清单](SDK/Docs/Dance.md)检查。

```powershell
$env:CB_TEST_FIKA = "$env:CB_GAME/BepInEx/plugins/Fika/Fika.Core.dll"
./Build.ps1 -WithDance -FikaDll $env:CB_TEST_FIKA
dotnet run --project SDK/Tests/Split -c Release "-p:FikaDll=$env:CB_TEST_FIKA"
```
