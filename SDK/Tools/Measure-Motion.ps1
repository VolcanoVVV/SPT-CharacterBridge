#requires -Version 7.0
<#
.SYNOPSIS
Compare two Unity 6 role replays, or summarize a Ctrl+F8 combat CSV.
#>
[CmdletBinding(DefaultParameterSetName='Replay')]
param(
    [Parameter(Mandatory,ParameterSetName='Replay')][string]$Reference,
    [Parameter(Mandatory,ParameterSetName='Replay')][string]$Candidate,
    [Parameter(ParameterSetName='Replay')][ValidateRange(0,1000)][double]$MaxAdaptiveMm=1,
    [Parameter(Mandatory,ParameterSetName='Raid')][string]$Csv
)
$ErrorActionPreference='Stop'
$invariant=[Globalization.CultureInfo]::InvariantCulture
function Read-MotionNumber([string]$Value) {
    $n=[double]::Parse($Value,[Globalization.NumberStyles]::Float,$invariant)
    if (![double]::IsFinite($n) -or $n -lt 0) { throw "Invalid measurement $Value" }
    return $n
}
if ($PSCmdlet.ParameterSetName -eq 'Raid') {
    $rows=@(Import-Csv -LiteralPath $Csv)
    if (!$rows.Count) {throw 'Empty capture'}
    $fields=$rows[0].PSObject.Properties.Name
    foreach ($column in 'frame_ms','secondary_ms','route') {
        if ($column -notin $fields) {throw "Missing $column"}
    }
    $motion=@('motion_setup_ms','motion_chains_ms','motion_fit_ms','motion_panels_ms','motion_contacts_ms','motion_arms_ms','motion_write_ms')
    $detailed='motion_steps' -in $fields
    $parts=@('motion_before_ms','motion_after_ms','motion_upper_ms','motion_hem_ms')
    $probe=$parts+@('motion_fit_cycles','thread_cycles','il2cpp_start_bytes','il2cpp_end_bytes')
    $breakdown=@($probe | Where-Object {$_ -in $fields}).Count -gt 0
    if ($breakdown) {
        if (!$detailed) {throw 'Missing base motion capture'}
        foreach ($column in $probe) {
            if ($column -notin $fields) {throw "Incomplete motion probes, missing $column"}
        }
        $motion+=$parts
    }
    if ($detailed) {
        foreach ($column in $motion+@('motion_passes')) {
            if ($column -notin $fields) {throw "Incomplete motion capture, missing $column"}
        }
    }
    foreach ($group in $rows | Group-Object route) {
        $n=$group.Count
        $drops=$heapRows=$netPauses=$lateFit=$cycles=0
        $dominant=@{motion_after_ms=0;motion_upper_ms=0;motion_hem_ms=0}
        $total=0.0
        $slow=0
        $spikes=0
        $steps=0
        $passes=0
        $times=[double[]]::new($n)
        $i=0
        $sums=@{}
        foreach ($row in $group.Group) {
            $ms=Read-MotionNumber $row.frame_ms
            $total+=$ms
            $time=Read-MotionNumber $row.secondary_ms
            $times[$i++]=$time
            if ($ms -gt 1000/30) { $slow++;if ($time -gt 20) {$spikes++} }
            if (!$detailed) {continue}
            foreach ($column in $motion) { $sums[$column]+=(Read-MotionNumber $row.$column) }
            $steps+=Read-MotionNumber $row.motion_steps
            $passes+=Read-MotionNumber $row.motion_passes
            if ($breakdown) {
                $start=Read-MotionNumber $row.il2cpp_start_bytes
                $end=Read-MotionNumber $row.il2cpp_end_bytes
                $thread=Read-MotionNumber $row.thread_cycles
                $fitCycles=Read-MotionNumber $row.motion_fit_cycles
                if ($start -gt 0 -and $end -gt 0) {
                    $heapRows++
                    if ($end -lt $start) {$drops++}
                }
                if ($thread -gt 0 -and $fitCycles -gt 0) {$cycles++}
                if ('dotnet_pause_ms' -in $fields -and (Read-MotionNumber $row.dotnet_pause_ms) -gt 0) {$netPauses++}
                $fit=Read-MotionNumber $row.motion_fit_ms
                $sum=0.0
                $peak=-1.0
                foreach ($key in $parts[1..3]) {
                    $value=Read-MotionNumber $row.$key
                    $sum+=$value
                    if ($value -gt $peak) { $largest=$key; $peak=$value }
                }
                if ([math]::Abs($sum-$fit) -gt .00021) {throw "Fit time mismatch at frame $($row.frame)"}
                if ($fit -gt 20) { $lateFit++; $dominant[$largest]++ }
            }
        }
        if ($total -le 0) { throw 'Invalid capture duration' }
        [Array]::Sort($times)
        $result=[ordered]@{
            Route=$group.Name; Frames=$n; FPS=[math]::Round(1000*$n/$total,2)
            SecondaryMs=[math]::Round(($times | Measure-Object -Average).Average,4)
            SecondaryP99Ms=$times[[math]::Ceiling(.99*$n)-1]
            SlowFrames=$slow; SlowWithSecondaryOver20=$spikes; Detailed=$detailed
        }
        if ($detailed) {
            $result.Steps=$steps; $result.ContactPasses=$passes
            foreach ($column in $motion) { $result[$column]=[math]::Round($sums[$column]/$n,4) }
        }
        if ($breakdown) {
            $result.FitOver20=$lateFit
            $result.RoleDominant=$dominant.motion_after_ms
            $result.UpperDominant=$dominant.motion_upper_ms
            $result.HemDominant=$dominant.motion_hem_ms
            $result.HeapSamples=$heapRows
            $result.HeapDecreases=$drops
            $result.FitCycleSamples=$cycles
            $result.DotNetPauseFrames=$netPauses
        }
        [pscustomobject]$result
    }
    return
}
function Read-MotionReplay([string]$Log) {
    $samples=@{}
    foreach ($line in Get-Content -LiteralPath $Log) {
        if ($line -cnotmatch '^(SPRING TRACE|MOTION COST|MOTION ADAPT) ([A-Za-z0-9]+) hz=(30|60|120) (.+)$') {continue}
        $kind=$Matches[1]
        $tag=$Matches[2]+'-'+$Matches[3]
        $fields=$Matches[4]
        if (!$samples.ContainsKey($tag)) { $samples[$tag]=@{} }
        if ($samples[$tag].ContainsKey($kind)) {throw "Duplicate $tag $kind"}
        $data=@{}
        foreach ($pair in $fields.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)) {
            $k,$v=$pair.Split('=',2)
            if (!$v -or $data.ContainsKey($k)) {throw "Invalid $pair"}
            $data[$k]=$v
        }
        $samples[$tag][$kind]=$data
    }
    if (!$samples.Count) {throw "No replay stamps in $Log"}
    foreach($id in @($samples.Keys | ForEach-Object { $_.Split('-')[0] } | Sort-Object -Unique)) {
        foreach($hz in 30,60,120) {
            if (!$samples.ContainsKey("$id-$hz") -or !$samples["$id-$hz"]['SPRING TRACE']) {throw "Missing $id $hz Hz trace"}
        }
    }
    return $samples
}
$baseline=Read-MotionReplay $Reference
$trial=Read-MotionReplay $Candidate
if (Compare-Object @($baseline.Keys) @($trial.Keys)) {throw 'Different replay sets'}
foreach ($tag in $baseline.Keys | Sort-Object) {
    $old=$baseline[$tag]['SPRING TRACE']
    $new=$trial[$tag]['SPRING TRACE']
    foreach ($key in 'nodes','active','frames','resets','sha') {
        if (!$old[$key] -or $old[$key] -cne $new[$key]) {throw "$tag $key mismatch"}
    }
    if ($new.sha -notmatch '^[0-9A-F]{64}$') {throw "Invalid digest $tag"}
    $cost=$trial[$tag]['MOTION COST']
    $adaptive=$trial[$tag]['MOTION ADAPT']
    if (!$cost -or $cost.alloc -ne '0' -or !$adaptive) {throw "Missing measurements or allocation in $tag"}
    $peak=Read-MotionNumber $adaptive.maxMM
    if ($peak -gt $MaxAdaptiveMm) {throw "$tag adaptive drift $peak mm"}
    [pscustomobject]@{
        Replay=$tag; Poses=[long]$new.nodes*[long]$new.frames; Same=$true
        MedianMs=Read-MotionNumber $cost.median; P95Ms=Read-MotionNumber $cost.p95
        AdaptiveMaxMm=$peak; AllocatedBytes=0
    }
}
