#requires -Version 7.0
[CmdletBinding()]
param(
 [string]$GameDir=$env:CB_GAME,
 [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string]$Role='Nova01',
 [ValidateRange(1025,65535)][int]$Port=27943
)
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $GameDir).Path SPT_Runtime
$zip=Join-Path $PSScriptRoot "Build/$Role-Server.zip"
if(!(Test-Path $zip)){throw '请先构建角色，再执行隔离服注册验证'}
$dest=Join-Path $PSScriptRoot ("LocalTest/"+[guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path "$dest/SPT_Runtime/user/mods" -Force | Out-Null
Write-Host "隔离服测试目录 $dest"
$test="$dest/SPT_Runtime"
Get-ChildItem -LiteralPath $src -File | Where-Object {$_.Extension -in '.exe','.dll','.json','.pdb'} | Copy-Item -Destination $test
Copy-Item -LiteralPath "$src/SPT_Data" -Destination $test -Recurse
Copy-Item -LiteralPath "$src/user/mods/WTT-ServerCommonLib" -Destination "$test/user/mods" -Recurse
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$dest)
$config="$test/SPT_Data/configs/http.json"
$c=Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
$c.ip=$c.backendIp='127.0.0.1'
$c.port=$c.backendPort=$Port
$c | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $config -Encoding utf8
$log="$dest/registration.log"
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

