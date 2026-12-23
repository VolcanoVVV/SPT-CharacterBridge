#requires -Version 7.0
# Local, single-use diagnostics only. Never included in a release or auto-installed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]] $Workspaces,
    [string] $GameDir = $env:CB_GAME,
    [switch] $LiveOverview
)
$ErrorActionPreference='Stop'
$sdk = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. "$sdk/Tools/WorkspaceCleanup.ps1"
. "$sdk/Tools/Unity6Checks.ps1"
if ($Workspaces.Count -ne 2) { throw 'Supply the two verified pilot workspaces.' }
$inputs = [ordered]@{}
$pilots = [Collections.Generic.List[string]]::new()
$routes = @{ Perlica='recovered'; Daniya='rest' }
# The input build log describes the exporter-time route. The current runtime
# can also recover the exact rest surface from an older host-only export.
foreach ($workspace in $Workspaces) {
    Assert-CbPlainPath $workspace -IgnorePins
    $roles = @(Get-ChildItem -LiteralPath "$workspace/Profiles" -File -Filter '*.json')
    if ($roles.Count -ne 1) { throw "Expected one profile in $workspace" }
    $id = $roles[0].BaseName
    if (!$routes.ContainsKey($id)) { throw "Unknown or duplicate pilot $id" }
    $route = $routes[$id]
    $routes.Remove($id)
    $stem = $id.ToLowerInvariant()
    foreach ($file in 'grip.log','role-bundles.sha256','Author/hand.paths','Author/upper.paths') {
        Assert-CbPlainPath "$workspace/$file" -IgnorePins
    }
    $log = Get-Content -LiteralPath "$workspace/grip.log"
    if (($log -cnotcontains "GRIP PASS $id $route" -and !($route -eq 'recovered' -and $log -ccontains "GRIP PASS $id host")) -or !($log -cmatch "^RIG METADATA PASS $id vertices=[1-9][0-9]*$")) {
        throw "Missing rig checks for $id"
    }
    $receipt = Get-Content -LiteralPath "$workspace/role-bundles.sha256"
    $files = @{model="characterbridge/$stem.bundle"; hands="volcano_$stem/hands.bundle"}
    foreach ($part in 'head','top','bottom') { $files[$part]="volcano_$stem/$part.bundle" }
    foreach ($kind in 'model','hands','head','top','bottom') {
        $key = $files[$kind]
        $file = "$workspace/ServerStage/SPT_Runtime/user/mods/Volcano-$id/bundles/$key"
        Assert-CbUnity6Bundle $file
        $hash = (Get-FileHash -LiteralPath $file).Hash
        if ($receipt -cnotcontains "$hash  $key") { throw "Bundle changed since verification: $key" }
        $inputs["$stem/$kind.bundle"] = @($file,$hash)
    }
    foreach ($anatomy in 'hand.paths','upper.paths') {
        $paths = "$workspace/Author/$anatomy"
        $hash = (Get-FileHash -LiteralPath $paths).Hash
        # Unity consumes lines. Compare the ordered paths even on a CRLF working tree.
        $expected = [IO.File]::ReadAllLines((Resolve-Path -LiteralPath "$sdk/Author/$anatomy").Path)
        $actual = [IO.File]::ReadAllLines((Resolve-Path -LiteralPath $paths).Path)
        if (![Linq.Enumerable]::SequenceEqual[string]($expected,$actual,[StringComparer]::Ordinal)) {
            throw "Mismatched $anatomy for $id"
        }
        $inputs[$anatomy] = @($paths,$hash)
    }
    $pilots.Add("$stem $route")
}
& dotnet build "$PSScriptRoot/CharacterBridge.RigCheck.csproj" -c Release "-p:GameDir=$GameDir" -v:q --nologo | Out-Host
if ($LASTEXITCODE) { throw 'Native rig probe build failed' }
$dll = "$PSScriptRoot/bin/Release/net10.0/CharacterBridge.RigCheck.dll"
Assert-CbPlainPath $dll -IgnorePins
$inputs['CharacterBridge.RigCheck.dll'] = @($dll,(Get-FileHash -LiteralPath $dll).Hash)
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$output = Join-Path $sdk "Build/NativeRig-$([Guid]::NewGuid().ToString('N'))"
New-Item -Path $output -ItemType Directory | Out-Null
$rows = foreach ($name in $inputs.Keys) {
    $src,$hash = $inputs[$name]
    $dst = Join-Path $output $name
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
    [IO.File]::Copy($src,$dst,$false)
    if ((Get-FileHash -LiteralPath $dst).Hash -ne $hash) { throw "Copy changed: $name" }
    "$hash  $name"
}
if ($LiveOverview) { $pilots.Add('live-overview-v1') }
$pilots | Set-Content -LiteralPath "$output/pilots.txt" -Encoding utf8
$rows += "$((Get-FileHash -LiteralPath "$output/pilots.txt").Hash)  pilots.txt"
$rows | Set-Content -LiteralPath "$output/SHA256SUMS.txt" -Encoding utf8
$output
