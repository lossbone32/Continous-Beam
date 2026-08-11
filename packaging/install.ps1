<#
    Registers the plug-in the way BricsCAD demand-loading actually works on tested
    V26 installs: the HKLM ObjectDRX Applications key, the same one a known-working
    third-party BricsCAD plug-in on the dev machine uses. A bundle under
    %APPDATA%\Bricsys\ApplicationPlugins was tried first and BricsCAD never scanned
    it across multiple restarts, so that approach was dropped.

    By default this expects to run from inside the extracted release zip, sitting
    next to the DLL/json payload (-SourceDir defaults to $PSScriptRoot). Pass
    -SourceDir to install straight from a build output folder during development,
    e.g. -SourceDir ..\ContinuousBeam.BricsCAD\bin\Debug\net8.0-windows

    Requires elevation (writes to HKLM and %ProgramData%).
    Run:  powershell -ExecutionPolicy Bypass -File install.ps1
    Undo: powershell -ExecutionPolicy Bypass -File install.ps1 -Uninstall
#>
param(
    [switch] $Uninstall,
    [string] $SourceDir = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'

$appName     = 'ContinuousBeam'
$registryKey = "HKLM:\SOFTWARE\Bricsys\ObjectDRX\V26x64\Applications\$appName"
$installDir  = Join-Path $env:ProgramData 'ContinuousBeam'

$identity  = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'This script must be run from an elevated (Run as administrator) PowerShell.'
}

if ($Uninstall) {
    if (Test-Path $registryKey) { Remove-Item $registryKey -Recurse -Force }
    if (Test-Path $installDir)  { Remove-Item $installDir -Recurse -Force }
    Write-Output "Unregistered $appName. Restart BricsCAD."
    return
}

$payload = @(
    'ContinuousBeam.BricsCAD.dll'
    'ContinuousBeam.BricsCAD.deps.json'
    'ContinuousBeam.BricsCAD.runtimeconfig.json'
    'ContinuousBeam.Core.dll'
    'Beam-Support-Loads.dxf'
)

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
foreach ($file in $payload) {
    $source = Join-Path $SourceDir $file
    if (-not (Test-Path $source)) { throw "Missing payload file: $source" }
    Copy-Item $source $installDir -Force
}

$loader = Join-Path $installDir 'ContinuousBeam.BricsCAD.dll'
New-Item -Path $registryKey -Force | Out-Null
New-ItemProperty -Path $registryKey -Name 'Loader'      -Value $loader -PropertyType String -Force | Out-Null
New-ItemProperty -Path $registryKey -Name 'Managed'     -Value 1       -PropertyType DWord  -Force | Out-Null
New-ItemProperty -Path $registryKey -Name 'LoadCtrls'   -Value 2       -PropertyType DWord  -Force | Out-Null
New-ItemProperty -Path $registryKey -Name 'Description' -Value 'Continuous Beam Calculator (beta)' -PropertyType String -Force | Out-Null

Write-Output "Registered $appName -> $loader"
Write-Output 'Restart BricsCAD, then run CBEAMABOUT.'
