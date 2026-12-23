#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $LegacyConfig,
    [string] $CurrentConfig,
    [string] $Index = (Join-Path $PSScriptRoot '../../WORKSHOP-4.1.md')
)
$ErrorActionPreference = 'Stop'
# Compare exact names only. Never print values or copy a profile into a build.
function Read-WorkshopKeys([string] $path) {
    $keys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $section = $null
    foreach ($line in Get-Content -LiteralPath $path) {
        if ($line -match '^\[(.+)\]$') { $section = $Matches[1]; continue }
        if (!$section -or $line -notmatch '^([^#][^=]+) = ') { continue }
        $key = $Matches[1]
        if ($section.Contains('.') -and $section -cnotmatch '\.(Daniya|Perlica)$' -and $section -cne 'Lighting 3.0') { continue }
        if (!$keys.Add("$section|$key")) { throw "Duplicate option in $section" }
    }
    return ,$keys
}
$baseline = Read-WorkshopKeys $LegacyConfig
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($CurrentConfig) { $current = Read-WorkshopKeys $CurrentConfig }
$summary = @{}
foreach ($row in Get-Content -LiteralPath $Index) {
    if ($row -notmatch '^\| ([^|]+) \| ([^|]+) \| (待接|条件|菜单|历史|场景|暂缓) \| (.+) \|$') { continue }
    $section, $names, $status = $Matches[1], $Matches[2], $Matches[3]
    if (!$summary.ContainsKey($status)) {
        $summary[$status] = [pscustomobject]@{ Status=$status; Options=0; SameKey=if ($CurrentConfig) { 0 } else { $null } }
    }
    foreach ($item in [regex]::Matches($names, '`([^`]+)`')) {
        $key = $section + '|' + $item.Groups[1].Value
        if (!$seen.Add($key)) { throw "Duplicate in index: $key" }
        if (!$baseline.Contains($key)) { throw "Not in baseline: $key" }
        $summary[$status].Options++
        if ($CurrentConfig -and $current.Contains($key)) { $summary[$status].SameKey++ }
    }
}
if ($seen.Count -ne 424 -or !$baseline.SetEquals($seen)) {
    throw "Index mismatch. Indexed $($seen.Count), legacy $($baseline.Count). Expected 424 unique pilot keys."
}
$summary.Values | Sort-Object Status
