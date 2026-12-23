#requires -Version 7.0
[CmdletBinding()]
param(
    [string] $GameDir = $env:CB_GAME,
    [string] $Editor = $env:CB_UNITY,
    [string] $FikaDll,
    [switch] $SkipUnity,
    [switch] $WithDance,
    [string] $TravelDirectory,
    [switch] $WithRoles,
    [switch] $CoreOnly
)
& (Join-Path $PSScriptRoot 'SDK/Tools/BuildClient.ps1') @PSBoundParameters
