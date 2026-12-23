# Local CBX sidecars belong to the action owner. Only accept explicitly
# selected inputs and never infer them from the installed game.
function Copy-CbTravel {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$Destination)
    Assert-CbPlainPath $Directory -IgnorePins
    $files = @(Get-ChildItem -LiteralPath $Directory -Filter '*.xz' -File | Sort-Object Name)
    if (!$files.Count) { throw "No CBX tracks in $Directory" }
    [void][IO.Directory]::CreateDirectory($Destination)
    foreach ($file in $files) {
        Assert-CbPlainPath $file.FullName -IgnorePins
        if ($file.Name -cnotmatch '^[a-f0-9]{64}\.xz$' -or $file.Length -lt 24 -or $file.Length -gt 86420) {
            throw "Invalid travel filename or size $file"
        }
        $target = Join-Path $Destination $file.Name
        [IO.File]::Copy($file.FullName,$target,$false)
        $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($target))
        try {
            $tag = $reader.ReadUInt32()
            $count = $reader.ReadInt32()
            $stride = if ($tag -eq 0x31584243) { 8 } elseif ($tag -eq 0x32584243) { 12 } else { throw "Invalid CBX header $file" }
            if ($count -lt 2 -or $count -gt 7201 -or $reader.BaseStream.Length -ne (8+$stride*$count)) {
                throw "Invalid CBX frame count $file"
            }
            $closure = 0.0
            for ($i=0; $i -lt $count; ++$i) {
                $x = $reader.ReadSingle()
                $z = $reader.ReadSingle()
                if (!(($x*$x+$z*$z) -le .25) -or ($stride -eq 12 -and !([Math]::Abs($reader.ReadSingle()) -le .5))) {
                    throw "Invalid CBX coordinate $file frame $i"
                }
                if ($i -eq 0 -or $i -eq ($count-1)) { $closure += [Math]::Abs($x)+[Math]::Abs($z) }
            }
            if ($closure -gt .002) { throw "Unclosed CBX loop $file" }
        } finally { $reader.Dispose() }
        if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
            throw "Changed travel file $file"
        }
    }
    Write-Host "CBX PASS $($files.Count) tracks"
}
