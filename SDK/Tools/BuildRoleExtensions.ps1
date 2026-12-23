#requires -Version 7.0
[CmdletBinding()]
param([string]$GameDir=$env:CB_GAME,[string[]]$Id,[string]$ClientResources)
$ErrorActionPreference='Stop'
$projects=Join-Path $PSScriptRoot '../../RolePacks'
$registered=Get-Content -LiteralPath "$PSScriptRoot/RoleExtensions.txt"
if(!$Id){$Id=$registered}
foreach($role in $Id){
    if($role -cnotmatch '\A[A-Za-z][A-Za-z0-9]{1,29}\z'){throw "Invalid role ID $role"}
    if($role -notin $registered){continue}
    if($role -cnotin $registered){throw "Role ID case mismatch $role"}
    $project="$projects/$role/Role.csproj"
    if(!(Test-Path -LiteralPath $project -PathType Leaf) -or !(Test-Path -LiteralPath "$projects/LICENSE.md" -PathType Leaf)){
        throw "Missing trusted RolePacks sources or license for $role"
    }
    if(!$GameDir){throw "Set CB_GAME or pass -GameDir to build the extension for $role"}
    $GameDir=(Resolve-Path -LiteralPath $GameDir).Path
    & dotnet build $project -c Release --nologo -v:q -warnaserror "-p:GameDir=$GameDir" "-p:ClientResources=$ClientResources" -p:NuGetAudit=false
    if($LASTEXITCODE){throw "Extension build failed for $role"}
    Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
    $name="LocalRole.$role"
    $dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath "$projects/$role/bin/Release/net10.0/$name.dll").Path)
    try {
        $refs=$dll.MainModule.AssemblyReferences.Name
        $plugins=@($dll.MainModule.Types | Where-Object { $_.BaseType.FullName -ceq 'BepInEx.Unity.IL2CPP.BasePlugin' })
        if ($plugins.Count -ne 1 -or 'BepInEx.Unity.IL2CPP' -notin $refs -or 'BepInEx' -in $refs) { throw "Invalid IL2CPP entry point for $role" }
        $attrs=@($plugins[0].CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' })
        $dependency=@($plugins[0].CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInDependency' -and $_.ConstructorArguments[0].Value -ceq 'com.volcano.characterbridge' })
        if ($dependency.Count -ne 1 -or $dependency[0].ConstructorArguments[1].Value -ne '0.9.0') { throw "Invalid Core requirement for $role" }
        if($dll.Name.Name -cne $name -or 'CharacterBridge' -notin $refs -or $refs -like 'CharacterBridge.Dance*' -or
           $attrs.Count -ne 1 -or $attrs[0].ConstructorArguments[0].Value -cne "local.characterbridge.$($role.ToLowerInvariant())"){
            throw "Invalid extension identity or dependencies for $role"
        }
    }finally{$dll.Dispose()}
    Write-Host "EXTENSION PASS $role"
}
