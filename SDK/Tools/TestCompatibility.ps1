#requires -Version 7.0
[CmdletBinding()]
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,[Alias('编辑器')][string]$Editor=$env:CB_UNITY,[Alias('工程')][string]$Project="$PSScriptRoot/../Unity",
 [Alias('入口')][string]$Method="CBCompatibilityTests.Run",[Alias('预期角色数')][int]$Expected=0)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/CheckVersion.ps1"
$env:CB_GAME=(Resolve-Path $GameDir).Path
$env:UseSharedCompilation='false'
& dotnet run --project "$PSScriptRoot/../Tests/Compatibility/CompatibilityTests.csproj" -c Release
if($LASTEXITCODE){throw '接口或设置迁移测试失败'}
if(Test-Path -LiteralPath "$GameDir/BepInEx/plugins/CharacterBridgeRoles"){
 & "$PSScriptRoot/TestExtensionAbi.ps1" -GameDir $GameDir
}
$proj=(Resolve-Path -LiteralPath $Project).Path
if($Method -notmatch '^[a-zA-Z0-9_.]+$'){throw '入口名称无效'}
$log=Join-Path (Split-Path $proj -Parent) ('compat-'+[guid]::NewGuid().ToString('N')+'.log')
$arguments='-batchmode -quit -force-d3d11 -projectPath "{0}" -executeMethod {1} -logFile "{2}"' -f $proj,$Method,$log
$process=Start-Process $Editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
$lines=Get-Content -LiteralPath $log
$pass=@($lines|Where-Object {$_ -match '^ROLE PASS '}).Count
if($process.ExitCode -ne 0 -or ($lines -match 'Shader error|error CS|Exception:') -or
 !($lines -contains "COMPATIBILITY PASS $pass") -or ($Expected -and $pass -ne $Expected)){throw "请检查日志 $log"}
Write-Output "COMPATIBILITY PASS $pass $log"
