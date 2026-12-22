#requires -Version 7.0
[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Archive,
 [Parameter(Mandatory)][string]$Id
)
$ErrorActionPreference='Stop'
$sdk=Split-Path -Parent $PSScriptRoot
$validate="$sdk/Tools/TestRoleZip.ps1"
& $validate -Archive $Archive -Id $Id
$prefix="BepInEx/plugins/CharacterBridgeRoles/$Id/"
$expected=$prefix+"LocalRole.$Id.dll"
$work=Join-Path $sdk ('Logs/RoleZipTests/'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$source=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try{
 if(!$source.GetEntry($expected)){throw 'Use a package containing a registered client extension.'}
 foreach($case in 'valid','missing','wrongId','tampered','missingLicense','extraDll','serverDll'){
  $path=Join-Path $work "$case.zip"
  $zip=[IO.Compression.ZipFile]::Open($path,'Create')
  try{
   foreach($entry in $source.Entries){
    $key=$entry.FullName
    if($case -eq 'missing' -and $key -ceq $expected){continue}
    if($case -eq 'missingLicense' -and $key -ceq ($prefix+'LICENSE.md')){continue}
    if($case -eq 'wrongId' -and $key -ceq $expected){$key='BepInEx/plugins/CharacterBridgeRoles/Other/LocalRole.Other.dll'}
    $out=$zip.CreateEntry($key).Open()
    $inStream=$entry.Open()
    try{
     # Metadata validation only. Keep these fixtures independent of the size of the original models.
     if($key.EndsWith('.bundle')){$out.WriteByte(1);continue}
     if($case -eq 'tampered' -and $key -ceq $expected){$out.WriteByte($inStream.ReadByte() -bxor 1)}
     $inStream.CopyTo($out)
    }finally{$out.Dispose();$inStream.Dispose()}
   }
   if($case -eq 'extraDll'){[void]$zip.CreateEntry($prefix+'Other.dll')}
   if($case -eq 'serverDll'){[void]$zip.CreateEntry("SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$Id/LocalRole.$Id.dll")}
  }finally{$zip.Dispose()}
  $errorMessage=$null
  try{& $validate -Archive $path -Id $Id | Out-Null}catch{$errorMessage=$_.Exception.Message}
  if(($case -eq 'valid') -eq [bool]$errorMessage){throw "Unexpected result for $case $errorMessage"}
  Write-Host "ROLE EXTENSION TEST PASS $case $errorMessage"
 }
}finally{$source.Dispose()}
