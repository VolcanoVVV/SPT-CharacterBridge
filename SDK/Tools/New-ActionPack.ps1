[CmdletBinding()]
param(
 [Parameter(Mandatory)][ValidatePattern('^[a-z0-9][a-z0-9_-]{0,47}$')][Alias('动作包')][string]$Pack,
 [Alias('编辑器')][string]$Editor=$env:CB_UNITY,
 [Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
 [Alias('使用已有资源包')][switch]$UseBuiltBundle
)
$ErrorActionPreference='Stop'
if($Pack -cnotmatch '^[a-z0-9][a-z0-9_-]{0,47}$'){throw '动作包编号使用小写字母、数字、下划线和连字符，首字符为小写字母或数字'}
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'Tools/CBLicenses.ps1')
$src="$root/ActionPacks/$Pack"
$dst="$root/Build/Books/$Pack"
New-Item -ItemType Directory -Force $dst|Out-Null
if(!(Test-Path -LiteralPath "$src/Emotes.json")){throw '找不到动作清单 Emotes.json'}
if(!$UseBuiltBundle){
 $old=$env:CB_BOOK
 try{
  $env:CB_BOOK=$Pack
  $p=Start-Process -FilePath $Editor -ArgumentList @('-batchmode','-quit','-projectPath',('"'+$root+'\Unity"'),'-executeMethod','ActionBookBuilder.Run','-logFile',('"'+$dst+'\book.log"')) -WindowStyle Hidden -PassThru -Wait
  if($p.ExitCode -ne 0 -or !(Select-String -Path "$dst/book.log" -SimpleMatch "CB BOOK PASS $Pack " -Quiet)){throw "请检查动作库日志 $dst/book.log"}
 }finally{$env:CB_BOOK=$old}
}
$server=Join-Path $GameDir 'SPT_Runtime'
if((Get-Item -LiteralPath "$server/SPTarkov.Server.Core.dll").VersionInfo.ProductVersion -notmatch '^5\.0\.0-RELEASE(\+|$)'){throw '将 GameDir 指向 SPT 5.0.0 正式版根目录'}
$name="CB-Actions-$Pack"
$key="characterbridge/actions/cb-actions-$Pack.bundle"
$work=Join-Path $dst ([guid]::NewGuid().ToString('N'))
$folder="$work/payload/SPT_Runtime/user/mods/$name"
New-Item -ItemType Directory "$folder/bundles/characterbridge/actions"|Out-Null
Copy-Item -LiteralPath "$dst/cb-actions-$Pack.bundle" -Destination "$folder/bundles/$key"
$manifest=@{manifest=@(@{key=$key;dependencyKeys=@()})}|ConvertTo-Json -Depth 6
function Save-Source([string]$File,[string]$Content){
 [IO.File]::WriteAllText($File,$Content,[Text.UTF8Encoding]::new($false))
}
Save-Source "$folder/bundles.json" $manifest
$project=@'
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><Version>1.0.0</Version><DebugType>none</DebugType><NuGetAudit>false</NuGetAudit></PropertyGroup>
<ItemGroup>
<Reference Include="SPTarkov.Server.Core"><HintPath>$(ServerRoot)\SPTarkov.Server.Core.dll</HintPath><Private>false</Private></Reference>
<Reference Include="SemanticVersioning"><HintPath>$(ServerRoot)\SemanticVersioning.dll</HintPath><Private>false</Private></Reference>
</ItemGroup></Project>
'@
$source=@'
using System.Collections.Generic;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SemanticVersioning;
namespace CharacterBridge.Books;
public record Metadata:IModMetadata {
 public string ModGuid {get;init;}="com.characterbridge.actions.PACK_ID";
 public string Name {get;init;}="CharacterBridge Actions PACK_ID";
 public string Author {get;init;}="CharacterBridge SDK";
 public Version Version {get;init;}=new("1.0.0");
 public Range SptVersion {get;init;}=new("~5.0.0");
 public string License {get;init;}="GPL-3.0-only";
 public Dictionary<string,Range>? ModDependencies {get;init;}
 public string? Url {get;init;}
 public List<string>? Contributors {get;init;}
 public List<string>? Incompatibilities {get;init;}
 public bool HasPrepatcher {get;init;}
}
'@
Save-Source "$work/$name.csproj" $project
Save-Source "$work/Metadata.cs" ($source.Replace("PACK_ID",$Pack))
dotnet build "$work/$name.csproj" -c Release --nologo "-p:ServerRoot=$server"
if($LASTEXITCODE -ne 0){throw '动作包元数据编译失败'}
Copy-Item -LiteralPath "$work/bin/Release/net10.0/$name.dll" -Destination $folder
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip="$dst/$name.zip"
$tmp="$work/$name.zip"
[IO.Compression.ZipFile]::CreateFromDirectory("$work/payload",$tmp)
Add-CbNoticesToZip $tmp
if(Test-Path $zip){[IO.File]::Replace($tmp,$zip,"$work/previous.zip")}else{[IO.File]::Move($tmp,$zip)}
Write-Output $zip
