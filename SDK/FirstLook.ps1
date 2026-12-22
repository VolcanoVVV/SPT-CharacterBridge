#requires -Version 7.0
<#
.SYNOPSIS
首次构建后检查、预览和启用材质工作室风格。见 Docs/AI角色制作工作流.md。
#>
[CmdletBinding()]
param(
 [Parameter(Mandatory)][ValidateSet('Inspect','Preview','Publish','Compare','检查','预览','发布','比较')][Alias('步骤')][string]$Step,
 [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][Alias('角色')][string]$Role,
 [Alias('编辑器')][string]$Editor=$env:CB_UNITY
)
$ErrorActionPreference='Stop'
if (!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)) { throw '请设置 CB_UNITY 或 -Editor 为 Unity.exe 路径' }
$project=Join-Path $PSScriptRoot 'Unity'
if (!(Test-Path -LiteralPath "$project/Assets/Recipes/$Role/Recipe.asset")) { throw '请先完成构建，核对角色编号' }
$names=@{'检查'='Inspect';'预览'='Preview';'发布'='Publish';'比较'='Compare'}
if($names.ContainsKey($Step)){$Step=$names[$Step]}
$method=$Step.Substring(0,1).ToUpperInvariant()+$Step.Substring(1).ToLowerInvariant()
$logs=Join-Path $PSScriptRoot 'Logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$log=Join-Path $logs "FirstLook-$method-$([guid]::NewGuid().ToString('N')).log"
$unityArgs=@('-batchmode','-force-d3d11','-quit','-projectPath',('"'+$project+'"'),
 '-executeMethod',"CBFirstLook.$method",'-logFile',('"'+$log+'"'))
$prior=$env:CB_ROLE
try {
 $env:CB_ROLE=$Role
 $p=Start-Process -FilePath $Editor -WindowStyle Hidden -Wait -PassThru -ArgumentList $unityArgs
 if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $log)) { throw "Unity 执行失败 ($($p.ExitCode))，检查 $log" }
 $marker=Select-String -LiteralPath $log -SimpleMatch "FIRSTLOOK $($method.ToUpperInvariant()) $Role " -CaseSensitive
 if (!$marker) { throw "未找到完成标记，请查看 $log" }
 Write-Host "角色 $Role 处理完成。详细参数见日志。"
 Write-Verbose $marker.Line
 Write-Host "Unity 日志 $log"
} finally {
 $env:CB_ROLE=$prior
}
