#requires -Version 7.0
# Produce isolated inputs for TestRegistration5, never a distributable role package.
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Workspaces)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
. "$PSScriptRoot/CBLicenses.ps1"
$build = Join-Path (Split-Path -Parent $PSScriptRoot) 'Build'
Assert-CbPlainPath $build -IgnorePins
$output = Join-Path $build "Unity6Fixtures-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $output | Out-Null
$notices = Get-CbNoticeFiles

$lines = foreach ($work in $Workspaces) {
    Assert-CbPlainPath $work -IgnorePins
    $profiles = @(Get-ChildItem -LiteralPath "$work/Profiles" -File -Filter '*.json')
    if ($profiles.Count -ne 1 -or $profiles[0].BaseName -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') {
        throw "Expected one role profile in $work"
    }
    $id = $profiles[0].BaseName
    $lower = $id.ToLowerInvariant()
    $mod = "$work/ServerStage/SPT_Runtime/user/mods/Volcano-$id"
    $root = "SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$id/"
    $receipt = "$work/role-bundles.sha256"
    Assert-CbPlainPath $receipt -IgnorePins
    $hashes = Get-Content -LiteralPath $receipt
    $files = @('bundles.json',"db/CustomHeads/$lower.json","db/CustomClothing/$lower.json")
    $allowed = @("characterbridge/$lower.bundle","characterbridge/actions/$lower.bundle")
    foreach ($part in 'head','hands','top','bottom') { $allowed += "volcano_$lower/$part.bundle" }
    Assert-CbPlainPath "$mod/bundles.json" -IgnorePins
    $rows = (Get-Content -LiteralPath "$mod/bundles.json" -Raw | ConvertFrom-Json).manifest
    if ($rows.Count -ne $hashes.Count) { throw "Receipt count mismatch: $id" }
    foreach ($row in $rows) {
        $key = $row.key
        if ($key -isnot [string] -or $key -cnotin $allowed) { throw "Unexpected resource: $key" }
        $file = "$mod/bundles/$key"
        Assert-CbUnity6Bundle $file
        $files += "bundles/$key"
    }
    $archive = Join-Path $output "$id.zip"
    $zip = [IO.Compression.ZipFile]::Open($archive,'Create')
    try {
        $writer = [IO.StreamWriter]::new($zip.CreateEntry($root+'CharacterBridge.Server.json').Open())
        try { $writer.Write((@{ version=1; id=$id } | ConvertTo-Json)) } finally { $writer.Dispose() }
        foreach ($name in $notices.Keys) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$notices[$name],"CharacterBridge-Licenses/$name")
        }
        foreach ($name in $files) {
            Assert-CbPlainPath "$mod/$name" -IgnorePins
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip,"$mod/$name",$root+$name,[IO.Compression.CompressionLevel]::NoCompression)
        }
    } finally { $zip.Dispose() }
    & "$PSScriptRoot/TestRoleZip.ps1" -Archive $archive -Id $id -DataOnly | Out-Host
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($row in $rows) {
            $stream = $zip.GetEntry($root+'bundles/'+$row.key).Open()
            try { $actual = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($hashes -cnotcontains "$actual  $($row.key)") { throw "Changed after verification: $($row.key)" }
        }
    } finally { $zip.Dispose() }
    "$((Get-FileHash -LiteralPath $archive).Hash)  $id.zip"
}
$lines | Set-Content -LiteralPath "$output/SHA256SUMS.txt" -Encoding utf8
Write-Host "Unity 6 registration fixtures only. No role plugins. $output"
$output
