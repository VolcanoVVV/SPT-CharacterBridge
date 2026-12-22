#requires -Version 7.0
[CmdletBinding()]
param(
 [Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
 [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][Alias('角色')][string]$Role='Nova01',
 [ValidateRange(1025,65535)][Alias('端口')][int]$Port=27943,
 [Alias('保留测试')][switch]$KeepTest
)
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $GameDir).Path SPT_Runtime
$zip=Join-Path $PSScriptRoot "Build/$Role-Server.zip"
if(!(Test-Path $zip)){throw '请先构建角色，再执行隔离服注册验证'}
$id=[guid]::NewGuid().ToString("N")
$dest=Join-Path $PSScriptRoot "LocalTest/$id"
$helper=Join-Path $PSScriptRoot "Tools/WorkspaceCleanup.ps1"
$cleanup=$false
if(Test-Path -LiteralPath $helper){
 . $helper
 Assert-CbPlainPath $PSScriptRoot -IgnorePins
 if(Test-Path -LiteralPath "$PSScriptRoot/LocalTest"){Assert-CbPlainPath "$PSScriptRoot/LocalTest" -IgnorePins}
 $cleanup=!$KeepTest -and $env:CB_KEEP_WORKSPACE -ne '1'
}
# A prior or concurrent test must never become ours.
New-Item -ItemType Directory -Path $dest -ErrorAction Stop | Out-Null
New-Item -ItemType Directory -Path "$dest/SPT_Runtime/user/mods" -Force | Out-Null
Write-Host "隔离服测试目录 $dest"
$test="$dest/SPT_Runtime"
Get-ChildItem -LiteralPath $src -File | Where-Object {$_.Extension -in '.exe','.dll','.json','.pdb'} | Copy-Item -Destination $test
Copy-Item -LiteralPath "$src/SPT_Data" -Destination $test -Recurse
& "$PSScriptRoot/Tools/TestRoleZip.ps1" -Archive $zip -Id $Role
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$dest)
$shared="$test/user/mods/CharacterBridge.Server"
if(Test-Path -LiteralPath "$shared/Roles/$Role/CharacterBridge.Server.json"){
 $dll="$PSScriptRoot/Stage/SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll"
 if(!(Test-Path -LiteralPath $dll)){$dll="$src/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll"}
 if(!(Test-Path -LiteralPath $dll)){throw '请先构建或安装共用服务端 CharacterBridge.Server'}
 Copy-Item -LiteralPath $dll -Destination $shared
}
$config="$test/SPT_Data/configs/http.json"
$c=Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
$c.ip=$c.backendIp='127.0.0.1'
$c.port=$c.backendPort=$Port
$c | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $config -Encoding utf8
$log="$dest/registration.log"
$stamp=$null
if($cleanup){
 try{$stamp=Get-CbRegistrationStamp $PSScriptRoot $id}
 catch{Write-Warning "保留测试副本 $($_.Exception.Message)"}
}
$p=Start-Process "$test/SPT.Server.exe" -WorkingDirectory $test -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$dest/errors.log"
try{
 $ok=$false
 for($n=0;$n -lt 90;$n++){
  Start-Sleep -Seconds 1
  if(Select-String -LiteralPath $log -SimpleMatch "Volcano.$Role] Customizations 6/6, Ragman offers 2/2." -Quiet){$ok=$true;break}
  if($p.HasExited){break}
 }
 if(!$ok){throw "未发现注册成功标记，检查日志 $log"}
 Select-String -LiteralPath $log -SimpleMatch "Volcano.$Role]" | Select-Object -ExpandProperty Line
 Write-Host "KIT REGISTRATION PASS"
}finally{if(!$p.HasExited){Stop-Process -InputObject $p}}
# Only reachable after the registration marker and a successful test.
if($stamp -and $p.WaitForExit(10000)){
 try{
  Assert-CbPlainPath $dest
  $proof=[IO.File]::Open("$dest/.cb-verified",'CreateNew','Write','None')
  try{$proof.Write([Text.Encoding]::UTF8.GetBytes("CB1 $id $($stamp.Digest)"))}finally{$proof.Dispose()}
  $result=Invoke-CbCleanup -Project $PSScriptRoot -Id $id -Apply
  Write-Host "隔离测试 $($result.State) 已回收 $($result.Removed) 字节 $($result.Reason)"
 }catch{Write-Warning "保留测试副本 $($_.Exception.Message)"}
}
