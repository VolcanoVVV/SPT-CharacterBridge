#requires -Version 7.0
[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$RolesDirectory,
 [Parameter(Mandatory)][ValidatePattern('\A[A-Za-z][A-Za-z0-9]{1,29}\z')][string[]]$Id,
 [string]$GameDir=$env:CB_GAME,
 [string]$Editor=$env:CB_UNITY
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
$source=(Resolve-Path -LiteralPath $RolesDirectory).Path.TrimEnd('\','/')
if(!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)){throw 'Set CB_UNITY or pass -Editor'}
if(!$Id.Count -or @($Id|Sort-Object -Unique).Count -ne $Id.Count){throw 'Missing or duplicate ID'}
foreach($role in $Id){
 $dir=Get-Item -LiteralPath "$source/$role" -Force
 if(!$dir.PSIsContainer -or $dir.Name -cne $role -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Invalid role folder $role"}
 foreach($part in Get-ChildItem -LiteralPath $dir.FullName -Force -Recurse){
  if($part.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked input $part"}
 }
}
& "$PSScriptRoot/BuildRoleExtensions.ps1" -Id $Id -GameDir $GameDir
$out=Join-Path $sdk ('Build/Characters/'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
New-Item -Path $out -ItemType Directory | Out-Null
$log="$out/Export.log"
$arguments='-batchmode -quit -force-d3d11 -projectPath "{0}/Unity" -executeMethod PackExporter.PackageRoles -cbRoles "{1}" -cbIds {2} -cbOutput "{3}" -logFile "{4}"' -f $sdk,$source,($Id -join ','),$out,$log
$process=Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode){throw "Unity export failed. See $log"}
$hashes=foreach($role in $Id){
 $zip="$out/$role.zip"
 & "$PSScriptRoot/TestRoleZip.ps1" -Archive $zip -Id $role | Out-Host
 (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash+"  $role.zip"
}
$hashes | Set-Content "$out/SHA256SUMS.txt" -Encoding utf8NoBOM
Write-Output $out
