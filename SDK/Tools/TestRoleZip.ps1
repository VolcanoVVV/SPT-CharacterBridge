#requires -Version 7.0
param([Parameter(Mandatory)][Alias('压缩包')][string]$Archive,[Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][Alias('角色')][string]$Id,[switch]$DataOnly)
$ErrorActionPreference='Stop'
$root="SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$Id/"
$extensions=Get-Content -LiteralPath "$PSScriptRoot/RoleExtensions.txt"
if($Id -in $extensions -and $Id -cnotin $extensions){throw "角色 ID 大小写错误 $Id"}
$expected=@{}
if($Id -cin $extensions){
 $client="BepInEx/plugins/CharacterBridgeRoles/$Id"
 $projects="$PSScriptRoot/../../RolePacks"
 $expected["$client/LocalRole.$Id.dll"]="$projects/$Id/bin/Release/netstandard2.1/LocalRole.$Id.dll"
 $expected["$client/LICENSE.md"]="$projects/LICENSE.md"
}
. "$PSScriptRoot/CBLicenses.ps1"
Assert-CbNoticeArchive (Resolve-Path -LiteralPath $Archive).Path
$zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive))
try{
 $set=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 foreach($item in $zip.Entries){
  $p=$item.FullName
  if(!$set.Add($p) -or $p -match '\\|:|(^|/)\.\.?(/|$)|//|[ .](/|$)|[\x00-\x1f]'){throw "角色压缩包条目无效 $p"}
  if($p -cin $expected.Keys){
   if($DataOnly){$expected.Remove($p);continue}
   $trusted=Get-Item -LiteralPath $expected[$p] -ErrorAction Stop
   if($item.Length -ne $trusted.Length -or !$item.Length){throw "扩展长度不匹配 $p"}
   $stream=$item.Open()
   try{$actual=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
   if($actual -ne (Get-FileHash -LiteralPath $trusted.FullName -Algorithm SHA256).Hash){throw "扩展校验失败 $p"}
   $expected.Remove($p)
   continue
  }
  if($p.StartsWith('CharacterBridge-Licenses/',[StringComparison]::Ordinal)){continue}
  if(!$p.StartsWith($root,[StringComparison]::Ordinal) -or $p.Substring($root.Length) -cnotmatch '\A(Voices\.json|bundles\.json|CharacterBridge\.Server\.json|db/.+\.json|bundles/.+\.bundle|.+\.(?i:txt|md))\z'){
   throw "禁止的角色包条目 $p"
  }
 }
 # An isolated data-only test may omit the entire client pair. A partial
 # pair is always invalid, and release checks still require both files.
 if($expected.Count -and !($DataOnly -and $expected.Count -eq 2)){throw "缺少对应角色扩展或许可 $($expected.Keys -join ', ')"}
 foreach($rel in @('bundles.json',('bundles/characterbridge/'+$Id.ToLowerInvariant()+'.bundle'),'CharacterBridge.Server.json')){
  if(!$set.Contains($root+$rel)){throw "缺少 $rel"}
 }
 if(!$set.Contains('CharacterBridge-Licenses/SHA256SUMS.txt')){throw '缺少第三方声明'}
 function Read-BridgeEntry([string]$Name){
  $entry=$zip.GetEntry($root+$Name)
  if(!$entry -or $entry.Length -gt 1048576){throw "元数据无效 $Name"}
  $reader=[IO.StreamReader]::new($entry.Open())
  try{return ($reader.ReadToEnd()|ConvertFrom-Json -Depth 24)}finally{$reader.Dispose()}
 }
 $lower=$Id.ToLowerInvariant()
 $index=Read-BridgeEntry 'bundles.json'
 $keys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 foreach($row in $index.manifest){
  if(!$keys.Add($row.key) -or $row.key -cnotmatch '^[a-z0-9_]+(/[a-z0-9_]+)+\.bundle$' -or
   !$zip.GetEntry($root+'bundles/'+$row.key)){throw "资源重复或缺失 $($row.key)"}
 }
 & {
  $doc=Read-BridgeEntry 'CharacterBridge.Server.json'
  if($doc.id -cne $Id -or $doc.version -ne 1){throw '注册信息无效'}
  $required=@("characterbridge/$lower.bundle")
  foreach($part in 'head','top','hands','bottom'){$required+="volcano_$lower/$part.bundle"}
  foreach($key in $required){if(!$keys.Contains($key)){throw "清单缺少键 $key"}}
  $deps=@{};$seen=@{}
  if($set.Contains($root+'Voices.json')){
   $v=Read-BridgeEntry 'Voices.json'
   $seen=@{}
   if($v.version -ne 1 -or $v.voices -isnot [array] -or $v.voices.Count -notin (1..16)){throw "语音清单无效"}
   foreach($item in $v.voices){
    if($item.id -cnotmatch '\A[0-9a-f]{24}\z' -or $item.id -eq ('0'*24) -or $seen[$item.id] -or $item.key -cnotmatch '\A[a-z][a-z0-9]{0,19}\z' -or
      [string]::IsNullOrWhiteSpace($item.label) -or $item.label.Length -gt 48 -or $item.label -match '[<>\p{Cc}]' -or ($null -ne $item.separateAudio -and $item.separateAudio -isnot [bool])){throw '语音条目无效'}
    $seen[$item.id]=$true
    $stem="voices/cbv_"+$lower+"_"+$item.key
    $voice=$stem+"_voice.bundle";$audio=$stem+"_audio.bundle"
    if($voice -cin $required){throw '语音键重复'}
    $required+=$voice
    if($item.separateAudio){$required+=$audio;$deps[$voice]=$audio}
   }
  }
  foreach($row in $index.manifest){
   if($row.dependencyKeys -isnot [array] -or $row.dependencyKeys.Count -ne [int]$deps.ContainsKey($row.key) -or
     ($deps.ContainsKey($row.key) -and $row.dependencyKeys[0] -cne $deps[$row.key]) -or $zip.GetEntry($root+'bundles/'+$row.key).Length -le 0){throw "依赖或资源无效 $($row.key)"}
  }
  foreach($entry in $zip.Entries){if($entry.FullName.StartsWith($root+'bundles/') -and !$keys.Contains($entry.FullName.Substring($root.Length+8))){throw '存在未注册的资源'}}
  foreach($key in $required){if(!$keys.Contains($key)){throw "清单缺少键 $key"}}
  foreach($key in $keys){if($key -cnotin $required -and $key -cne "characterbridge/actions/$lower.bundle"){throw "清单包含未知键 $key"}}
  $heads=Read-BridgeEntry "db/CustomHeads/$lower.json"
  $outfit=Read-BridgeEntry "db/CustomClothing/$lower.json"
  $headId=$heads.PSObject.Properties.Name|Select-Object -First 1
  if($headId -cnotmatch '\A[0-9a-f]{23}0\z'){throw '头部 ID 无效'}
  $prefix=$headId.Substring(0,23)
  foreach($part in $outfit){
   if($part.type -ceq 'top'){
    if($part.suiteId -cne ($prefix+'1') -or $part.outfitId -cne ($prefix+'2') -or $part.topId -cne ($prefix+'3') -or $part.handsId -cne ($prefix+'4')){throw '上装 ID 无效'}
   }elseif($part.type -ceq 'bottom'){
    if($part.suiteId -cne ($prefix+'5') -or $part.outfitId -cne ($prefix+'6') -or $part.bottomId -cne ($prefix+'7')){throw '下装 ID 无效'}
   }else{throw '服装类型无效'}
  }
  if(@($outfit.type|Sort-Object -Unique).Count -ne 2){throw '整套服装不完整'}
  if($seen){foreach($vId in $seen.Keys){if($vId.StartsWith($prefix)){throw '语音 ID 与角色记录冲突'}}}
  if(@($heads.PSObject.Properties).Count -ne 1 -or @($outfit).Count -ne 2){throw '头部或服装数据无效'}
 }
 if($DataOnly){Write-Output "ROLE DATA PASS $Id (client extension excluded)"}
 else{Write-Output "ROLE ARCHIVE PASS $Id"}
}finally{$zip.Dispose()}
