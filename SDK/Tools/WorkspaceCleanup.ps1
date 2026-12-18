#requires -Version 7.0
# Dot-source only. All removal paths are derived locally, never read from a receipt.
function Assert-CbPlainPath([string]$Path,[switch]$IgnorePins) {
    $item = Get-Item -Force -LiteralPath $Path -ErrorAction Stop
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "链接或联接点 $Path" }
    $dir = if ($item.PSIsContainer) { $item } else { $item.Directory }
    while ($null -ne $dir) {
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "链接或联接点 $dir" }
        foreach ($pin in '.cb-keep','.keep') {
            if (!$IgnorePins -and (Test-Path -LiteralPath (Join-Path $dir.FullName $pin) -ErrorAction Stop)) { throw "已保护 $dir" }
        }
        $dir = $dir.Parent
    }
}

function Assert-CbIdle([string]$Project) {
    if ($env:CB_KEEP_WORKSPACE -eq '1') { throw 'CB_KEEP_WORKSPACE=1' }
    Assert-CbPlainPath $Project
    if (Test-Path -LiteralPath "$Project/Unity") {
        Assert-CbPlainPath "$Project/Unity"
        if (Test-Path -LiteralPath "$Project/Unity/Temp/UnityLockfile") { throw '存在 UnityLockfile' }
    }
    # Conservative even for editors that were launched without -projectPath.
    if ([Diagnostics.Process]::GetProcessesByName('Unity').Length) { throw 'Unity 正在运行' }
}

function Get-CbSnapshot([string]$Base, [switch]$Shader) {
    Assert-CbPlainPath $Base
    $baseDir = [IO.DirectoryInfo]::new($Base)
    $dirs = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $dirs.Push($baseDir)
    $files = [Collections.Generic.SortedDictionary[string,object]]::new([StringComparer]::Ordinal)
    $bytes = 0L
    $latest = $baseDir.LastWriteTimeUtc
    while ($dirs.Count) {
        $folder = $dirs.Pop()
        if ($folder.LastWriteTimeUtc -gt $latest) { $latest = $folder.LastWriteTimeUtc }
        foreach ($entry in $folder.EnumerateFileSystemInfos()) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "发现链接 $entry" }
            if ($entry.Name -in '.git','.keep','.cb-keep','profiles','Assets','Sources','Backup','Backups','UnityLockfile' -or
                $entry.Name -match '\.(lock|blend\d*|pmx|pmd|fbx|vmd|psd|unitypackage|unity|prefab|meta|vrm|glb|gltf|7z|zip|rar)$') { throw "受保护内容 $entry" }
            $rel = [IO.Path]::GetRelativePath($baseDir.FullName,$entry.FullName).Replace('\','/')
            if ($rel.StartsWith('../') -or [IO.Path]::IsPathRooted($rel)) { throw '路径越界' }
            if ($entry -is [IO.DirectoryInfo]) {
                if (!$Shader -and $rel -notmatch '^(SPT_Data(/.*)?|user(/(mods|logs|cache|credentials|certs)(/.*)?)?)$') { throw "未知服务器目录 $rel" }
                $dirs.Push($entry)
                continue
            }
            if ($entry.LastWriteTimeUtc -gt $latest) { $latest = $entry.LastWriteTimeUtc }
            if ($Shader) {
                if ($rel -eq 'EditorEncounteredVariants') { continue }
                if ($entry.Name -cnotmatch '^[a-f0-9]{32}\.bin$') { throw "未知缓存文件 $rel" }
            } else {
                # Never collect server-generated state or logs.
                if ($rel -match '^user/(logs|cache|credentials|certs)/') { continue }
                if ($rel -notmatch '^(SPT_Data/|user/mods/|[^/]+\.(dll|json|exe|pdb)$)') { throw "未知服务器文件 $rel" }
            }
            if ($entry.IsReadOnly) { throw "只读 $rel" }
            $files.Add($rel,$entry)
            $bytes += $entry.Length
        }
    }
    # Hash the actual content. A late file, changed config or locked file vetoes the entire operation.
    $hash = [Security.Cryptography.SHA256]::Create()
    $lines = [Text.StringBuilder]::new()
    try {
        foreach ($pair in $files.GetEnumerator()) {
            $f = $pair.Value
            $stream = [IO.File]::Open($f.FullName,'Open','Read','None')
            try { $sum = [BitConverter]::ToString($hash.ComputeHash($stream)) }
            finally { $stream.Dispose() }
            [void]$lines.AppendLine("$sum $($f.LastWriteTimeUtc.Ticks) $($pair.Key)")
        }
        $signature = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines.ToString()))).Replace('-','')
    } finally { $hash.Dispose() }
    [pscustomobject]@{Files=$files; Bytes=$bytes; Latest=$latest; Digest=$signature}
}

function Get-CbRegistrationStamp([string]$Project,[string]$Id) {
    if ($Id -cnotmatch '^[0-9a-f]{32}$') { throw '无效的测试编号' }
    Assert-CbIdle $Project
    $base = Join-Path $Project "LocalTest/$Id/SPT_Runtime"
    $snap = Get-CbSnapshot $base
    foreach ($key in 'SPT.Server.exe','SPT_Data/configs/http.json') {
        if (!$snap.Files.ContainsKey($key)) { throw "缺少 $key" }
    }
    if (!($snap.Files.Keys -match '^user/mods/Volcano-[a-z0-9]+/')) { throw '缺少测试角色模块' }
    $snap
}

function Invoke-CbCleanup {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$Project,
          [Parameter(Mandatory,ParameterSetName='Registration')][string]$Id,
          [Parameter(Mandatory,ParameterSetName='Cache')][switch]$Shader,
          [switch]$Apply)
    $ErrorActionPreference = 'Stop'
    $Project = [IO.Path]::GetFullPath($Project)
    $removed = 0L
    $size = 0L
    $state = '保留'
    $reason = ''
    $target = $Project
    try {
        Assert-CbIdle $Project
        if ($Shader) {
            $unity = Join-Path $Project Unity
            foreach ($key in 'Assets','ProjectSettings/ProjectVersion.txt','Library/ArtifactDB','Library/ShaderCache') {
                Assert-CbPlainPath (Join-Path $unity $key)
            }
            $target = Join-Path $unity 'Library/ShaderCache'
            $cutoff = [DateTime]::UtcNow.AddDays(-30)
            foreach ($key in 'Library','Library/ArtifactDB','Assets','ProjectSettings/ProjectVersion.txt') {
                if ((Get-Item -LiteralPath (Join-Path $unity $key)).LastWriteTimeUtc -ge $cutoff) { throw '工程在 30 天内有活动' }
            }
            $snap = Get-CbSnapshot $target -Shader
            if ($snap.Latest -ge $cutoff) { throw '缓存未满 30 天' }
        } else {
            if ($Id -cnotmatch '^[a-f0-9]{32}$') { throw '无效的测试编号' }
            $run = Join-Path $Project "LocalTest/$Id"
            $target = Join-Path $run SPT_Runtime
            $receipt = Join-Path $run '.cb-verified'
            Assert-CbPlainPath $receipt
            $proof = [IO.File]::ReadAllText($receipt)
            if ($proof -cnotmatch "^CB1 $Id [A-F0-9]{64}$") { throw '缺少有效的验证记录' }
            $snap = Get-CbRegistrationStamp $Project $Id
            if ($proof -cne "CB1 $Id $($snap.Digest)") { throw '测试副本已变更' }
        }
        $size = $snap.Bytes
        if (!$size) { throw '无可清理文件' }
        $state = '预览'
        if ($Apply -and $PSCmdlet.ShouldProcess($target,"删除已核实的 $($snap.Files.Count) 个生成文件")) {
            # Repeat checks after any confirmation prompt, then remove individual files only.
            $check = Get-CbSnapshot $target -Shader:$Shader
            if ($check.Digest -cne $snap.Digest -or ($Shader -and $check.Latest -ge $cutoff)) { throw '检查期间发生变化' }
            if (!$Shader -and ([IO.File]::ReadAllText($receipt) -cne $proof -or (Test-Path -LiteralPath "$receipt.done"))) { throw '验证记录变更' }
            Assert-CbIdle $Project
            $lastDir = ''
            $clock = [Diagnostics.Stopwatch]::StartNew()
            foreach ($file in $check.Files.Values) {
                if ($clock.ElapsedMilliseconds -ge 200) {
                    Assert-CbIdle $Project
                    if (!$Shader -and (Test-Path -LiteralPath "$target/user/profiles")) { throw '执行期间出现档案目录' }
                    $clock.Restart()
                }
                if ($file.DirectoryName -cne $lastDir) {
                    Assert-CbPlainPath $file.DirectoryName
                    $lastDir = $file.DirectoryName
                }
                $now = [IO.FileInfo]::new($file.FullName)
                if (!$now.Exists -or ($now.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    $file.Length -ne $now.Length -or $file.LastWriteTimeUtc -ne $now.LastWriteTimeUtc) { throw "文件变化 $file" }
                [IO.File]::Delete($file.FullName)
                $removed += $file.Length
            }
            $state = '已清理'
            if (!$Shader) {
                # Leave the proof with the registration logs, outside the recovered copy.
                [IO.File]::Move($receipt,"$receipt.done")
            }
        }
    } catch {
        $state = if ($removed) { '部分清理' } else { '保留' }
        $reason = $_.Exception.Message
    }
    [pscustomobject]@{State=$state; Bytes=$size; Removed=$removed; Target=$target; Reason=$reason}
}
