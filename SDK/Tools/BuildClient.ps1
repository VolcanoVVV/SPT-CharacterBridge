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
$log = "$sdk/Build/ClientResources.log"
New-Item "$sdk/Build" -ItemType Directory -Force | Out-Null
if (!$GameDir -or !(Test-Path -LiteralPath "$GameDir/EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll")) {
    throw 'Pass -GameDir or set CB_GAME to the root of your SPT installation.'
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
if ($FikaDll) { $FikaDll = (Resolve-Path -LiteralPath $FikaDll).Path }
if (!$SkipUnity) {
    if (!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)) {
        throw 'Set CB_UNITY to the Unity 2022.3.43f1 editor executable.'
    }
    $method = if ($WithDance) { 'Build' } else { 'BuildCore' }
    $verified = if ($WithDance) { 'Verified eight' } else { 'Verified six' }
    $argsUnity = "-batchmode -quit -force-d3d11 -projectPath `"$sdk/Unity`" -executeMethod CharacterBridge.EditorTools.ClientResources.$method -logFile `"$log`""
    $process = Start-Process -FilePath $Editor -ArgumentList $argsUnity -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or !(Select-String -Path $log -SimpleMatch "$verified CharacterBridge client bundles." -Quiet)) {
        throw "Unity build failed. See $log"
    }
}
foreach ($bundle in 'edge','eyes','lens','scene','gear') {
    if (!(Test-Path -LiteralPath "$sdk/Client/Resources/characterbridge-$bundle.bundle")) {
        throw "Missing $bundle. Rebuild without -SkipUnity."
    }
}
function Build-BridgeProject([string] $Project, [string[]] $Extra = @()) {
    Write-Host "Building $Project"
    & dotnet build $Project -c Release --nologo --verbosity quiet "-p:GameDir=$GameDir" "-p:SptRoot=$GameDir/SPT_Runtime" -p:NuGetAudit=false @Extra
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $Project" }
}

# Each build starts in a fresh directory. Never archive the user's persistent Stage tree.
$run = Join-Path $sdk ("Build/Packages/{0}-{1}" -f $version,(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
function New-BridgePackage([string]$Name, [hashtable]$Files) {
    $target = Join-Path $run $Name
    New-Item -Path $target -ItemType Directory | Out-Null
    foreach ($file in $Files.Keys) {
        $path = Join-Path $target $file
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        Copy-Item -LiteralPath $Files[$file] -Destination $path
    }
    Copy-CbNotices $target
    $zip = Join-Path $run "Volcano-CharacterBridge-$Name-$version.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($target,$zip)
    Assert-CbNoticeArchive $zip
    Write-Host "Package $zip"
}
Push-Location $sdk
try {
    $bin = 'bin/Release/netstandard2.1'
    $core = 'BepInEx/plugins/CharacterBridge'
    $addon = 'BepInEx/plugins/CharacterBridge.Dance'
    $resources = 'Build/ClientResources'
    Build-BridgeProject 'Client/CharacterBridge.csproj'
    $files = @{
        "$core/CharacterBridge.dll" = "Client/$bin/CharacterBridge.dll"
        "$core/CharacterBridge.API.dll" = "Client/$bin/CharacterBridge.API.dll"
        "$core/characterbridge-render.bundle" = "$resources/characterbridge-render.bundle"
    }
    if (!$CoreOnly) {
        Build-BridgeProject 'SharedServer/CharacterBridge.Server.csproj'
        $files['SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll'] = 'SharedServer/bin/Release/net10.0/CharacterBridge.Server.dll'
    }
    New-BridgePackage Core $files
    if ($WithDance) {
        Build-BridgeProject 'Dance/CharacterBridge.Dance.csproj'
        New-BridgePackage Dance @{
            "$addon/CharacterBridge.Dance.dll" = "Dance/$bin/CharacterBridge.Dance.dll"
            "$addon/characterbridge-library.bundle" = "$resources/characterbridge-library.bundle"
            "$addon/characterbridge-preview.bundle" = "$resources/characterbridge-preview.bundle"
        }
    }
    if ($FikaDll) {
        Build-BridgeProject 'Fika/CharacterBridge.Fika.csproj' @("-p:FikaDll=$FikaDll")
        New-BridgePackage Fika @{"$core/CharacterBridge.Fika.dll" = "Fika/$bin/CharacterBridge.Fika.dll"}
        if ($WithDance) {
            Build-BridgeProject 'DanceFika/CharacterBridge.Dance.Fika.csproj' @("-p:FikaDll=$FikaDll")
            New-BridgePackage DanceFika @{"$addon/CharacterBridge.Dance.Fika.dll" = "DanceFika/$bin/CharacterBridge.Dance.Fika.dll"}
        }
    }
    if ($WithRoles) {
        $extensions = 'BepInEx/plugins/CharacterBridgeRoles'
        $roles = @{"$extensions/LICENSE.md" = '../RolePacks/LICENSE.md'}
        foreach ($role in 'Appraiser','Daniya','Evelyn','Lacrimosa','Lumine','Luxier','Perlica','Yvonne') {
            Build-BridgeProject "../RolePacks/$role/Role.csproj"
            $roles["$extensions/LocalRole.$role.dll"] = "../RolePacks/$role/$bin/LocalRole.$role.dll"
        }
        New-BridgePackage Roles $roles
    }
    & "$PSScriptRoot/TestClientPackages.ps1" -Directory $run -GameDir $GameDir -WithDance:$WithDance -WithRoles:$WithRoles -WithFika:([bool]$FikaDll) -CoreOnly:$CoreOnly
    Write-Host "Build complete in $run. No files were installed into the game."
}
finally { Pop-Location }
