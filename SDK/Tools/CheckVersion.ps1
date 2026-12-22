$sdk=Split-Path -Parent $PSScriptRoot
$v=(Get-Content -LiteralPath "$sdk/VERSION" -Raw).Trim()
if($v -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?$' -or
 !(Select-String -Quiet -SimpleMatch ('const string Version="'+$v+'"') "$sdk/Unity/Assets/Runtime/BridgeRelease.cs") -or
 !(Select-String -Quiet -SimpleMatch $v "$sdk/README.md") -or
 !(Select-String -Quiet -SimpleMatch 'BridgeRelease.Version' "$sdk/Client/IL2CPP/BridgePlugin.cs")){
 throw '开发套件与客户端版本不一致，请检查 VERSION、BridgeRelease.cs、README 和插件声明。'
}
