#requires -Version 7
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. "$root/Tools/CBLicenses.ps1"
$work=Join-Path $root ('Logs/NoticeTests/'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
Copy-CbNotices $work
$path=Join-Path $work 'client.zip'
$zip=[IO.Compression.ZipFile]::Open($path,'Create')
try {[void]$zip.CreateEntry('BepInEx/plugins/CharacterBridge/test.dll')}finally{$zip.Dispose()}
function Assert-Rejected([scriptblock]$Action){
    try {& $Action} catch {return}
    throw 'Invalid archive accepted'
}
Assert-Rejected {Assert-CbNoticeArchive $path}
Add-CbNoticesToZip $path
Assert-CbNoticeArchive $path
$bad="$work/tampered.zip"
Copy-Item -LiteralPath $path -Destination $bad
$zip=[IO.Compression.ZipFile]::Open($bad,'Update')
try {
    $entry=$zip.GetEntry('CharacterBridge-Licenses/Original/Endfield-MIT.txt')
    $st=$entry.Open()
    try {$st.WriteByte(0)}finally{$st.Dispose()}
} finally {$zip.Dispose()}
Assert-Rejected {Assert-CbNoticeArchive $bad}
Write-Output "NOTICES POWERSHELL PASS $path"
