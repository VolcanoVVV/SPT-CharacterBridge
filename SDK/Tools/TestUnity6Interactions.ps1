#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]] $Workspaces,
    [string] $Editor = $env:CB_UNITY,
    [switch] $VerifyInputs,
    [ValidateRange(60,3600)][int] $TimeoutSeconds=900
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
if (!$Workspaces.Count) { throw 'Supply at least one verified local role workspace.' }
$trial = & "$PSScriptRoot/TestUnity6.ps1" -Editor $Editor -PassThru -VerifyInputs:$VerifyInputs
$receipt = Get-Content -LiteralPath "$sdk/SHA256SUMS.txt"
$inputs = @{
    'Author/upper.paths'='upper.paths'
    'Author/hand.paths'='hand.paths'
    'Tests/InteractionTests.cs'='Unity/Assets/InteractionTests.cs'
    'Tests/LiveOverviewTests.cs'='Unity/Assets/LiveOverviewTests.cs'
    'Tests/NativeRig/BodyExercise.cs'='Unity/Assets/BodyExercise.cs'
    'Tests/NativeRig/LiveOverview.cs'='Unity/Assets/LiveOverview.cs'
    'Tests/NativeRig/ProbeSkeleton.cs'='Unity/Assets/ProbeSkeleton.cs'
    'Tests/MeleeGripTests.cs'='Unity/Assets/MeleeGripTests.cs'
    'Tests/PreviewHeldTests.cs'='Unity/Assets/PreviewHeldTests.cs'
    'Client/IL2CPP/BodyBindings.cs'='Unity/Assets/BodyBindings.cs'
    'Client/IL2CPP/OverviewRig.cs'='Unity/Assets/OverviewRig.cs'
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
    foreach ($mode in 'Run','Rifles','Props','Wrists') {
        $markers = @('INTERACTION complete')
        if ($mode -eq 'Run') { $markers += 'GEAR VISIBILITY PASS','GRIP complete','CB MENU PASS original flags/late child/replacement/nested view/cleanup/offset' }
        Invoke-CbUnity6 @run -Step $mode -Method "InteractionTests.$mode" -Expected $markers
        $lines = Get-Content -LiteralPath "$trial/$mode.log"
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
        }
    }
} finally {
    $env:CB_GAME = $game
    $env:CB_WRIST_TRACE = $trace
}
$trial
