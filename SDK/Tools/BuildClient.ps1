#requires -Version 7.0
[CmdletBinding()]
param(
    [string] $GameDir = $env:CB_GAME,
    [string] $Editor = $env:CB_UNITY,
    [string] $FikaDll,
    [switch] $SkipUnity,
    [switch] $WithDance,
    [switch] $WithRoles,
    [switch] $CoreOnly
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'CBLicenses.ps1')
& (Join-Path $PSScriptRoot 'CheckVersion.ps1')
$version = (Get-Content -LiteralPath "$sdk/VERSION" -Raw).Trim()
if ($WithDance -or $WithRoles -or $FikaDll) {
    throw 'P2 supports registration and discovery. Dance, role extensions and Fika are not ported yet.'
}
if (!$GameDir -or !(Test-Path -LiteralPath $GameDir -PathType Container)) {
    throw 'Pass -GameDir or set CB_GAME to the SPT 5.0.0 game root.'
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path

# P2 is independent of the editor and cannot reuse bundles from a previous Core build.
$required = [ordered]@{
    'EscapeFromTarkov.exe' = '^1\.3\.5\.48982$'
    'UnityPlayer.dll' = '^6000\.5\.7f1(?: |$)'
    'BepInEx/core/BepInEx.Unity.IL2CPP.dll' = '^6\.'
    'BepInEx/plugins/sptushonka/SPTushonka.Custom.dll' = '^5\.0\.0(?:\+|$)'
    'BepInEx/plugins/sptushonka/SPTushonka.Common.dll' = '^5\.0\.0(?:\+|$)'
}
foreach ($name in $required.Keys) {
    $item = Get-Item -LiteralPath (Join-Path $GameDir $name)
    $actual = if ($name -eq 'EscapeFromTarkov.exe') { $item.VersionInfo.FileVersion } else { $item.VersionInfo.ProductVersion }
    if ($actual -notmatch $required[$name]) { throw "Unsupported SPT 5.0.0 input: $name ($actual)" }
}
if (!(Test-Path -LiteralPath "$GameDir/BepInEx/interop/Assembly-CSharp.dll" -PathType Leaf)) {
    throw 'Missing IL2CPP interop. Launch this SPT build once to generate its references.'
}

# The test project builds the real client and API via ProjectReference.
$test = "$sdk/Tests/IL2CPP"
& dotnet build "$test/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'IL2CPP compilation failed' }
& dotnet "$test/bin/Release/net10.0/ClientLifecycleTests.dll" $GameDir
if ($LASTEXITCODE) { throw 'IL2CPP lifecycle checks failed' }

$run = Join-Path $sdk ("Build/Packages/{0}-P2-{1}" -f $version,[guid]::NewGuid().ToString('N'))
$stage = Join-Path $run 'P2'
$plugins = 'BepInEx/plugins/CharacterBridge'
$bin = "$test/bin/Release/net10.0"
[void][IO.Directory]::CreateDirectory("$stage/$plugins")
foreach ($name in 'CharacterBridge.dll','CharacterBridge.API.dll') {
    Copy-Item -LiteralPath "$bin/$name" -Destination "$stage/$plugins/$name"
}
if (!$CoreOnly) {
    $server = Get-Item -LiteralPath "$GameDir/SPT_Runtime/SPTarkov.Server.Core.dll"
    if ($server.VersionInfo.ProductVersion -notmatch '^5\.0\.0-RELEASE(\+|$)') { throw 'Expected SPT 5.0.0 RELEASE' }
    & dotnet build "$sdk/SharedServer/CharacterBridge.Server.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir"
    if ($LASTEXITCODE) { throw 'Shared server compilation failed' }
    $mod = "$stage/SPT_Runtime/user/mods/CharacterBridge.Server"
    [void][IO.Directory]::CreateDirectory($mod)
    Copy-Item -LiteralPath "$sdk/SharedServer/bin/Release/net10.0/CharacterBridge.Server.dll" -Destination $mod
}
Copy-CbNotices $stage
$zip = Join-Path $run "Volcano-CharacterBridge-IL2CPP-P2-$version.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
& "$PSScriptRoot/TestClientPackages.ps1" -Directory $run -GameDir $GameDir -Foundation -CoreOnly:$CoreOnly
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$run/SHA256.txt", "$hash  $([IO.Path]::GetFileName($zip))`n")
Write-Host "P2 registration and discovery | $zip | SHA256 $hash"
