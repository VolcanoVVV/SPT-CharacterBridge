#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]] $Workspaces,
    [string] $Editor = $env:CB_UNITY,
    [switch] $VerifyInputs,
    [switch] $ManagedCloth,
    [string] $CompareCloth,
    [ValidateRange(60,3600)][int] $TimeoutSeconds=900
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
if (!$Workspaces.Count) { throw 'Supply at least one verified local role workspace.' }
if ($CompareCloth) {
    if (!$ManagedCloth) { throw 'Use -ManagedCloth to compare with a component run.' }
    Assert-CbPlainPath "$CompareCloth/Run.log" -IgnorePins
    $reference = Get-Content -LiteralPath "$CompareCloth/Run.log"
}
$trial = & "$PSScriptRoot/TestUnity6.ps1" -Editor $Editor -PassThru -BuildBundles -VerifyInputs:$VerifyInputs
$receipt = Get-Content -LiteralPath "$sdk/SHA256SUMS.txt"
$inputs = @{
    'Author/upper.paths'='upper.paths'
    'Author/hand.paths'='hand.paths'
    'Tests/InteractionTests.cs'='Unity/Assets/InteractionTests.cs'
    'Tests/LiveOverviewTests.cs'='Unity/Assets/LiveOverviewTests.cs'
    'Tests/OverviewMotionTests.cs'='Unity/Assets/OverviewMotionTests.cs'
    'Tests/NativeRig/BodyExercise.cs'='Unity/Assets/BodyExercise.cs'
    'Tests/NativeRig/LiveOverview.cs'='Unity/Assets/LiveOverview.cs'
    'Tests/NativeRig/ProbeSkeleton.cs'='Unity/Assets/ProbeSkeleton.cs'
    'Tests/MeleeGripTests.cs'='Unity/Assets/MeleeGripTests.cs'
    'Tests/PreviewHeldTests.cs'='Unity/Assets/PreviewHeldTests.cs'
    'Client/IL2CPP/BodyBindings.cs'='Unity/Assets/BodyBindings.cs'
    'Client/IL2CPP/OverviewRig.cs'='Unity/Assets/OverviewRig.cs'
    'Client/IL2CPP/OverviewPortrait.cs'='Unity/Assets/OverviewPortrait.cs'
    'Client/IL2CPP/PortraitResources.cs'='Unity/Assets/PortraitResources.cs'
    'Client/IL2CPP/PortraitStyle.cs'='Unity/Assets/PortraitStyle.cs'
    'Client/IL2CPP/OverviewMotion.cs'='Unity/Assets/OverviewMotion.cs'
    'Client/IL2CPP/HandBindings.cs'='Unity/Assets/HandBindings.cs'
    'Client/GearVisibility.cs'='Unity/Assets/GearVisibility.cs'
    'Tests/GearVisibilityTests.cs'='Unity/Assets/GearVisibilityTests.cs'
}
foreach ($key in $inputs.Keys) {
    $source = Join-Path $sdk $key
    $dest = Join-Path $trial $inputs[$key]
    Assert-CbPlainPath $source -IgnorePins
    [IO.File]::Copy($source,$dest,$false)
    if ($VerifyInputs -and $receipt -notcontains "$((Get-FileHash -LiteralPath $dest).Hash)  $key") {
        throw "SDK input changed: $key"
    }
}
if ($ManagedCloth) {
    $rsp = "$trial/Unity/Assets/csc.rsp"
    if (Test-Path -LiteralPath $rsp) { throw "Unexpected compiler settings in new test project" }
    Set-Content -LiteralPath $rsp -Encoding utf8 -Value '-define:CB_MANAGED_CLOTH'
}
$ids = [Collections.Generic.List[string]]::new()
$stage = "$trial/ServerStage"
foreach ($workspace in $Workspaces) {
    Assert-CbPlainPath "$workspace/Profiles" -IgnorePins
    $profiles = @(Get-ChildItem -LiteralPath "$workspace/Profiles" -File -Filter '*.json')
    $id = $profiles[0].BaseName
    if ($profiles.Count -ne 1 -or $id -cnotmatch '^[A-Za-z][A-Za-z0-9]{1,29}$' -or $id -in $ids) {
        throw "Expected one unique role: $workspace"
    }
    $ids.Add($id)
    $name = $id.ToLowerInvariant()
    Assert-CbPlainPath "$workspace/role-bundles.sha256" -IgnorePins
    $hashes = Get-Content -LiteralPath "$workspace/role-bundles.sha256"
    foreach ($key in "characterbridge/$name.bundle","volcano_$name/head.bundle","volcano_$name/top.bundle","volcano_$name/bottom.bundle","volcano_$name/hands.bundle") {
        $rel = "SPT_Runtime/user/mods/Volcano-$id/bundles/$key"
        $src = "$workspace/ServerStage/$rel"
        Assert-CbUnity6Bundle $src
        $dest = "$stage/$rel"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.File]::Copy($src,$dest,$false)
        if ($hashes -cnotcontains "$((Get-FileHash -LiteralPath $dest).Hash)  $key") { throw "Changed bundle $key" }
    }
}
# These legacy Editor tests read CB_GAME. Keep their inputs local and prevent inherited trace writes.
$game = $env:CB_GAME
$trace = $env:CB_WRIST_TRACE
try {
    $env:CB_GAME = $stage
    $env:CB_WRIST_TRACE = $null
    $run = @{ Editor=(Get-Item -LiteralPath $Editor).FullName; Workspace=$trial; TimeoutSeconds=$TimeoutSeconds }
    Invoke-CbUnity6 @run -Step Scene -Method 'SceneReceiverTests.Run' -Expected 'SCENE FIXTURE PASS'
    foreach ($mode in 'Run','Rifles','Props','Wrists') {
        $markers = @('INTERACTION complete')
        if ($mode -eq 'Run') { $markers += 'GEAR VISIBILITY PASS','GRIP complete','CB MENU PASS original flags/late child/replacement/nested view/cleanup/offset' }
        Invoke-CbUnity6 @run -Step $mode -Method "InteractionTests.$mode" -Expected $markers
        $lines = Get-Content -LiteralPath "$trial/$mode.log"
        if ($lines -match 'Dimensions of color surface .*do not match dimensions of depth surface') {
            throw "Color and depth attachment mismatch in $mode.log"
        }
        foreach ($id in $ids) {
            $required = switch ($mode) {
                Run {
                    "DISPLAY PASS $id pmx="
                    "ROSTER PASS $id"
                    "BINDINGS PASS $id"
                    "BODY PROBE PASS $id frames=31"
                    "OVERVIEW PASS $id updates=120 bytes=0"
                    "OVERVIEW OWNERSHIP PASS $id"
                    "LIVE OVERVIEW PASS $id"
                    "PORTRAIT OVERVIEW PASS $id"
                    "PORTRAIT layout pixels $id"
                    "PORTRAIT CORE PASS $id"
                    foreach ($rate in 30,60,120) { "OVERVIEW MOTION PASS $id managed=$([bool]$ManagedCloth) hz=$rate " }
                    "HAND BINDINGS PASS $id updates=120 bytes=0"
                    "MATERIAL CHANNELS PASS $id controls="
                    "ALLOC $id 120 updates=0"
                    foreach ($rate in 30,60,120) { "CHECK $id fps=$rate "; "GRIP $id fps=$rate " }
                }
                Rifles { foreach ($rate in 30,60,120) { "RIFLE $id hz=$rate " } }
                Props { foreach ($rate in 30,60,120) { "PROPS $id hz=$rate " } }
                Wrists { "WRIST $id seam=" }
            }
            foreach ($marker in $required) {
                $matchesFound = @($lines -cmatch ('^'+[regex]::Escape($marker)))
                if ($matchesFound.Count -ne 1) { throw "Expected one '$marker' in $mode.log" }
                Write-Host $matchesFound[0]
            }
            if ($CompareCloth -and $mode -eq 'Run') {
                foreach ($rate in 30,60,120) {
                    $pattern = '^OVERVIEW MOTION PASS '+$id+' managed=False hz='+$rate+' bytes=0 '
                    if (@($reference -cmatch $pattern).Count -ne 1) { throw "Missing component result $id $rate" }
                    $file = "cloth-$id-$rate.bin"
                    Assert-CbPlainPath "$CompareCloth/$file" -IgnorePins
                    $data = [IO.File]::ReadAllBytes("$trial/$file")
                    $baseline = [IO.File]::ReadAllBytes("$CompareCloth/$file")
                    if ($data.Length -ne $baseline.Length -or $data.Length % (12*16*$rate)) {
                        throw "Mismatched cloth sample count $id $rate"
                    }
                    $peak = 0.0
                    for ($offset=0; $offset -lt $data.Length; $offset+=12) {
                        $sq = 0.0
                        for ($axis=$offset; $axis -lt $offset+12; $axis+=4) {
                            $diff = [BitConverter]::ToSingle($data,$axis)-[BitConverter]::ToSingle($baseline,$axis)
                            $sq += $diff*$diff
                        }
                        $peak = [Math]::Max($peak,$sq)
                    }
                    $mm = [Math]::Sqrt($peak)*1000
                    if (![double]::IsFinite($mm) -or $mm -gt 0.1) { throw "Cloth mismatch $id $rate Hz: $mm mm" }
                    Write-Host "CLOTH PARITY $id hz=$rate points=$($data.Length/12) maxMM=$mm"
                }
            }
        }
    }
} finally {
    $env:CB_GAME = $game
    $env:CB_WRIST_TRACE = $trace
}
$trial
