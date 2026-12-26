#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]] $Workspaces,
    [string] $Editor = $env:CB_UNITY,
    [switch] $VerifyInputs,
    [switch] $ManagedCloth,
    [switch] $WithRoles,
    [switch] $WithDance,
    [string] $SharedActions,
    [string] $TravelDirectory,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string] $SharedDigest,
    [string] $CompareCloth,
    [ValidateRange(60,3600)][int] $TimeoutSeconds=900
)
$ErrorActionPreference = 'Stop'
$sdk = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/WorkspaceCleanup.ps1"
. "$PSScriptRoot/Unity6Checks.ps1"
if ($TravelDirectory -and !$SharedActions) { throw 'Travel verification requires a shared motion bundle.' }
if ($SharedActions -or $SharedDigest) {
    if (!$WithDance -or !$SharedActions -or !$SharedDigest) { throw 'Provide -WithDance, -SharedActions and -SharedDigest together.' }
    $SharedActions = (Get-Item -LiteralPath $SharedActions).FullName
    Assert-CbUnity6Bundle $SharedActions
}
if (!$Workspaces.Count) { throw 'Supply at least one verified local role workspace.' }
if ($CompareCloth) {
    if (!$ManagedCloth) { throw 'Use -ManagedCloth to compare with a component run.' }
    Assert-CbPlainPath "$CompareCloth/Run.log" -IgnorePins
    $reference = Get-Content -LiteralPath "$CompareCloth/Run.log"
}
$trial = & "$PSScriptRoot/TestUnity6.ps1" -Editor $Editor -PassThru -BuildBundles -WithDance:$WithDance -VerifyInputs:$VerifyInputs
$receipt = Get-Content -LiteralPath "$sdk/SHA256SUMS.txt"
$inputs = @{
    'Author/upper.paths'='upper.paths'
    'Author/hand.paths'='hand.paths'
    'Tests/InteractionTests.cs'='Unity/Assets/InteractionTests.cs'
    'Tests/LiveOverviewTests.cs'='Unity/Assets/LiveOverviewTests.cs'
    'Tests/PreviewStageTests.cs'='Unity/Assets/PreviewStageTests.cs'
    'Tests/RenderBudgetTests.cs'='Unity/Assets/RenderBudgetTests.cs'
    'Tests/MotionStudy.cs'='Unity/Assets/MotionStudy.cs'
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
    'Client/IL2CPP/OverviewOptics.cs'='Unity/Assets/OverviewOptics.cs'
    'Client/IL2CPP/OverviewGaze.cs'='Unity/Assets/OverviewGaze.cs'
    'Client/IL2CPP/SceneSpeech.cs'='Unity/Assets/SceneSpeech.cs'
    'Client/IL2CPP/SceneWeather.cs'='Unity/Assets/SceneWeather.cs'
    'Client/IL2CPP/PreviewStage.cs'='Unity/Assets/PreviewStage.cs'
    'Client/IL2CPP/RoleReadiness.cs'='Unity/Assets/RoleReadiness.cs'
    'Client/IL2CPP/PortraitPass.cs'='Unity/Assets/PortraitPass.cs'
    'Client/IL2CPP/PreviewGrip.cs'='Unity/Assets/PreviewGrip.cs'
    'Tests/PreviewGripUnityShim.cs'='Unity/Assets/PreviewGripUnityShim.cs'
    'Client/IL2CPP/PreviewHostTint.cs'='Unity/Assets/PreviewHostTint.cs'
    'Client/IL2CPP/HandBindings.cs'='Unity/Assets/HandBindings.cs'
    'Client/GearVisibility.cs'='Unity/Assets/GearVisibility.cs'
    'Client/GearPass.cs'='Unity/Assets/GearPass.cs'
    'Tests/GearPassTests.cs'='Unity/Assets/GearPassTests.cs'
    'Tests/LensFixture.shader'='Unity/Assets/LensFixture.shader'
    'Client/LensPass.cs'='Unity/Assets/LensPass.cs'
    'Tests/GearVisibilityTests.cs'='Unity/Assets/GearVisibilityTests.cs'
}
if ($WithDance) {
    foreach ($script in 'Tests/Dance27/OrbitWitness.cs','Tests/Dance27/OrbitTests.cs','Dance/ActionPreview.cs','Tests/PlaybackTests.cs') {
        $inputs[$script] = 'Unity/Assets/' + [IO.Path]::GetFileName($script)
    }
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
if ($ManagedCloth -or $WithDance) {
    $rsp = "$trial/Unity/Assets/csc.rsp"
    if (Test-Path -LiteralPath $rsp) { throw "Unexpected compiler settings in new test project" }
    $symbols = @(if ($ManagedCloth) { 'CB_MANAGED_CLOTH' }; if ($WithDance) { 'CB_DANCE_TEST' })
    Set-Content -LiteralPath $rsp -Encoding utf8 -Value ('-define:' + ($symbols -join ';'))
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
    if ($WithRoles) {
        if ($id -cnotin 'Perlica','Daniya') { throw "No IL2CPP pilot module for $id" }
        $root = Join-Path (Split-Path $sdk -Parent) "RolePacks/$id"
        $destination = "$trial/Unity/Assets/LocalRoles/$id"
        [void][IO.Directory]::CreateDirectory($destination)
        Assert-CbPlainPath $root -IgnorePins
        foreach ($script in Get-ChildItem -LiteralPath $root -File -Filter '*.cs') {
            Assert-CbPlainPath $script.FullName -IgnorePins
            [IO.File]::Copy($script.FullName,"$destination/$($script.Name)",$false)
        }
    }
    $name = $id.ToLowerInvariant()
    Assert-CbPlainPath "$workspace/role-bundles.sha256" -IgnorePins
    $hashes = Get-Content -LiteralPath "$workspace/role-bundles.sha256"
    $keys = @("characterbridge/$name.bundle","volcano_$name/head.bundle","volcano_$name/top.bundle","volcano_$name/bottom.bundle","volcano_$name/hands.bundle")
    if ($WithDance -and ($hashes -clike "*  characterbridge/actions/$name.bundle")) {
        $keys += "characterbridge/actions/$name.bundle"
    }
    foreach ($key in $keys) {
        $rel = "SPT_Runtime/user/mods/Volcano-$id/bundles/$key"
        $src = "$workspace/ServerStage/$rel"
        Assert-CbUnity6Bundle $src
        $dest = "$stage/$rel"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.File]::Copy($src,$dest,$false)
        if ($hashes -cnotcontains "$((Get-FileHash -LiteralPath $dest).Hash)  $key") { throw "Changed bundle $key" }
    }
}
if ($SharedActions) {
    if ($TravelDirectory) {
        . "$PSScriptRoot/Travel.ps1"
        Copy-CbTravel -Directory $TravelDirectory -Destination "$stage/Travel"
    }
    $file = "$stage/shared-actions.bundle"
    [IO.File]::Copy($SharedActions,$file,$false)
    if ((Get-FileHash -LiteralPath $file).Hash -ne $SharedDigest) { throw 'Changed shared action bundle' }
}
# These legacy Editor tests read CB_GAME. Keep their inputs local and prevent inherited trace writes.
$game = $env:CB_GAME
$trace = $env:CB_WRIST_TRACE
try {
    $env:CB_GAME = $stage
    $env:CB_WRIST_TRACE = $null
    $run = @{ Editor=(Get-Item -LiteralPath $Editor).FullName; Workspace=$trial; TimeoutSeconds=$TimeoutSeconds }
    if ($WithDance) { Invoke-CbUnity6 @run -Step Orbit -Method 'OrbitTests.Run' -Expected 'ORBIT PASS' }
    Invoke-CbUnity6 @run -Step Scene -Method 'SceneReceiverTests.Run' -Expected 'SCENE FIXTURE PASS'
    Invoke-CbUnity6 @run -Step Surface -Method 'PmxSurfaceTests.Run' -Expected 'PMX SURFACE PASS'
    # Only the legacy ink fixture expects a loose shared shader. Reuse the
    # just-built resource in the isolated stage, never the installed client.
    $shared = "$trial/Build/ClientResources/characterbridge-render.bundle"
    Assert-CbUnity6Bundle $shared
    $plugins = "$stage/BepInEx/plugins/CharacterBridge"
    [void][IO.Directory]::CreateDirectory($plugins)
    [IO.File]::Copy($shared,"$plugins/characterbridge-render.bundle",$false)
    $ink = @('GENERAL INK PASS') + @(foreach ($id in $ids) { "CB EYES VERIFIED $id" })
    Invoke-CbUnity6 @run -Step Ink -Method 'GeneralInkTests.Run' -Expected $ink
    if ($ids -contains 'Daniya' -and $ids -contains 'Perlica') {
        Invoke-CbUnity6 @run -Step Budget -Method 'RenderBudgetTests.Run' -Expected @(
            'DUAL CAPTURE PASS 1920x1080','DUAL CAPTURE PASS 3840x2160','DUAL CAPTURE PASS 5420x2464',
            'DUAL CAPTURE PASS 1280x720','OVERLAP RESTORE PASS 1280',
            'SHADOW PASS','RENDER BUDGET PASS')
    }
    $lines = Get-Content -LiteralPath "$trial/Ink.log"
    foreach ($id in $ids) {
        $priority = @($lines -clike "CB PRIORITY $id|*")
        if ($priority.Count -ne 1) { throw "Missing or duplicate ink priority $id" }
        Write-Host $priority[0]
    }
    foreach ($mode in 'Run','Rifles','Props','Wrists') {
        $markers = @('INTERACTION complete')
        if ($mode -eq 'Rifles') { $markers += 'ANIMATOR STATE PASS reads=1000 bytes=0','MOTION MATH PASS samples=12288','PMX MATERIAL MATH PASS samples=8192','HAND MATH PASS samples=4096' }
        if ($mode -eq 'Run') { $markers += 'WORKSHOP GEAR PASS', 'WORKSHOP LENS PASS' }
        if ($mode -eq 'Run' -and $WithRoles) {
            foreach ($id in $ids) { $markers += "WORKSHOP EXTENSION PASS $id" }
        }
        if ($mode -eq 'Run') { $markers += 'GEAR VISIBILITY PASS','GRIP complete','CB MENU PASS original flags/late child/replacement/nested view/cleanup/offset/rotation' }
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
                    "PALM REBIND PASS $id"
                    "BODY PROBE PASS $id frames=31"
                    "OVERVIEW PASS $id updates=120 bytes=0"
                    "OVERVIEW OWNERSHIP PASS $id"
                    "LIVE OVERVIEW PASS $id"
                    "PORTRAIT OVERVIEW PASS $id"
                    "PORTRAIT layout pixels $id"
                    "PORTRAIT CORE PASS $id"
                    "PREVIEW SURFACES PASS $id"
                    "PORTRAIT RECOVERY PASS $id differences=0"
                    "SIZE PASS native/view/restore/ownership"
                    if ($id -in 'Daniya','Perlica') { "HAND VOLUME $id "; "HAND SAMPLE PASS $id" }
                    "PREVIEW LATE POSE PASS $id"
                    "PREVIEW HANDOFF PASS $id"
                    "WORLD REBIND PASS $id"
                    "HAND SCALE PASS $id"
                    "HAND STAGE PASS $id"
                    "PLAYER MONO PASS $id"
                    "PLAYER VIEWPORT PASS $id"
                    foreach ($rate in 30,60,120) { "WORLD SPEECH PASS $id hz=$rate " }
                    "SPEECH ALLOC PASS $id 120 updates=0"
                    "WORLD SENSOR PASS $id"
                    "WORLD WEATHER PASS $id"
                    "WORLD SCREEN PASS $id"
                    "WORLD LAYOUT PASS $id mode=group"
                    "WORLD LAYOUT PASS $id mode=single"
                    "PLAYER LIFECYCLE PASS $id"
                    "WORKSHOP RESIZE PASS $id"
                    "WORKSHOP FIT PASS $id"
                    "WORKSHOP FIRST CAMERA PASS $id"
                    "PORTRAIT SCISSOR PASS $id"
                    "LOCAL RESOLVE PASS $id coverage=3840/12288"
                    foreach ($size in '3840x2160','5420x2464') {
                        "PORTRAIT RESOLVE PASS $id $size"
                        if ($id -in 'Daniya','Perlica') { "PORTRAIT POOL PASS $id $size" }
                        "CB VECTOR PASS $id $size"
                    }
                    "DETAIL PASS $id "
                    if ($WithDance) { "PLAYBACK PASS $id " }
                    if ($TravelDirectory) { "TRAVEL PASS $id " }
                    "WORKSHOP MOTION PASS $id"
                    if ($id -in 'Daniya','Perlica') {
                        foreach ($rate in 30,60,120) {
                            "MOTION COST $id hz=$rate "
                            "MOTION TRIAL $id hz=$rate "
                            "MOTION ADAPT $id hz=$rate "
                            "SPRING TRACE $id hz=$rate "
                        }
                    }
                    "PORTRAIT EYES PASS $id"
                    "EYE SIGNALS PASS $id"
                    "PORTRAIT GAZE PASS $id"
                    foreach ($rate in 30,60,120) { "OVERVIEW MOTION PASS $id managed=$([bool]$ManagedCloth) hz=$rate " }
                    "HAND BINDINGS PASS $id updates=120 bytes=0"
                    "MATERIAL CHANNELS PASS $id controls="
                    "ALLOC $id 120 updates=0"
                    foreach ($rate in 30,60,120) { "CHECK $id fps=$rate "; "GRIP $id fps=$rate " }
                }
                Rifles { "KIT QUALITY PASS $id "; foreach ($rate in 30,60,120) { "RIFLE $id hz=$rate "; "WORLD GRIP PASS $id hz=$rate "; "PREVIEW INSPECT PASS $id hz=$rate "; "WORKSHOP SCALE PASS $id hz=$rate " } }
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
    # This matrix generates role shaders. Keep it last so those changes cannot
    # influence the role, camera or interaction checks in this same project.
    Invoke-CbUnity6 @run -Step Faces -Method 'CBFaceSceneTests.Run' -Expected @(
        'FACE V1 PASS 30 60 120 Hz, mirror, isolated PMX 3/4'
        'LIGHTING3 PASS isolation curve 30/60/120'
        'CHECK FaceScene matrix PASS 7'
    )
} finally {
    $env:CB_GAME = $game
    $env:CB_WRIST_TRACE = $trace
}
$trial
