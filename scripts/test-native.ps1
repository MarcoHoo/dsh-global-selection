# Use private test directories and synthetic fixtures. Desktop, clipboard
# overwrite and WPS integration tests have separate, explicit entry points.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$temp = Join-Path $parent ('screenkit-ci-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null
$env:LOCALAPPDATA = Join-Path $temp 'local'
$env:DSH_TEST_VIDEO_DIR = Join-Path $temp 'media'
$env:DSH_TEST_RECORDING_UI = ''
$env:DSH_TEST_PATTERN_WINDOW = ''
$env:DSH_TEST_RECORDING_STRESS = ''
$env:DSH_LIST_AUDIO_DEVICES = ''
$env:DSH_AUDIO_CONNECTION_TEST = ''
$env:DSH_TEN_MINUTE_MIX = ''
$env:DSH_TEST_PIN_UI = ''
$env:DSH_TEST_TOOLBAR_UI = ''
[IO.Directory]::CreateDirectory($env:LOCALAPPDATA) | Out-Null
try {
    foreach ($suite in @('Hotkeys', 'Selection', 'Translation', 'Screenshots', 'Recording')) {
        Write-Host "Testing $suite"
        $argsForSuite = @{ OutputDirectory = $temp }
        $argsForSuite["Test$suite"] = $true
        & (Join-Path $root 'native\build.ps1') @argsForSuite
        if ($LASTEXITCODE) { throw "Native tests failed in $suite" }
    }
} finally {
    $resolved = (Resolve-Path -LiteralPath $temp).ProviderPath
    if ($resolved -eq $temp -and [IO.Path]::GetDirectoryName($resolved) -eq $parent.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^screenkit-ci-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
