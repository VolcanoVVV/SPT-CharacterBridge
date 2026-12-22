#requires -Version 7.0
[CmdletBinding()]
param([Alias('游戏目录')][string]$GameDir=$env:CB_GAME,
      [Alias('编辑器')][string]$Editor=$env:CB_UNITY,
      [Alias('工程')][string]$Project="$PSScriptRoot/../Unity",
      [Alias('预期角色数')][int]$Expected=0,
      [Alias('仅检查界面')][switch]$LabelsOnly)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
& "$PSScriptRoot/CheckVersion.ps1"
$count=0
foreach($file in Get-ChildItem -LiteralPath "$root/Unity/Assets/Editor" -Filter '*.cs' -File -Recurse){
 $body=Get-Content $file.FullName -Raw
 foreach($match in [regex]::Matches($body,'(?:MenuItem|(?:EditorGUILayout|GUILayout)\.(?:LabelField|Button|HelpBox|Toggle|TextField|Slider|Popup|EnumPopup)|EditorUtility\.DisplayDialog)\(\s*"([^"]+)"')){
  $label=$match.Groups[1].Value
  if($label -match '[a-zA-Z]{2}' -and $label -notmatch '[\u3400-\u9fff]'){throw "缺少中文界面文案 $($file.Name) $label"}
  $count++
 }
}
$editorRoot="$root/Unity/Assets/Editor"
$labels=Get-Content "$editorRoot/CBLabels.cs" -Raw
foreach($model in 'CharacterRecipe','CBStyleProfile'){
 $text=Get-Content "$editorRoot/$model.cs" -Raw
 foreach($field in [regex]::Matches($text,'public\s+[\w.]+(?:\[\])?\s+([^;{}()\n]+);')){
  foreach($part in $field.Groups[1].Value.Split(',')){
   $name=$part.Split('=')[0].Trim()
   if($name -match '^[A-Za-z]\w*$' -and $labels -cnotmatch "(?m)(^|@`")$name [^\n]*[\u3400-\u9fff]"){throw "缺少字段翻译 $model.$name"}
  }
 }
}
if($count -lt 30){throw "扫描不到足够的编辑器控件，请检查源码目录"}
foreach($tool in @('Kit','FirstLook','TestRegistration','Tools/TestRoleZip','Tools/TestCompatibility','Tools/NewShaderModule','Tools/New-ActionPack','Tools/TestExtensionAbi')){
 $command=Get-Command "$root/$tool.ps1"
 foreach($parameter in $command.Parameters.Values){
  if($parameter.Name -in @('Step','GameDir','Role','Module','Editor','Port','KeepTest','Pack','UseBuiltBundle','Pmx','Blender','FikaDll','Archive','Id','Expected','Assembly','Project','Method') -and
   !($parameter.Aliases -match '[\u3400-\u9fff]')){throw "缺少参数中文别名 $tool $($parameter.Name)"}
 }
}
Write-Output "中文界面检查通过，共 $count 处固定文案"
if($LabelsOnly){return}
& "$PSScriptRoot/TestCompatibility.ps1" -GameDir $GameDir -Editor $Editor -Project $Project -Expected $Expected
$proj=(Resolve-Path -LiteralPath $Project).Path
foreach($entry in 'CBIsolationTests.Run','CBRestTests.Run'){
 $log=Join-Path (Split-Path $proj -Parent) ($entry+'-'+[guid]::NewGuid().ToString('N')+'.log')
 $arg='-batchmode -quit -force-d3d11 -projectPath "{0}" -executeMethod {1} -logFile "{2}"' -f $proj,$entry,$log
 $proc=Start-Process $Editor -ArgumentList $arg -WindowStyle Hidden -PassThru -Wait
 $marks=if($entry -eq 'CBIsolationTests.Run'){@('ISOLATION MATRIX PASS','CB2 MATRIX PASS games=7 scene_pairs=14 stable=False')}else{@('REST STREAM PASS','CB2 MATRIX PASS games=7 scene_pairs=14 stable=True')}
 $lines=Get-Content -LiteralPath $log
 if($proc.ExitCode -or ($lines -match 'Shader error|error CS|Exception:') -or ($marks|Where-Object {$_ -notin $lines})){throw "着色器回归失败，请检查日志 $log"}
 Write-Output "着色器回归通过 $entry  日志 $log"
}
