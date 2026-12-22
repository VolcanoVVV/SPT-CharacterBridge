#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Editor = $env:CB_UNITY,
    [switch]$VerifyInputs,
    [string]$RecipeEditor,
    [switch]$PassThru,
    [switch]$BuildBundles,
    [switch]$WithDance,
    [ValidateRange(60,3600)][int]$TimeoutSeconds = 900
)
$ErrorActionPreference = 'Stop'
if ($WithDance -and !$BuildBundles) { throw '-WithDance requires -BuildBundles.' }
if ($RecipeEditor -and $BuildBundles) { throw 'Recipe script checks are compile-only.' }
if (!$Editor) { throw 'Set CB_UNITY or pass -Editor.' }
$exe = Get-Item -LiteralPath $Editor
if ($exe.Name -ne 'Unity.exe' -or $exe.VersionInfo.ProductVersion -notmatch '^6000\.5\.7f1([ _]|$)') {
    throw "Requires Unity 6000.5.7f1, got $($exe.VersionInfo.ProductVersion)"
}
$sdk = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
Assert-CbPlainPath $sdk -IgnorePins
if (Test-Path -LiteralPath "$sdk/Build") { Assert-CbPlainPath "$sdk/Build" -IgnorePins }
$work = Join-Path $sdk "Build/Unity6-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Unity check directory $work"

# Only tracked SDK input paths. Never open the source project, pull Library into
# the copy or import other characters from a populated author workstation.
$files = 0
Assert-CbPlainPath "$sdk/SHA256SUMS.txt" -IgnorePins
foreach ($line in [IO.File]::ReadLines("$sdk/SHA256SUMS.txt")) {
    if ($line -cnotmatch '^[a-fA-F0-9]{64}  (.+)$') { throw 'Malformed SDK checksum entry' }
    $path = $Matches[1]
    if ($path -cnotmatch '^Unity/(Assets|Packages|ProjectSettings|ShaderSources)/') { continue }
    if ($path -match '(^|/)\.\.?(/|$)|//|[ .](/|$)|[\\:]') { throw "Invalid SDK input $path" }
    $source = Join-Path $sdk $path
    Assert-CbPlainPath $source -IgnorePins
    $target = Join-Path $work $path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    [IO.File]::Copy($source, $target, $false)
    if ($VerifyInputs -and (Get-FileHash -LiteralPath $target).Hash -ne $line.Substring(0,64)) {
        throw "SDK input checksum mismatch: $path"
    }
    $files++
}
$project = Join-Path $work 'Unity'
foreach ($rel in 'ProjectSettings/ProjectVersion.txt','Packages/manifest.json','Assets/Editor/ClientResources.cs') {
    if (!(Test-Path -LiteralPath "$project/$rel" -PathType Leaf)) { throw "Missing project input $rel" }
}
Write-Host "Copied $files SDK inputs"
if ($RecipeEditor) {
    # Compile one local recipe at a time. Never import project settings, DLLs,
    # build targets, models or old runtime modules from the source project.
    Assert-CbPlainPath $RecipeEditor -IgnorePins
    $folder = Get-Item -LiteralPath $RecipeEditor
    if (!$folder.PSIsContainer -or $folder.Name -cne 'Editor' -or $folder.Parent.Parent.Name -cne 'Recipes' -or
        $folder.Parent.Name -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$') {
        throw 'Expected a local Recipes/<role>/Editor directory.'
    }
    $role = $folder.Parent.Name
    $module = Join-Path (Split-Path $sdk -Parent) "RolePacks/$role"
    Assert-CbPlainPath $module -IgnorePins
    $dest = Join-Path $project "Assets/Recipes/$role/Editor"
    [void][IO.Directory]::CreateDirectory($dest)
    $receipt = foreach ($sourceRoot in $module,$folder.FullName) {
        $isModule = $sourceRoot -eq $module
        if (!$isModule -and (Get-ChildItem -LiteralPath $sourceRoot -Directory -Force)) {
            throw 'Nested recipe scripts require a separate review.'
        }
        $scripts = @(Get-ChildItem -LiteralPath $sourceRoot -File -Filter '*.cs')
        if (!$scripts.Count) { throw "No C# sources in $sourceRoot" }
        foreach ($script in $scripts) {
            Assert-CbPlainPath $script.FullName -IgnorePins
            $target = Join-Path $dest $script.Name
            if (!$isModule -and (Test-Path -LiteralPath $target)) {
                Write-Host "Using RolePacks/$role/$($script.Name) instead of the recipe copy"
                continue
            }
            [IO.File]::Copy($script.FullName, $target, $false)
            "$((Get-FileHash -LiteralPath $target).Hash)  $($script.Name)"
        }
    }
    $receipt | Sort-Object | Set-Content -LiteralPath "$work/role-sources.sha256" -Encoding utf8
    Write-Host "Checking $role with $($receipt.Count) additional scripts"
}
# Compile the same isolated inputs as the subsequent Unity batch run.
& dotnet build "$sdk/Tests/UnityApi/Editor.csproj" --nologo -c Release -v:q "-p:UnityEditorPath=$($exe.FullName)" "-p:ProjectRoot=$project" "-p:ApiOutputRoot=$work/" > "$work/managed.log"
if ($LASTEXITCODE) { throw "Unity 6 managed API check failed. See $work/managed.log" }
Write-Host "Unity 6 managed API check passed. See $work/managed.log"
if (!$BuildBundles) {
    if ($PassThru) { $work }
    return
}

$method = if ($WithDance) { 'Build' } else { 'BuildCore' }
$expected = if ($WithDance) { 'eight' } else { 'six' }
$log = Join-Path $work 'editor.log'
$arguments = "-batchmode -quit -accept-apiupdate -force-d3d11 -projectPath `"$project`" -executeMethod CharacterBridge.EditorTools.ClientResources.$method -logFile `"$log`""
$process = Start-Process -FilePath $exe.FullName -ArgumentList $arguments -WindowStyle Hidden -PassThru
if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
    throw "Unity timed out. PID $($process.Id) retained. Inspect $log before starting another editor."
}
if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -SimpleMatch "Verified $expected CharacterBridge client bundles." -Quiet) -or
    (Select-String -LiteralPath $log -Pattern 'Shader error|error CS[0-9]+' -Quiet)) {
    if ((Test-Path -LiteralPath $log) -and
        (Select-String -LiteralPath $log -SimpleMatch 'not registered because your license' -Quiet)) {
        throw "Unity rejected package registration due to licensing. Check Unity Hub and $log"
    }
    throw "Unity resource verification failed. Inspect $log"
}
$names = @('gear','edge','eyes','lens','scene','render')
if ($WithDance) { $names += 'library','preview' }
$hashes = foreach ($name in $names) {
    $file = Get-Item -LiteralPath "$work/Build/ClientResources/characterbridge-$name.bundle"
    $stream = $file.OpenRead()
    try {
        $header = [byte[]]::new(64)
        if ($stream.Read($header,0,64) -ne 64 -or [Text.Encoding]::ASCII.GetString($header) -cnotmatch '(?s)^UnityFS\x00.{4}[^\x00]*\x006000\.5\.7f1\x00') {
            throw "Unexpected UnityFS version in $name"
        }
    } finally { $stream.Dispose() }
    "$((Get-FileHash -LiteralPath $file.FullName).Hash)  $($file.Name)"
}
$hashes | Set-Content -LiteralPath "$work/Build/ClientResources/SHA256SUMS.txt" -Encoding utf8
Write-Host "Unity 6 PASS $expected bundles. The isolated output is not deployed."
if ($PassThru) { $work }
