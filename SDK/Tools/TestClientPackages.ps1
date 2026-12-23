#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [string]$GameDir=$env:CB_GAME,
    [switch]$Foundation,
    [switch]$WithDance,
    [string]$TravelDirectory,
    [switch]$WithFika,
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
$sidecars=@{}
if ($TravelDirectory) {
    if (!$WithDance) { throw 'Travel data without Dance' }
    foreach ($file in Get-ChildItem -LiteralPath $TravelDirectory -Filter '*.xz' -File) {
        if ($file.Name -cnotmatch '^[a-f0-9]{64}\.xz$') { throw "Unexpected travel file $file" }
        $entry="$dance/Travel/$($file.Name)"
        $sidecars[$entry]=(Get-FileHash -LiteralPath $file.FullName).Hash
        $expected.Dance+=$entry
    }
    if (!$sidecars.Count) { throw 'No travel inputs' }
}
if($WithFika){
    $expected.Fika=@("$core/CharacterBridge.Fika.dll")
    if($WithDance){$expected.DanceFika=@("$dance/CharacterBridge.Dance.Fika.dll")}
}
if ($Foundation) {
    $optional = $expected.Dance
    if ($WithFika) { throw 'Unexpected P5 workshop add-on' }
    $expected = @{'IL2CPP-P5-Workshop' = @("$core/CharacterBridge.dll","$core/CharacterBridge.API.dll")}
    if ($WithDance) { $expected.Dance = $optional }
    if (!$CoreOnly) { $expected['IL2CPP-P5-Workshop'] += 'SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll' }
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
            if ($sidecars.ContainsKey($entry.FullName)) {
                $payload=$entry.Open()
                try { $digest=(Get-FileHash -InputStream $payload -Algorithm SHA256).Hash }
                finally { $payload.Dispose() }
                if ($digest -ne $sidecars[$entry.FullName]) { throw "Changed travel payload $entry" }
            }
            if ($Foundation -and $name -eq 'Dance' -and $entry.Name -like '*.bundle') {
                $payload = $entry.Open()
                try { $digest = (Get-FileHash -InputStream $payload -Algorithm SHA256).Hash }
                finally { $payload.Dispose() }
                $receipt = @(Get-Content -LiteralPath "$Directory/Dance.sha256")
                if ($receipt.Count -ne 2 -or $receipt -cnotcontains "$digest  $($entry.Name)") { throw "Unverified $entry" }
            }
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
                if ($Foundation) {
                    $project = if ($name -eq 'Dance') { 'Dance' } elseif ($entry.Name -eq 'CharacterBridge.Server.dll') { 'SharedServer' } else { 'Client' }
                    $source = "$PSScriptRoot/../$project/bin/Release/net10.0/$($entry.Name)"
                    if ($project -eq 'SharedServer' -and ('SPTarkov.Server.Core' -notin $refs -or 'WorkshopRouter' -notin $types -or 'Registration' -notin $types)) {
                        throw 'Incomplete registration module'
                    }
                    $buffer.Position = 0
                    if ((Get-FileHash -InputStream $buffer -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
                        throw "Archive differs from tested assembly $entry"
                    }
                    if ($entry.Name -eq 'CharacterBridge.dll') {
                        foreach ($type in 'OverviewRuntime','OverviewRig','OverviewView','OverviewSlot','OverviewPortrait','BodyBindings',
                                          'PreviewStage','OverviewMotion','OverviewOptics','OverviewGaze','OpticsConfiguration','EyeDriver','EyeFilm','LidShade',
                                          'PortraitConfiguration','PortraitResources','PortraitRoleSettings','PortraitStyle') {
                            if ($type -notin $types) { throw "Missing preview type $type" }
                        }
                        if ('RigCheck' -in $types -or 'MenuDriver' -in $types) { throw 'Isolated probe in client' }
                        foreach ($ref in 'BepInEx.Core','BepInEx.Unity.IL2CPP','CharacterBridge.API','SPTushonka.Custom') {
                            if ($ref -notin $refs) { throw "Missing IL2CPP reference $ref" }
                        }
                        $coreHashes = @(Get-Content -LiteralPath "$Directory/Core.sha256")
                        if ($module.Resources.Count -ne 6 -or $coreHashes.Count -ne 6) { throw 'Invalid Core bundle count' }
                        foreach ($part in 'Edge','Scene','Render','Lens','Gear','Eyes') {
                            $embedded = @($module.Resources | Where-Object Name -CEQ "CharacterBridge.$part.bundle")
                            if ($embedded.Count -ne 1 -or $embedded[0] -isnot [Mono.Cecil.EmbeddedResource]) { throw "Invalid $part resource" }
                            $payload = $embedded[0].GetResourceStream()
                            try { $digest = (Get-FileHash -InputStream $payload -Algorithm SHA256).Hash }
                            finally { $payload.Dispose() }
                            if ($coreHashes -cnotcontains "$digest  characterbridge-$($part.ToLowerInvariant()).bundle") { throw "Unverified $part bundle" }
                        }
                        if ('BepInEx' -in $refs -or
                            $assembly.Name.Version.ToString(3) -ne $version -or
                            $module.GetType('CharacterBridge.BridgePlugin').BaseType.FullName -ne 'BepInEx.Unity.IL2CPP.BasePlugin') {
                            throw 'Invalid IL2CPP entry point, version or resources'
                        }
                    }
                } elseif($entry.Name -eq 'CharacterBridge.dll' -and $module.Resources.Count -ne 5){throw 'Invalid core resource count'}
                $assembly.Dispose()
            }finally{$stream.Dispose();$buffer.Dispose()}
        }
        Write-Host "PACKAGE PASS $name"
    }finally{$zip.Dispose()}
}
