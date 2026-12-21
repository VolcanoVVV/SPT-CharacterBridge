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
 [string]$FikaDll
)
$ErrorActionPreference='Stop'
$steps=@{'扫描'='Scan';'构建'='Build';'重打包'='Repack';'验证'='Verify';'客户端'='Client'}
if($steps.ContainsKey($Step)){$Step=$steps[$Step]}
$labels=@{Scan='扫描模型';Build='构建角色';Repack='重新打包';Verify='回读验证';Client='编译客户端'}
Write-Host "【角色制作】$Role  ·  $($labels[$Step])"
function Require-File([string]$Name,[string]$Path){
 if(!$Path -or !(Test-Path -LiteralPath $Path -PathType Leaf)){throw "缺少 $Name，请检查文件路径或环境变量（$Path）"}
}
function Invoke-KitBuild([string]$Project,[string[]]$Extra){
 & dotnet build $Project -c Release --nologo "-p:GameDir=$GameDir" @Extra
 if($LASTEXITCODE){throw "编译失败，请检查上面的第一条错误。项目为 $Project"}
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
 $stage='Stage/BepInEx/plugins/CharacterBridge'
 if($Step -in 'Client','Build','Repack'){
  Require-File GameDir "$GameDir/EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll"
  Require-File SPT "$GameDir/BepInEx/plugins/spt/spt-custom.dll"
  Invoke-KitBuild 'Client/CharacterBridge.csproj' @()
  New-Item -ItemType Directory -Path $stage -Force | Out-Null
  Copy-Item Client/bin/Release/netstandard2.1/CharacterBridge.dll $stage -Force
  Copy-CbNotices (Join-Path $root $stage)
  if($FikaDll){
   Invoke-KitBuild 'Fika/CharacterBridge.Fika.csproj' @("-p:FikaDll=$FikaDll")
   Copy-Item Fika/bin/Release/netstandard2.1/CharacterBridge.Fika.dll Build/ -Force
   Copy-CbNotices (Join-Path $root 'Build')
  }
  if($Step -eq 'Client'){Write-Host "客户端编译完成，文件位于 $stage";return}
  Require-File WTT "$GameDir/SPT_Runtime/user/mods/WTT-ServerCommonLib/WTT-ServerCommonLib.dll"
  Require-File Role "Profiles/$Role.json"
  Invoke-KitBuild "Server/Volcano$Role.csproj" @("-p:SptRoot=$GameDir/SPT_Runtime")
  Copy-Item "Server/bin/Release/net10.0/Volcano$Role.dll" "ServerTemplates/$Role/Volcano-$Role/" -Force
 }
 Require-File Editor $Editor
 $method=if($Step -eq 'Verify'){'Starter.Validate'}else{'Starter.Build'}
 $log="$root/Logs/$method.log"
 $proc=Start-Process -FilePath $Editor -WindowStyle Hidden -PassThru -Wait -ArgumentList @('-batchmode','-force-d3d11','-quit','-projectPath',('"'+$root+'\Unity"'),'-executeMethod',$method,'-logFile',('"'+$log+'"'))
 Select-String -LiteralPath $log -Pattern '^PF |^KIT |error CS|Exception:|Shader error' | Select-Object -Last 22 -ExpandProperty Line
 if(Select-String -LiteralPath $log -Pattern '^Shader error' -Quiet){throw "Unity 报告着色器编译错误，请检查 $log"}
 if($proc.ExitCode -or !(Select-String -LiteralPath $log -Pattern "^KIT VALIDATION PASS $Role$" -Quiet)){throw "Unity 未通过验证，请检查角色编号、Unity 是否占用该项目及日志 $log"}
 if($Step -eq 'Verify'){Write-Host "回读验证通过，详情见 $log";return}
 function Write-KitZip([string]$file,[string[]]$names){
  $dest=Join-Path $root "Build/$file"
  $tmp="$dest.partial-$([guid]::NewGuid())"
  $zip=[IO.Compression.ZipFile]::Open($tmp,'Create')
  try{
   try{
    foreach($n in $names){
     Require-File $n "$stage/$n"
     [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root "$stage/$n"),"BepInEx/plugins/CharacterBridge/$n")
    }
   }finally{$zip.Dispose()}
   Add-CbNoticesToZip $tmp
   [IO.File]::Move($tmp,$dest,$true)
  }finally{
   # The unique temporary archive was created by this invocation only.
   if($env:CB_KEEP_WORKSPACE -ne '1' -and [IO.File]::Exists($tmp)){
    try{
     . (Join-Path $root "Tools/WorkspaceCleanup.ps1")
     Assert-CbIdle $root
     Assert-CbPlainPath $tmp
     Remove-Item -LiteralPath $tmp -ErrorAction Stop
    }catch{Write-Warning "保留构建临时包 $tmp"}
   }
  }
 }
 Assert-CbNoticeArchive (Join-Path $root "Build/$Role-Server.zip")
 $files=@('CharacterBridge.dll','characterbridge-render.bundle','characterbridge-library.bundle')
 Write-KitZip 'CharacterBridge-Client.zip' $files
 Get-FileHash -LiteralPath "Build/$Role-Server.zip","Build/CharacterBridge-Client.zip" | ForEach-Object {"$($_.Hash)  $([IO.Path]::GetFileName($_.Path))"} | Set-Content Build/SHA256.txt -Encoding utf8
 Write-Host '构建与回读完成，压缩包和校验值位于 Build 目录。'
 Get-Content Build/SHA256.txt
}finally{Pop-Location}
