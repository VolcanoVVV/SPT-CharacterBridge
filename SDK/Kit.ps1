#requires -Version 7.0
<#
.SYNOPSIS
扫描 PMX、制作角色包、重打包、回读验证或只编译客户端。所有输出写入当前 SDK 副本。
.PARAMETER Step
可选扫描、构建、重打包、验证、客户端。原有英文命令仍可使用。
.PARAMETER Role
角色英文编号。2 到 30 位，以字母开头，只用字母和数字。首次扫描后保持不变。
.PARAMETER Pmx
角色的 PMX 主文件。保留贴图相对路径。
.PARAMETER GameDir
包含 EscapeFromTarkov.exe 的游戏根目录，默认从 CB_GAME 读取。
.PARAMETER Editor
Unity.exe 路径，默认从 CB_UNITY 读取。请先关闭同一项目的 Unity 窗口。
.PARAMETER Blender
blender.exe 路径，默认从 CB_BLENDER 读取。
.PARAMETER WithDance
编译客户端时另生成可选舞蹈包。
.PARAMETER SkipUnity
复用当前副本已生成的客户端资源。
.PARAMETER FikaDll
可选联机扩展的依赖路径。单机用户留空。
.EXAMPLE
./Kit.ps1 -步骤 扫描 -角色 Nova01 -模型 'D:\模型\人物.pmx'
#>
[CmdletBinding()]
param(
 [Alias('步骤')][ValidateSet('Scan','Build','Repack','Verify','Client','扫描','构建','重打包','验证','客户端')][string]$Step='Scan',
 [Alias('角色')][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string]$Role='Nova01',
 [Alias('模型')][string]$Pmx,
 [Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
 [Alias('编辑器')][string]$Editor=$env:CB_UNITY,
 [Alias('建模工具')][string]$Blender=$env:CB_BLENDER,
 [Alias('联机组件')][string]$FikaDll,
 [switch]$WithDance,
 [switch]$SkipUnity
)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/Tools/CheckVersion.ps1"
$steps=@{'扫描'='Scan';'构建'='Build';'重打包'='Repack';'验证'='Verify';'客户端'='Client'}
if($steps.ContainsKey($Step)){$Step=$steps[$Step]}
if ($Step -in 'Build','Repack','Verify') {
 throw 'Unity 6 角色回读请使用 Tools/New-Unity6RoleCheck.ps1 -BuildBundles。完整发行包仍需适配角色插件。旧版制作请使用 4.1-legacy。'
}
$labels=@{Scan='扫描模型';Build='构建角色';Repack='重新打包';Verify='回读验证';Client='编译客户端'}
Write-Host "【角色制作】$Role  ·  $($labels[$Step])"
function Require-File([string]$Name,[string]$Path){
 if(!$Path -or !(Test-Path -LiteralPath $Path -PathType Leaf)){throw "缺少 $Name，请检查文件路径或环境变量（$Path）"}
}
$root=$PSScriptRoot
. (Join-Path $root 'Tools/CBLicenses.ps1')
if($Pmx){$Pmx=(Resolve-Path -LiteralPath $Pmx).Path}
if($GameDir){$GameDir=(Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')}
if($FikaDll){$FikaDll=(Resolve-Path -LiteralPath $FikaDll).Path}
Push-Location $root
try{
 New-Item -ItemType Directory -Path Logs,Build -Force | Out-Null
 if($Step -in 'Scan','Build'){
  Require-File Blender $Blender
  Require-File PMX $Pmx
  if($Step -eq 'Build'){Require-File '映射文件，请先执行扫描' 'Mapping.json'}
  $proc=Start-Process -FilePath $Blender -WindowStyle Hidden -PassThru -Wait -ArgumentList @('-b','--factory-startup','--disable-autoexec','--python-exit-code','2','--python',('"'+$root+'\Author\prepare.py"'),'--',('"'+$Pmx+'"'),$Role,('--'+$Step.ToLowerInvariant())) -RedirectStandardOutput "$root/Logs/convert.log" -RedirectStandardError "$root/Logs/convert.err"
  Get-Content Logs/convert.log -Tail 15
  if($proc.ExitCode){Get-Content Logs/convert.err -Tail 18;throw '模型转换失败，检查 Logs/convert.err 和 Logs/convert.log 最后一条错误。'}
  if($Step -eq 'Scan'){
   Write-Host '扫描完成。打开 Mapping.html 并载入 Inspection.json 和 Mapping.json，检查缺失项后再构建。'
   if(Test-Path PerformancePlan.json){Write-Host '表演编辑器.html 可加载 PerformancePlan.json 与 Audit/Source.json。原始归档不得放入发布包。'}
   return
  }
  if(!(Select-String -Path Logs/convert.log -Pattern 'KIT PREP PASS' -Quiet)){throw '转换未完成，请检查贴图路径、映射和 Logs/convert.log。'}
 }
 if($Step -eq 'Client'){
  & "$root/Tools/BuildClient.ps1" -GameDir $GameDir -Editor $Editor -FikaDll $FikaDll -WithDance:$WithDance -SkipUnity:$SkipUnity
  return
 }
 if($Step -in 'Build','Repack'){
  Require-File Role "Profiles/$Role.json"
  & "$root/Tools/BuildRoleExtensions.ps1" -GameDir $GameDir -Id $Role
 }
 $env:CB_SERVER_MODE='shared'
 Require-File Editor $Editor
 $method=if($Step -eq 'Verify'){'Starter.Validate'}else{'Starter.Build'}
 $log="$root/Logs/$method.log"
 $proc=Start-Process -FilePath $Editor -WindowStyle Hidden -PassThru -Wait -ArgumentList @('-batchmode','-force-d3d11','-quit','-projectPath',('"'+$root+'\Unity"'),'-executeMethod',$method,'-logFile',('"'+$log+'"'))
 Select-String -LiteralPath $log -Pattern '^PF |^KIT |error CS|Exception:|Shader error' | Select-Object -Last 22 -ExpandProperty Line | ForEach-Object {Write-Verbose $_}
 if(Select-String -LiteralPath $log -Pattern '^Shader error' -Quiet){throw "Unity 报告着色器编译错误，请检查 $log"}
 if($proc.ExitCode -or !(Select-String -LiteralPath $log -Pattern "^KIT VALIDATION PASS $Role$" -Quiet)){throw "Unity 未通过验证，请检查角色编号、Unity 是否占用该项目及日志 $log"}
 if($Step -eq 'Verify'){Write-Host "回读验证通过，详情见 $log";return}
 $zip=Join-Path $root "Build/$Role-Server.zip"
 Assert-CbNoticeArchive $zip
 & "$root/Tools/TestRoleZip.ps1" -Archive $zip -Id $Role
 $hash=(Get-FileHash -LiteralPath $zip).Hash
 "$hash  $Role-Server.zip" | Set-Content "Build/$Role-SHA256.txt" -Encoding utf8NoBOM
 Write-Host "角色包 $zip。已按角色 ID 纳入对应扩展，解压到游戏根目录。"
}finally{Pop-Location}
