# build.ps1 - build native\GlobalSelection.exe with the in-box .NET Framework 4.8 C# 5 compiler.
# No SDK, NuGet packages or network access required.
#
# Usage (from anywhere):
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1
#
param(
    [switch]$Clean
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
$exe = Join-Path $root "GlobalSelection.exe"
$manifest = Join-Path $root "app.manifest"
$icon = Join-Path $root "assets\app.ico"
$config = Join-Path $root "app.config"

if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc (need .NET Framework 4.x)" }
if (-not (Test-Path $manifest)) { throw "missing $manifest" }
if ($Clean -and (Test-Path $exe)) { Remove-Item $exe -Force }

$refs = @(
    (Join-Path $fx "mscorlib.dll"),
    (Join-Path $fx "System.dll"),
    (Join-Path $fx "System.Core.dll"),
    (Join-Path $fx "System.Drawing.dll"),
    (Join-Path $fx "System.Windows.Forms.dll"),
    (Join-Path $fx "System.Web.Extensions.dll"),
    (Join-Path $fx "System.Xaml.dll"),
    (Join-Path $fx "WPF\UIAutomationClient.dll"),
    (Join-Path $fx "WPF\UIAutomationTypes.dll"),
    (Join-Path $fx "WPF\WindowsBase.dll"),
    (Join-Path $fx "WPF\PresentationCore.dll"),
    (Join-Path $fx "WPF\PresentationFramework.dll")
)
foreach ($r in $refs) { if (-not (Test-Path $r)) { throw "missing reference assembly: $r" } }

$sources = @(Get-ChildItem -LiteralPath $srcDir -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "no C# sources found in $srcDir" }

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/langversion:5",
    "/codepage:65001",
    "/utf8output",
    "/warn:4",
    "/nowarn:0162,0168,0219,0414,0649",
    "/out:$exe",
    "/win32manifest:$manifest",
    ("/r:" + ($refs -join ";"))
)
if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += $sources

Write-Host "Compiling $($sources.Count) source files with $csc ..."
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

Copy-Item -LiteralPath $config -Destination ($exe + ".config") -Force
$fi = Get-Item -LiteralPath $exe
Write-Host ("Built {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)
Write-Host ("OK: {0}" -f $exe)
