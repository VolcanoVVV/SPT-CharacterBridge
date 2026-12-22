#requires -Version 7.0
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,[Alias('程序集')][string]$Assembly="$PSScriptRoot/../Stage/BepInEx/plugins/CharacterBridge/CharacterBridge.dll")
$ErrorActionPreference='Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$dir="$GameDir/BepInEx/plugins/CharacterBridgeRoles"
$defs=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
function Add-PublicTypes($types){
 foreach($type in $types){
  if(!$type.IsPublic -and !$type.IsNestedPublic){continue}
  [void]$defs.Add($type.FullName)
  foreach($m in $type.Methods){if($m.IsPublic -or $m.IsFamily -or $m.IsFamilyOrAssembly){[void]$defs.Add("$($m.HasThis) $($m.FullName)")}}
  foreach($field in $type.Fields){if($field.IsPublic -or $field.IsFamily -or $field.IsFamilyOrAssembly){[void]$defs.Add($field.FullName)}}
  if($type.HasNestedTypes){Add-PublicTypes $type.NestedTypes}
 }
}
$main=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $Assembly).Path)
try{Add-PublicTypes $main.MainModule.Types}finally{$main.Dispose()}
$files=@(Get-ChildItem -LiteralPath $dir -Filter 'LocalRole.*.dll' -File -Recurse)
foreach($file in $files){
 $dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($file.FullName)
 try{
  $count=0
  foreach($type in $dll.MainModule.GetTypeReferences()){
   if($type.Scope.Name -eq 'CharacterBridge' -and !$defs.Contains($type.FullName)){throw "缺少公开类型 $type"}
  }
  foreach($member in $dll.MainModule.GetMemberReferences()){
   if($member.DeclaringType.Scope.Name -ne 'CharacterBridge'){continue}
   $key=$member.FullName
   if($member -is [Mono.Cecil.MethodReference]){$key="$($member.HasThis) $key"}
   if(!$defs.Contains($key)){throw "$($file.Name) 缺少公开成员 $key"}
   $count++
  }
  Write-Output "ABI PASS $($file.Name) references=$count"
 }finally{$dll.Dispose()}
}
Write-Output "ABI scanned $($files.Count)"
