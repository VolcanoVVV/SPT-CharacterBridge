# Works in the standalone SDK and in UEAnim Builder.zip (Windows PowerShell 5.1).
function Get-CbNoticeFiles {
    $dir = Join-Path (Split-Path $PSScriptRoot -Parent) 'CharacterBridge-Licenses'
    $index = Join-Path $dir 'SHA256SUMS.txt'
    $pin = '112ED77109B856C71471A966F7EFE46FC4F0396D83E7FFA59AE46EC34EEC1155'
    if ((Get-FileHash -LiteralPath $index -Algorithm SHA256 -ErrorAction Stop).Hash -ne $pin) {
        throw "许可清单无效 $index"
    }
    $files = [ordered]@{'SHA256SUMS.txt'=$index}
    foreach ($row in [IO.File]::ReadAllLines($index)) {
        $name = $row.Substring(66)
        $path = Join-Path $dir $name
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -ne $row.Substring(0,64)) {
            throw "许可文件校验失败 $path"
        }
        $files[$name]=$path
    }
    return $files
}

function Copy-CbNotices([string]$Destination) {
    $files = Get-CbNoticeFiles
    foreach ($name in $files.Keys) {
        $path = Join-Path $Destination "CharacterBridge-Licenses/$name"
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::Copy($files[$name], $path, $true)
    }
}

function Assert-CbNoticeArchive([string]$Path) {
    $files = Get-CbNoticeFiles
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $seen = @{}
        foreach ($entry in $archive.Entries) {
            $key=$entry.FullName.Replace('\','/')
            if ($key -notlike 'CharacterBridge-Licenses/*' -or !$entry.Name) {continue}
            $name=$key.Substring('CharacterBridge-Licenses/'.Length)
            if ($key -cne "CharacterBridge-Licenses/$name" -or $files.Keys -cnotcontains $name -or $seen.ContainsKey($name)) {throw "声明条目无效 $key"}
            $stream=$entry.Open()
            try {$actual=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash} finally {$stream.Dispose()}
            if ($actual -ne (Get-FileHash -LiteralPath $files[$name] -Algorithm SHA256).Hash) {throw "声明校验失败 $key"}
            $seen[$name]=$true
        }
        if ($seen.Count -ne $files.Count) {throw "缺少许可文件 $Path"}
    } finally {$archive.Dispose()}
}

function Add-CbNoticesToZip([string]$Path) {
    $files = Get-CbNoticeFiles
    $zip = [IO.Compression.ZipFile]::Open($Path, 'Update')
    try {
        foreach ($name in $files.Keys) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$files[$name],"CharacterBridge-Licenses/$name")
        }
    } finally {$zip.Dispose()}
    Assert-CbNoticeArchive $Path
}
