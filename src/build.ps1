# Builds GameModeSwitch.exe using the built-in Windows .NET Framework C# compiler.
# This script only compiles the executable; it does NOT launch the app or change any system/network state.

$ErrorActionPreference = 'Stop'
$srcDir = $PSScriptRoot
$outDir = Split-Path -Parent $srcDir
$sources = @(Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "No C# sources in $srcDir" }
$icoPath = Join-Path $srcDir 'GameModeSwitch.ico'
$exePath = Join-Path $outDir 'GameModeSwitch.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $csc)) {
    $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    "/out:$exePath",
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',
    '/r:System.ServiceProcess.dll'
)
if (Test-Path -LiteralPath $icoPath) {
    $cscArgs += "/win32icon:$icoPath"
}
$cscArgs += $sources

& $csc @cscArgs

if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
Write-Host "Built: $exePath"
