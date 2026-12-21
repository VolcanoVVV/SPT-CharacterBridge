#requires -Version 7.0
[CmdletBinding()]
param(
    [string] $GameDir = $env:CB_GAME,
    [string] $Editor = $env:CB_UNITY,
    [string] $FikaDll,
    [switch] $SkipUnity,
    [switch] $CoreOnly
)
$ErrorActionPreference = 'Stop'
if (!$GameDir -or !(Test-Path -LiteralPath "$GameDir/EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll")) {
    throw 'Pass -GameDir or set CB_GAME to the root of your SPT installation.'
}
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
if ($FikaDll) { $FikaDll = (Resolve-Path -LiteralPath $FikaDll).Path }
if (!$SkipUnity) {
    if (!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)) {
        throw 'Set CB_UNITY to the Unity 2022.3.43f1 editor executable.'
    }
    $log = Join-Path $PSScriptRoot 'ClientResources.log'
    $argsUnity = "-batchmode -quit -force-d3d11 -projectPath `"$PSScriptRoot/SDK/Unity`" -executeMethod com.volcano.characterbridge.EditorTools.ClientResources.Build -logFile `"$log`""
    $process = Start-Process -FilePath $Editor -ArgumentList $argsUnity -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or !(Select-String -Path $log -SimpleMatch 'Verified eight CharacterBridge client bundles.' -Quiet)) {
        throw "Unity build failed. See $log"
    }
}
foreach ($bundle in 'edge','eyes','lens','scene','gear') {
    if (!(Test-Path -LiteralPath "$PSScriptRoot/SDK/Client/Resources/characterbridge-$bundle.bundle")) {
        throw "Missing $bundle. Rebuild without -SkipUnity."
    }
}
function Build-BridgeProject([string] $Project, [string[]] $Extra = @()) {
    Write-Host "Building $Project"
    & dotnet build $Project -c Release --nologo --verbosity quiet "-p:GameDir=$GameDir" "-p:SptRoot=$GameDir/SPT_Runtime" -p:NuGetAudit=false @Extra
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $Project" }
}
Push-Location $PSScriptRoot
try {
    Build-BridgeProject 'SDK/Client/CharacterBridge.csproj'
    if ($FikaDll) { Build-BridgeProject 'SDK/Fika/CharacterBridge.Fika.csproj' @("-p:FikaDll=$FikaDll") }
    if (!$CoreOnly) {
        Build-BridgeProject 'SDK/ServerTemplate/Volcano__RoleID__.csproj'
    }
    $stage = 'SDK/Stage/BepInEx/plugins/CharacterBridge'
    New-Item -Path $stage -ItemType Directory -Force | Out-Null
    Copy-Item -LiteralPath 'SDK/Client/bin/Release/netstandard2.1/CharacterBridge.dll' -Destination $stage -Force
    if ($FikaDll) {
        Copy-Item -LiteralPath 'SDK/Fika/bin/Release/netstandard2.1/CharacterBridge.Fika.dll' -Destination $stage -Force
    }
    . ./SDK/Tools/CBLicenses.ps1
    Copy-CbNotices (Join-Path $PSScriptRoot 'SDK/Stage')
    Write-Host 'Build complete. No files were installed into the game.'
}
finally { Pop-Location }
