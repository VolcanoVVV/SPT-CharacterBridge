#requires -Version 7.0
# Dot-source from the SDK checks. Run each step in a fresh editor process.
function Assert-CbCoreInput([string]$Path, [string]$Digest, [switch]$IsolatedCopy) {
    if ((Get-FileHash -LiteralPath $Path).Hash -eq $Digest) { return }
    # Some Windows checkouts predate the SDK's LF attributes. Accept only
    # exact recorded bytes after CRLF conversion, never edit a source.
    $utf = [Text.UTF8Encoding]::new($false,$true)
    $source = $utf.GetString([IO.File]::ReadAllBytes($Path))
    $canonical = $utf.GetBytes($source.Replace("`r`n","`n"))
    if ($source.Contains([char]0) -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($canonical)) -ne $Digest) {
        throw "Changed Unity input $Path"
    }
    if ($IsolatedCopy) { [IO.File]::WriteAllBytes($Path,$canonical) }
}

function Invoke-CbUnity6 {
    param(
        [string]$Editor, [string]$Workspace, [string]$Step, [string]$Method,
        [string[]]$Expected, [ValidateRange(60,3600)][int]$TimeoutSeconds = 900
    )
    $project = Join-Path $Workspace 'Unity'
    $log = Join-Path $Workspace "$Step.log"
    if ((Test-Path -LiteralPath $log) -or (Test-Path -LiteralPath "$project/Temp/UnityLockfile")) {
        throw "Existing log or active editor. Keep this workspace for diagnosis: $Workspace"
    }
    $arguments = '-batchmode -quit -accept-apiupdate -force-d3d11 -projectPath "' + $project +
                 '" -executeMethod ' + $Method + ' -logFile "' + $log + '"'
    $process = Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Write-Host "Unity $Method PID $($process.Id) log $log"
    if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
        throw "Unity timed out. PID $($process.Id) retained. Inspect $log before starting another editor."
    }
    if (!(Test-Path -LiteralPath $log -PathType Leaf)) { throw "No Unity log: $log" }
    if (Select-String -LiteralPath $log -SimpleMatch 'not registered because your license' -Quiet) {
        throw "Unity rejected package registration due to licensing. Check Unity Hub and $log"
    }
    $errors = 'Shader error|error CS[0-9]+|^\S*Exception\s*:|^Rethrow as |Registered 0 packages:|^Assertion failed|referenced script .* is missing'
    $failure = Select-String -LiteralPath $log -Pattern $errors | Select-Object -First 1
    if ($process.ExitCode -ne 0 -or $failure) {
        throw "Unity $Method failed (exit $($process.ExitCode), line $($failure.LineNumber)). Inspect $log"
    }
    foreach ($marker in $Expected) {
        if (!(Select-String -LiteralPath $log -Pattern ('^' + [regex]::Escape($marker) + '$') -CaseSensitive -Quiet)) {
            throw "Missing '$marker' in $log"
        }
    }
}

function Assert-CbUnity6Bundle([string]$Path) {
    Assert-CbPlainPath $Path -IgnorePins
    $stream = [IO.File]::OpenRead($Path)
    try {
        $header = [byte[]]::new(64)
        if ($stream.Read($header,0,64) -ne 64 -or
            [Text.Encoding]::ASCII.GetString($header) -cnotmatch '(?s)^UnityFS\x00.{4}[^\x00]*\x006000\.5\.7f1\x00') {
            throw "Unexpected UnityFS version in $Path"
        }
        # UnityFS stores the total byte count as a big-endian Int64 after the revision.
        $bytes = [byte[]]::new(8)
        [Array]::Copy($header,$Matches[0].Length,$bytes,0,8)
        if ([BitConverter]::IsLittleEndian) { [Array]::Reverse($bytes) }
        if ([BitConverter]::ToInt64($bytes,0) -ne $stream.Length) { throw "UnityFS length mismatch in $Path" }
    } finally { $stream.Dispose() }
}
