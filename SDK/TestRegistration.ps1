#requires -Version 7.4
[CmdletBinding()]
param(
 [Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
 [Alias('角色')][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string[]]$Role=@('Perlica','Daniya'),
 [Parameter(Mandatory)][string]$Archives,
 [ValidateRange(1025,65535)][Alias('端口')][int]$Port=27943,
 [Alias('保留测试')][switch]$KeepTest
)
$ErrorActionPreference='Stop'
$GameDir=(Resolve-Path -LiteralPath $GameDir).Path
$src=Join-Path $GameDir SPT_Runtime
$fixture=$null
& "$PSScriptRoot/Tools/TestRegistration5.ps1" -GameDir $GameDir -Archives $Archives -Roles $Role -Result ([ref]$fixture)
if (!$fixture) { throw 'No verified data fixture' }
$probe="$PSScriptRoot/Tests/ServerProbe"
& dotnet build "$probe/ServerProbe.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'Test probe build failed' }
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
if ($KeepTest -or $env:CB_KEEP_WORKSPACE -eq '1') { New-Item -ItemType File -Path "$dest/.cb-keep" | Out-Null }
New-Item -ItemType File -Path "$dest/.cb-fixture" | Out-Null
Assert-CbPlainPath "$src/SPT_Data" -IgnorePins
if (Get-ChildItem -LiteralPath "$src/SPT_Data" -Force -Recurse -Attributes ReparsePoint | Select-Object -First 1) {
 throw 'Linked SPT_Data not supported'
}
Get-ChildItem -LiteralPath $src -File | Where-Object {$_.Extension -in '.exe','.dll','.json','.pdb'} | ForEach-Object {
 Assert-CbPlainPath $_.FullName -IgnorePins
 Copy-Item -LiteralPath $_.FullName -Destination $test
}
Copy-Item -LiteralPath "$src/SPT_Data" -Destination $test -Recurse
# Only the tested mod and its role data. Never copy the synthetic or installed profiles.
Copy-Item -LiteralPath "$fixture/SPT_Runtime/user/mods/CharacterBridge.Server" -Destination "$test/user/mods" -Recurse
$probeDest=New-Item -ItemType Directory -Path "$test/user/mods/CharacterBridge.ServerProbe"
Copy-Item -LiteralPath "$probe/bin/Release/net10.0/CharacterBridge.ServerProbe.dll" -Destination $probeDest.FullName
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
$p=Start-Process "$test/SPT.Server.exe" -WorkingDirectory $test -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$dest/errors.log" -Environment @{CB_TEST_HOST_ID=$id}
if (!$p.WaitForExit(120000)) { throw "Host test timeout. Inspect PID $($p.Id) and $log. Process retained." }
$p.WaitForExit()
if ($p.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -SimpleMatch "[CB.TestOnly] host started $id," -Quiet) -or
    (Select-String -LiteralPath $log -SimpleMatch 'CB701' -Quiet)) { throw "Server failed. Inspect $log" }
foreach ($item in $Role) {
 $rows=@(Select-String -LiteralPath $log -SimpleMatch "Volcano.$item] Customizations 6/6, Ragman offers 2/2.")
 if ($rows.Count -ne 1) { throw "Expected one registration for $item. Inspect $log" }
 Write-Host $rows[0].Line
}
Write-Host "SPT HOST PASS. Normal exit $($p.ExitCode)"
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
