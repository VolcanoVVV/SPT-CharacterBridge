# 构建与验证

开源版基于 CharacterBridge 0.8.68.3，使用独立工作目录构建。仓库仅包含通用源码。首次编译请运行根目录的 Build.ps1。它会调用 Unity 生成资源，然后编译 C# 项目。对比验证以资源名称、可加载性和测试结果为准，重新构建的 Unity 二进制文件可能有不同的哈希值。

## 资源回读

[ClientResources.Build](SDK/Unity/Assets/Editor/ClientResources.cs) 使用 Windows 64 位目标。每个包都要能够独立加载。测试按客户端实际读取路径核对 Shader 和文本资产，并检查 Shader 支持状态和编译错误。

| 文件名前缀为 characterbridge- | 用途 | 部署方式 |
| --- | --- | --- |
| edge、eyes、lens、scene、gear | 轮廓、眼部、镜头、场景受光、装备 | 嵌入 CharacterBridge.dll |
| render、library、preview | 通用渲染、动作库、预览卡片 | 放在主插件旁 |

## 在本机复核

在仓库根目录设置 README 中的环境变量。关闭已打开的 SDK 工程，依次运行下列命令。

```powershell
./Build.ps1
foreach ($method in 'EyeSystemTests.Signals','InkDistanceRegression.Check','CBGameShaderTests.Matrix','CBWave25Tests.CheckAll','EF25Tests.CheckAll') {
    $log = Join-Path $PWD "$method.log"
    $arguments = "-batchmode -force-d3d11 -quit -projectPath `"$PWD/SDK/Unity`" -executeMethod $method -logFile `"$log`""
    $p = Start-Process $env:CB_UNITY -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "请检查 $log" }
    Select-String -Path $log -Pattern 'EYE_MODES|EYE_SIGNALS|EF43 CONFIG PASS|CB2 MATRIX PASS|WAVE25 SDK PASS|EF43 SELF PASS'
}
& $env:CB_BLENDER -b --factory-startup --disable-autoexec --python-exit-code 2 --python ./SDK/Tests/PmxMaterials.py
if ($LASTEXITCODE) { throw 'PMX material tests failed' }
```

- 眼部测试覆盖 10,201 组透明度组合，以及 30、60、120 帧率下的动态信号。
- 距离描边测试覆盖旧配置、错误数值、近远端点、相机移动、变焦、正交投影以及预览退出后的设置恢复。
- 鸣潮与终末地测试分别检查烘焙、预览、版本切换和缺图回退。首次运行需等待 Unity 编译着色器。
- Shader 测试检查 15 种预设、30 组场景受光配置下的渲染通道和贴图处理。
- PMX 测试检查 UV 覆盖、平铺、材质标记、手动覆盖和旧版规则。

如需编译 Fika，请在构建时传入自己的 Fika.Core.dll。编译通过只能验证引用和接口。实际联机同步、游戏内展示、角色注册、装备交互和现有存档兼容性需要配合本地游戏及角色资源另行验证。
