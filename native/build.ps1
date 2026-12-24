# build.ps1 - build native\dsh-screenkit.exe with the in-box .NET Framework 4.8 C# 5 compiler.
# No SDK, NuGet packages or network access required.
#
# Usage (from anywhere):
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1
#
param(
    [switch]$Clean,
    [string]$OutputDirectory,
    [switch]$TestScreenshots,
    [switch]$TestRecording,
    [switch]$TestHotkeys,
    [switch]$TestTranslation,
    [switch]$TestSelection,
    [switch]$TestWpsWriter,
    [switch]$TestWpsSpreadsheets,
    [switch]$TestWpsPresentation,
    [switch]$TestWpsGestures,
    [switch]$TestWpsCopyPaste
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
$wpsSuites = @($TestWpsWriter, $TestWpsSpreadsheets, $TestWpsPresentation, $TestWpsGestures, $TestWpsCopyPaste)
$suites = @(@($TestScreenshots, $TestRecording, $TestHotkeys, $TestSelection, $TestTranslation) + $wpsSuites | Where-Object { $_.IsPresent })
$wps = $TestWpsWriter -or $TestWpsSpreadsheets -or $TestWpsPresentation -or $TestWpsGestures -or $TestWpsCopyPaste
if ($suites.Count -gt 1) { throw "Run one test suite at a time." }
if (-not $OutputDirectory) {
    $OutputDirectory = if ($suites.Count) { Join-Path $env:TEMP "dsh-screenkit-tests" } else { $root }
}
$outDir = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$exe = if ($TestScreenshots) { Join-Path $outDir "ScreenshotTests.exe" } elseif ($TestRecording) { Join-Path $outDir "RecordingTests.exe" } elseif ($TestHotkeys) { Join-Path $outDir "HotkeyTests.exe" } elseif ($TestSelection) { Join-Path $outDir "SelectionTests.exe" } elseif ($TestTranslation) { Join-Path $outDir "TranslationTests.exe" } elseif ($wps) { Join-Path $outDir "WpsWriterTests.exe" } else { Join-Path $outDir "dsh-screenkit.exe" }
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
    (Join-Path $fx "Microsoft.CSharp.dll"),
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

$sources = @(Get-ChildItem -LiteralPath $srcDir -Filter *.cs -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "no C# sources found in $srcDir" }

$cscArgs = @(
    "/nologo",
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
if ($TestScreenshots) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.ScreenshotTests")
    $sources += Join-Path $root "..\test\ScreenshotTests.cs"
    $sources += Join-Path $root "..\test\ScreenshotModuleTests.cs"
    $sources += Join-Path $root "..\test\PinHistoryTests.cs"
    $sources += Join-Path $root "..\test\SelectionSafetyTests.cs"
} elseif ($TestTranslation) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.TranslationTests")
    $sources += Join-Path $root "..\test\TranslationTests.cs"
} elseif ($TestSelection) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.SelectionTests")
    $sources += Join-Path $root "..\test\SelectionTests.cs"
    $sources += Join-Path $root "..\test\SelectionWindowTests.cs"
    $sources += Join-Path $root "..\test\SelectionSafetyTests.cs"
    $sources += Join-Path $root "..\test\ClipboardTests.cs"
    $sources += Join-Path $root "..\test\ClipboardIntegrationTests.cs"
    $sources += Join-Path $root "..\test\SelectionBaseline.cs"
} elseif ($TestHotkeys) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.HotkeyTests")
    $sources += Join-Path $root "..\test\HotkeyTests.cs"
    $sources += Join-Path $root "..\test\SettingsTests.cs"
} elseif ($wps) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.WpsWriterTests")
    $sources += Join-Path $root "..\test\WpsWriterTests.cs"
    $sources += Join-Path $root "..\test\WpsGestureTests.cs"
} elseif ($TestRecording) {
    $cscArgs += @("/target:exe", "/main:DshScreenKit.RecordingTests")
    $sources += Join-Path $root "..\test\RecordingTests.cs"
    $sources += Join-Path $root "..\test\RecordingUiTests.cs"
    $sources += Join-Path $root "..\test\RecordingDesktopTests.cs"
} else {
    $cscArgs += "/target:winexe"
    if (Test-Path $icon) { $cscArgs += "/win32icon:$icon" }
}
# Embed the UI dictionaries so the helper can still be run on its own.
$languageDir = Join-Path $root "..\i18n"
$catalog = Join-Path $root "target-languages.json"
$cscArgs += "/resource:$catalog,target-languages.json"
$cscArgs += "/resource:$(Join-Path $root 'assets\recording.json'),recording.json"
foreach ($dictionary in Get-ChildItem -LiteralPath $languageDir -Filter '*.json') {
    $cscArgs += "/resource:$($dictionary.FullName),i18n.$($dictionary.Name)"
}
$cscArgs += $sources

Write-Host "Compiling $($sources.Count) source files with $csc ..."
# Avoid repeating the full checkout path for every source and dictionary.
# Keep the executable and paths outside this checkout absolute.
$checkout = Split-Path -Parent $root
$shortArgs = @($cscArgs | ForEach-Object {
    if ($_.StartsWith('/out:')) { $_ } else { $_.Replace($checkout + '\', '.\') }
})
Push-Location -LiteralPath $checkout
try {
    & $csc @shortArgs
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
} finally { Pop-Location }

Copy-Item -LiteralPath $config -Destination ($exe + ".config") -Force
$fi = Get-Item -LiteralPath $exe
Write-Host ("Built {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)
if ($suites.Count) {
    if ($TestWpsCopyPaste) { & $exe --overwrite-test-clipboard }
    elseif ($TestWpsSpreadsheets) { & $exe --spreadsheets }
    elseif ($TestWpsPresentation) { & $exe --presentation }
    elseif ($TestWpsGestures) { & $exe --show-test-documents }
    else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw "Native tests failed with exit code $LASTEXITCODE" }
}
Write-Host ("OK: {0}" -f $exe)
