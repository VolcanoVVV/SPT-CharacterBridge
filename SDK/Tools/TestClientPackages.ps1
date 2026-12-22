#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [string]$GameDir=$env:CB_GAME,
    [switch]$WithDance,
    [switch]$WithFika,
    [switch]$WithRoles,
    [switch]$CoreOnly
)
$ErrorActionPreference='Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
. "$PSScriptRoot/CBLicenses.ps1"
$version=(Get-Content "$PSScriptRoot/../VERSION" -Raw).Trim()
$core='BepInEx/plugins/CharacterBridge'
$dance='BepInEx/plugins/CharacterBridge.Dance'
$expected=@{Core=@("$core/CharacterBridge.dll","$core/CharacterBridge.API.dll","$core/characterbridge-render.bundle")}
if(!$CoreOnly){$expected.Core+='SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll'}
if($WithDance){$expected.Dance=@("$dance/CharacterBridge.Dance.dll","$dance/characterbridge-library.bundle","$dance/characterbridge-preview.bundle")}
if($WithFika){
    $expected.Fika=@("$core/CharacterBridge.Fika.dll")
    if($WithDance){$expected.DanceFika=@("$dance/CharacterBridge.Dance.Fika.dll")}
}
if($WithRoles){
    $expected.Roles=@('BepInEx/plugins/CharacterBridgeRoles/LICENSE.md')
    foreach($role in 'Appraiser','Daniya','Evelyn','Lacrimosa','Lumine','Luxier','Perlica','Yvonne'){
        $expected.Roles+="BepInEx/plugins/CharacterBridgeRoles/LocalRole.$role.dll"
    }
}
if(@(Get-ChildItem -LiteralPath $Directory -File -Filter '*.zip').Count -ne $expected.Count){throw 'Unexpected package count'}
foreach($name in $expected.Keys){
    $file=Join-Path $Directory "Volcano-CharacterBridge-$name-$version.zip"
    Assert-CbNoticeArchive $file
    $zip=[IO.Compression.ZipFile]::OpenRead($file)
    try {
        $entries=@($zip.Entries | Where-Object FullName -NotLike 'CharacterBridge-Licenses/*')
        if(Compare-Object $expected[$name] $entries.FullName -CaseSensitive){throw "Invalid files in $file"}
        foreach($entry in $entries){
            if(!$entry.Length){throw "Empty $entry"}
            if($entry.Name -notlike '*.dll'){continue}
            $stream=$entry.Open()
            $buffer=[IO.MemoryStream]::new()
            try {
                $stream.CopyTo($buffer)
                $buffer.Position=0
                $assembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($buffer)
                $module=$assembly.MainModule
                $refs=$module.AssemblyReferences.Name
                $types=$module.Types.Name
                if($name -notin 'Dance','DanceFika'){
                    if($refs -like 'CharacterBridge.Dance*' -or $types -match '^(ActionBus|DancePlugin|DanceInput|DanceV3|DanceOrbit|WheelState|LoopVoice|Library|Emote|HostDance|ActionPreview)$'){
                        throw "Dance dependency in $entry"
                    }
                }elseif($name -eq 'Dance'){
                    if('CharacterBridge' -notin $refs -or 'Fika.Core' -in $refs){throw "Invalid dependencies in $entry"}
                    foreach($type in 'DancePlugin','ActionBus','DanceInput','WheelState','DanceOrbit','LoopVoice','ActionPreview'){
                        if($type -notin $types){throw "Missing $type"}
                    }
                }elseif('CharacterBridge.Dance' -notin $refs -or 'DanceV3' -notin $types){throw "Missing dance relay in $entry"}
                if($entry.Name -eq 'CharacterBridge.dll' -and $module.Resources.Count -ne 5){throw 'Invalid core resource count'}
                $assembly.Dispose()
            }finally{$stream.Dispose();$buffer.Dispose()}
        }
        Write-Host "PACKAGE PASS $name"
    }finally{$zip.Dispose()}
}
