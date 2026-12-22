#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9_]{1,47}$')][Alias('模块')][string]$Module,
 [ValidatePattern('^[A-Za-z][A-Za-z0-9]{1,29}$')][Alias('角色')][string]$Role)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dir="$root/ShaderModules/$Module"
if(Test-Path -LiteralPath $dir){throw '模块名已经存在，请换名或直接编辑已有模块'}
if($Role){
 $recipe="$root/Unity/Assets/Recipes/$Role"
 if(!(Test-Path -LiteralPath $recipe -PathType Container)){throw '请先建立角色工程'}
 if((Test-Path "$recipe/FoundationShader.json") -or (Test-Path "$recipe/Zenless30.json")){throw '请在独立副本内解除原有模块绑定'}
}
foreach($source in 'Unity/Assets/Toon.shader','Unity/Assets/Portrait.shader','Examples/WeatherStyle.cginc'){
 if(!(Test-Path -LiteralPath "$root/$source" -PathType Leaf)){throw "缺少模板 $source，请核对开发套件"}
}
[void](New-Item -Path $dir -ItemType Directory)
foreach($pass in 'Toon','Portrait'){Copy-Item -LiteralPath "$root/Unity/Assets/$pass.shader" -Destination $dir}
Copy-Item -LiteralPath "$root/Examples/WeatherStyle.cginc" -Destination $dir
Set-Content -LiteralPath "$dir/EnvironmentV1.enabled" -Value '1' -NoNewline -Encoding utf8NoBOM
if($Role){@{version=1;module=$Module}|ConvertTo-Json|Out-File -LiteralPath "$recipe/FoundationShader.json" -Encoding utf8NoBOM -NoClobber}
Write-Output "已生成模块 $dir，请编辑两份着色器后在开发面板编译检查。"
