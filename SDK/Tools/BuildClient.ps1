#requires -Version 7.0
[CmdletBinding()]
param(
    [string] $GameDir = $env:CB_GAME,
    [string] $Editor = $env:CB_UNITY,
    [string] $FikaDll,
    [switch] $SkipUnity,
    [switch] $WithDance,
    [string] $TravelDirectory,
    [switch] $WithRoles,
    [switch] $CoreOnly
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'CBLicenses.ps1')
& (Join-Path $PSScriptRoot 'CheckVersion.ps1')
$version = (Get-Content -LiteralPath "$sdk/VERSION" -Raw).Trim()
if ($TravelDirectory -and !$WithDance) { throw 'TravelDirectory requires WithDance' }
if ($FikaDll) {
    throw 'The P5 workshop preview does not yet include Fika.'
}
if (!$GameDir -or !(Test-Path -LiteralPath $GameDir -PathType Container)) {
    throw 'Pass -GameDir or set CB_GAME to the SPT 5.0.0 game root.'
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path

# Validate the player before running the editor or using cached resources.
$required = [ordered]@{
    'EscapeFromTarkov.exe' = '^1\.3\.5\.48982$'
    'UnityPlayer.dll' = '^6000\.5\.7f1(?: |$)'
    'BepInEx/core/BepInEx.Unity.IL2CPP.dll' = '^6\.'
    'BepInEx/plugins/sptushonka/SPTushonka.Custom.dll' = '^5\.0\.0(?:\+|$)'
    'BepInEx/plugins/sptushonka/SPTushonka.Common.dll' = '^5\.0\.0(?:\+|$)'
    'BepInEx/plugins/sptushonka/SPTushonka.Reflection.dll' = '^5\.0\.0(?:\+|$)'
}
foreach ($name in $required.Keys) {
    $item = Get-Item -LiteralPath (Join-Path $GameDir $name)
    $actual = if ($name -eq 'EscapeFromTarkov.exe') { $item.VersionInfo.FileVersion } else { $item.VersionInfo.ProductVersion }
    if ($actual -notmatch $required[$name]) { throw "Unsupported SPT 5.0.0 input: $name ($actual)" }
}
if (!(Test-Path -LiteralPath "$GameDir/BepInEx/interop/Assembly-CSharp.dll" -PathType Leaf)) {
    throw 'Missing IL2CPP interop. Launch this SPT build once to generate its references.'
}

. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
if ($SkipUnity) {
    Assert-CbPlainPath "$sdk/Build" -IgnorePins
    $inputs = @(Get-Content "$sdk/SHA256SUMS.txt" | Where-Object { $_ -cmatch '  Unity/(Assets|Packages|ProjectSettings|ShaderSources)/' })
    foreach ($line in $inputs) {
        $path = Join-Path $sdk $line.Substring(66)
        if ($line.Substring(66) -match '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]') { throw 'Invalid Unity input' }
        Assert-CbPlainPath $path -IgnorePins
        Assert-CbCoreInput $path $line.Substring(0,64)
    }
    $resources = $null
    foreach ($dir in (Get-ChildItem -LiteralPath "$sdk/Build" -Directory -Filter 'Unity6-*' | Sort-Object LastWriteTime -Descending)) {
        if ($dir.Name -cnotmatch '^Unity6-[a-f0-9]{12}$') { continue }
        $candidate = Join-Path $dir.FullName 'Build/ClientResources'
        $receipt = "$candidate/UnityInputs.sha256"
        if (!(Test-Path -LiteralPath $receipt -PathType Leaf)) { continue }
        Assert-CbPlainPath $receipt -IgnorePins
        if ($WithDance -and !(Test-Path -LiteralPath "$candidate/characterbridge-library.bundle" -PathType Leaf)) { continue }
        if ($inputs.Count -and ($inputs -join "`n") -ceq ((Get-Content -LiteralPath $receipt) -join "`n")) {
            $resources = $candidate
            break
        }
    }
    if (!$resources) { throw 'No matching verified Core build. Rebuild without -SkipUnity.' }
} else {
    $work = & "$PSScriptRoot/TestUnity6.ps1" -Editor $Editor -VerifyInputs -BuildBundles -PassThru -WithDance:$WithDance
    $resources = Join-Path $work 'Build/ClientResources'
}
Assert-CbPlainPath "$resources/SHA256SUMS.txt" -IgnorePins
$hashes = @(Get-Content -LiteralPath "$resources/SHA256SUMS.txt")
$parts = @('gear','edge','eyes','lens','scene','render')
if ($WithDance -or $hashes.Count -eq 8) { $parts += 'library','preview' }
if ($hashes.Count -ne $parts.Count) { throw "Expected $($parts.Count) verified bundles" }
foreach ($part in $parts) {
    $file = "characterbridge-$part.bundle"
    Assert-CbUnity6Bundle "$resources/$file"
    if ($hashes -cnotcontains "$((Get-FileHash -LiteralPath "$resources/$file").Hash)  $file") { throw "Changed Core bundle $file" }
}
# The test project builds the real client and API via ProjectReference.
$test = "$sdk/Tests/IL2CPP"
& dotnet build "$test/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir" "-p:ClientResources=$resources"
if ($LASTEXITCODE) { throw 'IL2CPP compilation failed' }
& dotnet "$test/bin/Release/net10.0/ClientLifecycleTests.dll" $GameDir
if ($LASTEXITCODE) { throw 'IL2CPP lifecycle checks failed' }
if ($WithDance) {
    & dotnet build "$sdk/Dance/CharacterBridge.Dance.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir" "-p:ClientResources=$resources"
    if ($LASTEXITCODE) { throw 'Dance IL2CPP compilation failed' }
    $danceBin = "$sdk/Dance/bin/Release/net10.0"
    & dotnet "$test/bin/Release/net10.0/ClientLifecycleTests.dll" $GameDir --dance "$danceBin/CharacterBridge.Dance.dll"
    if ($LASTEXITCODE) { throw 'Dance IL2CPP regression' }
}
if ($WithRoles) {
    # Build trusted local plugins for their individual role archives. The
    # core ZIP must keep working without any role plugin installed.
    & "$PSScriptRoot/BuildRoleExtensions.ps1" -GameDir $GameDir -ClientResources $resources
    & dotnet "$test/bin/Release/net10.0/ClientLifecycleTests.dll" $GameDir --local-roles
    if ($LASTEXITCODE) { throw 'Role extension regression' }
}

$run = Join-Path $sdk ("Build/Packages/{0}-P5-Workshop-{1}" -f $version,[guid]::NewGuid().ToString('N'))
$stage = Join-Path $run 'P5-Workshop'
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
$zip = Join-Path $run "Volcano-CharacterBridge-IL2CPP-P5-Workshop-$version.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
$hashes | Select-Object -First 6 | Set-Content -LiteralPath "$run/Core.sha256" -Encoding utf8
$archives = @($zip)
if ($WithDance) {
    $optional = "$run/Dance"
    $path = "$optional/BepInEx/plugins/CharacterBridge.Dance"
    [void][IO.Directory]::CreateDirectory($path)
    Copy-Item -LiteralPath "$danceBin/CharacterBridge.Dance.dll" -Destination $path
    foreach ($part in 'library','preview') {
        Copy-Item -LiteralPath "$resources/characterbridge-$part.bundle" -Destination $path
    }
    if ($TravelDirectory) {
        . "$PSScriptRoot/Travel.ps1"
        Copy-CbTravel -Directory $TravelDirectory -Destination "$path/Travel"
    } else {
        Write-Host 'Dance without optional CBX data. For legacy in-place clips supply -TravelDirectory.'
    }
    Copy-CbNotices $optional
    $addon = "$run/Volcano-CharacterBridge-Dance-$version.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($optional,$addon)
    $hashes | Select-Object -Last 2 | Set-Content -LiteralPath "$run/Dance.sha256" -Encoding utf8
    $archives += $addon
}
& "$PSScriptRoot/TestClientPackages.ps1" -Directory $run -GameDir $GameDir -Foundation -CoreOnly:$CoreOnly -WithDance:$WithDance -TravelDirectory $TravelDirectory
$checks = foreach ($archive in $archives) {
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    Write-Host "P5 workshop preview | $archive | SHA256 $hash"
    "$hash  $([IO.Path]::GetFileName($archive))"
}
$checks | Set-Content -LiteralPath "$run/SHA256.txt" -Encoding utf8
