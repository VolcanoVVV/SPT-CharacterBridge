#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDir = $env:CB_GAME,
    [Parameter(Mandatory)][string]$Archives,
    [ref]$Result,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][string[]]$Roles = @('Perlica','Daniya')
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$runtime = Join-Path $GameDir 'SPT_Runtime'
if ((Get-Item -LiteralPath "$runtime/SPTarkov.Server.Core.dll").VersionInfo.ProductVersion -notmatch '^5\.0\.0-RELEASE(\+|$)') {
    throw 'Expected SPT 5.0.0 RELEASE'
}
$tests = "$sdk/Tests/Registration"
& dotnet build "$tests/RegistrationTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'Server or registration test build failed' }

. "$PSScriptRoot/WorkspaceCleanup.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$fixture = "$sdk/Build/Registration5-$([guid]::NewGuid().ToString('N'))"
$mod = "$fixture/SPT_Runtime/user/mods/CharacterBridge.Server"
New-Item -ItemType Directory -Path $fixture | Out-Null
New-Item -ItemType File -Path "$fixture/.cb-fixture" | Out-Null
New-Item -ItemType Directory -Path $mod | Out-Null
Write-Host "Isolated fixture $fixture"
Copy-Item -LiteralPath "$sdk/SharedServer/bin/Release/net10.0/CharacterBridge.Server.dll" -Destination $mod
$checks = Get-Content -LiteralPath "$Archives/SHA256SUMS.txt"
foreach ($id in $Roles) {
    $archive = (Resolve-Path -LiteralPath "$Archives/$id.zip").Path
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    if ($checks -cnotcontains "$hash  $id.zip") { throw "Role archive hash mismatch: $id" }
    & "$PSScriptRoot/TestRoleZip.ps1" -Archive $archive -Id $id -DataOnly
    # Never import old BepInEx plugins or an executable from a data package.
    $prefix = "SPT_Runtime/user/mods/CharacterBridge.Server/Roles/$id/"
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($entry in $zip.Entries) {
            if (!$entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal)) { continue }
            if ($entry.Name -cnotmatch '\.(json|bundle)$') { continue }
            $path = [IO.Path]::GetFullPath((Join-Path $fixture $entry.FullName))
            $limit = [IO.Path]::GetFullPath((Join-Path $fixture $prefix))
            if (!$path.StartsWith($limit, [StringComparison]::Ordinal)) { throw 'Invalid role path' }
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path,$false)
        }
    } finally { $zip.Dispose() }
}
& dotnet "$tests/bin/Release/net10.0/RegistrationTests.dll" $runtime $fixture @Roles 2>&1 |
    Tee-Object -FilePath "$fixture/registration.log"
if ($LASTEXITCODE) { throw "Registration failed: $fixture" }
$client = "$sdk/Tests/IL2CPP"
& dotnet build "$client/ClientLifecycleTests.csproj" -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'Client discovery test build failed' }
& dotnet "$client/bin/Release/net10.0/ClientLifecycleTests.dll" $GameDir $fixture 2>&1 |
    Tee-Object -FilePath "$fixture/discovery.log"
if ($LASTEXITCODE) { throw "Client discovery failed: $fixture" }
if ($null -ne $Result) { $Result.Value = $fixture }
