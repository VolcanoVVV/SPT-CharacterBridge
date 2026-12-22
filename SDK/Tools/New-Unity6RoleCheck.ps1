#requires -Version 7.0
# Prepare a single trusted authoring project. Only -BuildBundles runs its Editor scripts.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string]$Id,
    [Parameter(Mandatory)][string]$RoleRoot,
    [string]$Editor = $env:CB_UNITY,
    [switch]$VerifyInputs,
    [switch]$BuildBundles,
    [switch]$WithActions,
    [ValidateSet('host','rest','recovered')][string]$HandRoute,
    [ValidateRange(60,3600)][int]$TimeoutSeconds=900,
    [Parameter(ParameterSetName='Standard')][switch]$LegacyRest,
    [Parameter(Mandatory,ParameterSetName='Extended')][string]$ExtendedHost
)
$ErrorActionPreference = 'Stop'
if ($WithActions -and !$BuildBundles) { throw '-WithActions requires -BuildBundles.' }
if ($HandRoute -and !$BuildBundles) { throw '-HandRoute requires -BuildBundles.' }
$sdk = Split-Path $PSScriptRoot -Parent
. "$PSScriptRoot/WorkspaceCleanup.ps1"

function Get-CheckedInput([string]$Path) {
    Assert-CbPlainPath $Path -IgnorePins
    (Get-Item -LiteralPath $Path -Force).FullName
}
function Copy-CheckInput([string]$Source,[string]$Relative) {
    $file = Get-CheckedInput $Source
    $dst = Join-Path $work $Relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
    [IO.File]::Copy($file,$dst,$false)
    $hash = (Get-FileHash -LiteralPath $dst).Hash
    if ($hash -ne (Get-FileHash -LiteralPath $file).Hash) { throw "Changed during copy: $Relative" }
    $receipt.Add("$hash  $Relative")
}
function Copy-CheckDirectory([string]$Relative,[string[]]$Types) {
    $path = Get-CheckedInput (Join-Path $root $Relative)
    foreach ($entry in Get-ChildItem -LiteralPath $path -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input $entry" }
        if ($entry.PSIsContainer) {
            Copy-CheckDirectory "$Relative/$($entry.Name)" $Types
        } elseif ($entry.Extension -in $Types) {
            Copy-CheckInput $entry.FullName "$Relative/$($entry.Name)"
        } elseif ($entry.Extension -ne '.cs' -or $Relative -cne "Unity/Assets/Recipes/$Id/Editor") {
            throw "Unexpected role input $entry"
        }
    }
}

$root = Get-CheckedInput $RoleRoot
$meshRoot = if ($ExtendedHost) { Get-CheckedInput $ExtendedHost } else { $root }
$profile = Get-Content -Raw -LiteralPath (Get-CheckedInput "$root/Profiles/$Id.json") | ConvertFrom-Json
$recipe = Get-CheckedInput "$root/Unity/Assets/Recipes/$Id/Recipe.asset"
if ($profile.id -cne $Id -or !(Select-String -LiteralPath $recipe -Pattern "^    id: $Id\s*$" -CaseSensitive -Quiet)) {
    throw "Profile or recipe ID does not match $Id"
}
$stem = $Id.ToLowerInvariant()
$template = "ServerTemplates/$Id/Volcano-$Id"
$manifest = Get-Content -Raw -LiteralPath (Get-CheckedInput "$root/$template/bundles.json") | ConvertFrom-Json
$parts = 'head','top','bottom','hands'
$keys = @($parts | ForEach-Object { "volcano_$stem/$_.bundle" })
if ($manifest.manifest.Count -ne 4 -or (Compare-Object $keys @($manifest.manifest.key) -CaseSensitive) -or
    ($manifest.manifest | Where-Object { $_.dependencyKeys.Count })) {
    throw "Expected four independent host entries for $Id"
}
foreach ($part in $parts) { [void](Get-CheckedInput "$meshRoot/$part.meshdata") }
$work = & "$PSScriptRoot/TestUnity6.ps1" -Editor $Editor -VerifyInputs:$VerifyInputs -PassThru -RecipeEditor "$root/Unity/Assets/Recipes/$Id/Editor"
if ($work -isnot [string] -or (Split-Path $work -Parent) -ne (Get-Item "$sdk/Build").FullName) {
    throw 'Invalid Unity workspace'
}
$receipt = [Collections.Generic.List[string]]::new()
if ($HandRoute) {
    $test = 'Tests/Equipment28/GripCheck.cs'
    Copy-CheckInput "$sdk/$test" 'Unity/Assets/GripCheck.cs'
    if ($VerifyInputs -and !([IO.File]::ReadLines("$sdk/SHA256SUMS.txt") -contains
        "$((Get-FileHash -LiteralPath "$work/Unity/Assets/GripCheck.cs").Hash)  $test")) {
        throw "SDK test checksum mismatch: $test"
    }
}
Copy-CheckInput "$root/Profiles/$Id.json" "Profiles/$Id.json"
foreach ($file in 'upper.paths','hand.paths','upper.json','hand.json') {
    Copy-CheckInput "$sdk/Author/$file" "Author/$file"
}
foreach ($file in 'bundles.json',"db/CustomHeads/$stem.json","db/CustomClothing/$stem.json") {
    Copy-CheckInput "$root/$template/$file" "$template/$file"
}
foreach ($file in 'source.json','source.bin','renderer.json','Performance.json','fabric.r8','Emotes.json') {
    $rel = "Input/$Id/$file"
    if ($file -in 'source.json','source.bin' -or (Test-Path -LiteralPath "$root/$rel")) {
        Copy-CheckInput "$root/$rel" $rel
    }
}
foreach ($item in Get-ChildItem -LiteralPath "$root/Input/$Id" -File -Filter '*.motion') {
    Copy-CheckInput $item.FullName "Input/$Id/$($item.Name)"
}
Copy-CheckDirectory "Unity/Assets/Sources/$Id" @('.png','.tga','.jpg','.meta')
Copy-CheckDirectory "Unity/Assets/Recipes/$Id" @('.anim','.asset','.cginc','.shader','.meta','.json','.png','.tga')

# Only a role's own rules may select its embedded versions of shared shader includes.
# Transform the disposable copies and keep hashes of both the original and the result.
$rulePath = Join-Path (Split-Path $sdk -Parent) "RolePacks/$Id/Unity6Includes.json"
if (Test-Path -LiteralPath $rulePath) {
    $rules = Get-Content -LiteralPath (Get-CheckedInput $rulePath) -Raw | ConvertFrom-Json -AsHashtable
    $privateFolder = "Unity/Assets/Recipes/$Id/Private"
    $adaptations = foreach ($name in $rules.Keys) {
        if ($name -cnotmatch '^[A-Za-z0-9_]+\.cginc$') { throw "Invalid shader file $name" }
        $file = Get-CheckedInput "$work/$privateFolder/$name"
        $text = [IO.File]::ReadAllText($file)
        foreach ($include in $rules[$name]) {
            if ($include -cnotmatch '^[A-Za-z0-9_]+\.cginc$') { throw "Invalid include $include" }
            [void](Get-CheckedInput "$work/$privateFolder/$include")
            $shared = '#include "Assets/' + $include + '"'
            $local = '#include "' + $include + '"'
            if (!$text.Contains($shared) -and !$text.Contains($local)) { throw "Missing $include in $name" }
            $text = $text.Replace($shared,$local)
        }
        [IO.File]::WriteAllText($file,$text)
        "$((Get-FileHash -LiteralPath $file).Hash)  $privateFolder/$name"
    }
    $adaptations | Set-Content -LiteralPath "$work/role-adaptations.sha256" -Encoding utf8
}
$display = & python -B "$PSScriptRoot/DisplayMesh.py" "$work/Input/$Id"
if ($LASTEXITCODE) { throw "Invalid display mesh for $Id" }
$display | Set-Content -LiteralPath "$work/display-mesh.json" -Encoding utf8
$summary = $display | ConvertFrom-Json
Write-Host "$Id vertices=$($summary.vertices) triangles=$($summary.triangles) bones=$($summary.bones) shapes=$($summary.blendShapes)"
$layout = @()
if ($LegacyRest) { $layout += '--legacy-rest' }
if ($ExtendedHost) {
    $layout += '--extended'
    foreach ($file in 'upper.paths','hand.paths') {
        Copy-CheckInput "$meshRoot/$file" $file
        if ((Get-Content -LiteralPath "$work/$file" -Raw).ReplaceLineEndings() -cne
            (Get-Content -LiteralPath "$work/Author/$file" -Raw).ReplaceLineEndings()) {
            throw "Host skeleton mismatch: $file"
        }
    }
    # Require a complete match to the historical host set before using an
    # external exporter. Never copy the old bundles, DLLs or generated assets.
    foreach ($part in $parts) {
        $original = Get-CheckedInput "$root/$template/bundles/volcano_$stem/$part.bundle"
        $built = Get-CheckedInput "$meshRoot/Build/$part.bundle"
        if ((Get-FileHash -LiteralPath $original).Hash -ne (Get-FileHash -LiteralPath $built).Hash) {
            throw "Host provenance mismatch: $part"
        }
    }
    foreach ($file in 'Reference.fbx','Dawn.shader','Editor/Build.cs') {
        foreach ($suffix in '', '.meta') {
            $path = "Unity/Assets/$file$suffix"
            Copy-CheckInput "$meshRoot/$path" $path
        }
    }
    $textures = Get-CheckedInput "$meshRoot/Unity/Assets/Textures"
    foreach ($texture in Get-ChildItem -LiteralPath $textures -File -Filter '*.tga') {
        foreach ($suffix in '', '.meta') {
            $path = "Unity/Assets/Textures/$($texture.Name)$suffix"
            Copy-CheckInput "$meshRoot/$path" $path
        }
    }
    # Recheck the actual compilation unit including the supplied exporter.
    & dotnet build "$sdk/Tests/UnityApi/Editor.csproj" --nologo -c Release -v:q "-p:UnityEditorPath=$((Get-Item -LiteralPath $Editor).FullName)" "-p:ProjectRoot=$work/Unity" "-p:ApiOutputRoot=$work/host/" > "$work/host-managed.log"
    if ($LASTEXITCODE) { throw "Host editor API check failed. See $work/host-managed.log" }
}
& python -B "$PSScriptRoot/HostMeshes.py" $meshRoot $work "$work/Author" $summary.slots @layout | Out-Host
if ($LASTEXITCODE) { throw "Invalid host data for $Id" }
$receipt | Sort-Object | Set-Content -LiteralPath "$work/role-inputs.sha256" -Encoding utf8
Write-Host "Prepared $Id at $work"
if ($BuildBundles) {
    . "$PSScriptRoot/Unity6Checks.ps1"
    $run = @{ Editor=(Get-Item -LiteralPath $Editor).FullName; Workspace=$work; TimeoutSeconds=$TimeoutSeconds }
    $hostMethod = if ($ExtendedHost) { 'Build.Run' } else { 'StarterHost.Run' }
    Invoke-CbUnity6 @run -Step host -Method $hostMethod -Expected 'PF BUNDLES PASS'
    if ($ExtendedHost) {
        $dest = "$work/$template/bundles/volcano_$stem"
        [void][IO.Directory]::CreateDirectory($dest)
        foreach ($part in $parts) {
            $file = "$work/Release/SPT_Runtime/user/mods/Volcano-$Id/bundles/volcano_$stem/$part.bundle"
            Assert-CbUnity6Bundle $file
            [IO.File]::Copy($file,"$dest/$part.bundle",$false)
        }
    }
    $displayMethod = if ($WithActions) { 'BuildBridge.Run' } else { 'BuildBridge.ModelOnly' }
    $expectedKeys = $keys + "characterbridge/$stem.bundle"
    if ($WithActions) { $expectedKeys += "characterbridge/actions/$stem.bundle" }
    $serverLine = "PF SERVER Volcano-$Id key=characterbridge/$stem.bundle entries=$($expectedKeys.Count)"
    Invoke-CbUnity6 @run -Step display -Method $displayMethod -Expected $serverLine
    $mod = "$work/ServerStage/SPT_Runtime/user/mods/Volcano-$Id"
    $rows = (Get-Content -Raw -LiteralPath "$mod/bundles.json" | ConvertFrom-Json).manifest
    if ((Compare-Object $expectedKeys @($rows.key) -CaseSensitive) -or ($rows | Where-Object { $_.dependencyKeys.Count })) {
        throw "Unexpected staged manifest for $Id"
    }
    $hashes = foreach ($key in $expectedKeys) {
        $file = "$mod/bundles/$key"
        Assert-CbUnity6Bundle $file
        "$((Get-FileHash -LiteralPath $file).Hash)  $key"
    }
    Assert-CbUnity6Bundle "$work/Stage/BepInEx/plugins/CharacterBridge/characterbridge-render.bundle"
    Invoke-CbUnity6 @run -Step verify -Method Starter.Validate -Expected "KIT VALIDATION PASS $Id"
    if ($HandRoute) {
        Invoke-CbUnity6 @run -Step grip -Method CharacterBridge.GripCheck.Staged -Expected "GRIP PASS $Id $($HandRoute.ToLowerInvariant())"
    }
    $hashes | Set-Content -LiteralPath "$work/role-bundles.sha256" -Encoding utf8
    Write-Host "Unity 6 PASS $Id $($hashes.Count) bundles. Not deployed."
}
$work
