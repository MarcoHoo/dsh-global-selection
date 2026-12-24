# Build and verify a complete offline plugin. This command never contacts GitHub.
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$NativeDirectory,
    [string]$VerifyArchive
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }
if (!$NativeDirectory) { $NativeDirectory = Join-Path $root 'native' }
$native = (Resolve-Path -LiteralPath $NativeDirectory).ProviderPath
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$temp = Join-Path $parent ('screenkit-release-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null

function Get-StreamDigest([IO.Stream]$stream) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose(); $stream.Dispose() }
}

function Get-ReleaseDigest([string]$File) {
    return Get-StreamDigest ([IO.File]::OpenRead($File))
}

function Confirm-ReleaseArchive([string]$File, $Expected, [string]$Folder) {
    $archive = [IO.Compression.ZipFile]::OpenRead($File)
    $seen = @{}
    try {
        foreach ($entry in $archive.Entries) {
            $key = $entry.FullName
            if (!$Expected.ContainsKey($key) -or $key -cne $Expected[$key].Key -or $seen.ContainsKey($key)) {
                throw "Unexpected or duplicate archive entry $key"
            }
            $item = $Expected[$key]
            if ($entry.Length -ne $item.Length -or (Get-StreamDigest ($entry.Open())) -cne $item.Digest) {
                throw "Archive content mismatch $key"
            }
            $seen[$key] = $true
            # Extract only after matching a safe, case-sensitive source path and digest.
            $dest = Join-Path $Folder $key
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest)
        }
        if ($seen.Count -ne $Expected.Count) { throw 'Incomplete release archive' }
    } finally { $archive.Dispose() }
}

try {
    $json = Join-Path $temp 'plan.json'
    & node (Join-Path $PSScriptRoot 'build-client.mjs') --check
    if ($LASTEXITCODE) { throw 'Generated files are stale' }
    & node (Join-Path $PSScriptRoot 'validate-release.mjs') --plan $json
    if ($LASTEXITCODE) { throw 'Release source validation failed' }
    $plan = [IO.File]::ReadAllText($json) | ConvertFrom-Json
    $binary = Join-Path $native ($plan.name + '.exe')
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary)
    if ($version.FileVersion -cne $plan.assembly -or $version.ProductVersion -cne $plan.version) {
        throw "Unexpected helper version $($version.ProductVersion). Rebuild the native helper."
    }
    if ((Get-ReleaseDigest ($binary + '.config')) -ne
        (Get-ReleaseDigest (Join-Path $root 'native/app.config'))) { throw 'Stale native runtime configuration' }

    $expected = @{}
    foreach ($entry in $plan.items) {
        $key = $plan.name + '/' + $entry.name
        $compiled = $entry.name -eq ('native/' + $plan.name + '.exe') -or $entry.name -eq ('native/' + $plan.name + '.exe.config')
        $path = if ($compiled) { Join-Path $native ([IO.Path]::GetFileName($entry.name)) } else { Join-Path $root $entry.name }
        $item = Get-Item -LiteralPath $path
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $key" }
        $digest = if ($compiled) { Get-ReleaseDigest $path } else { $entry.sha256 }
        $expected[$key] = @{ Key = $key; Path = $path; Length = $item.Length; Digest = $digest }
    }
    if ($VerifyArchive) {
        $zip = (Resolve-Path -LiteralPath $VerifyArchive).ProviderPath
    } else {
        $zip = Join-Path $temp $plan.zip
        $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($source in $plan.items) {
                $key = $plan.name + '/' + $source.name
                $entry = $archive.CreateEntry($key, [IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $inputFile = [IO.File]::OpenRead($expected[$key].Path)
                try {
                    $outputFile = $entry.Open()
                    try { $inputFile.CopyTo($outputFile) }
                    finally { $outputFile.Dispose() }
                } finally { $inputFile.Dispose() }
            }
        } finally { $archive.Dispose() }
    }
    Confirm-ReleaseArchive $zip $expected $temp
    $sum = Get-ReleaseDigest $zip
    $record = "$sum  $([IO.Path]::GetFileName($zip))"
    if ($VerifyArchive -and [IO.File]::ReadAllText($zip + '.sha256').Trim() -cne $record) { throw 'Invalid ZIP checksum' }
    $unpacked = Join-Path $temp $plan.name
    & node (Join-Path $unpacked 'scripts/test-installation.mjs')
    if ($LASTEXITCODE) { throw 'Offline smoke test failed' }
    if (!$VerifyArchive) {
        [IO.Directory]::CreateDirectory($OutputDirectory) | Out-Null
        $destination = Join-Path $OutputDirectory $plan.zip
        Copy-Item -LiteralPath $zip -Destination $destination -Force
        if ((Get-ReleaseDigest $destination) -ne $sum) { throw 'Unable to verify copied release ZIP' }
        [IO.File]::WriteAllText($destination + '.sha256', $record + [Environment]::NewLine, [Text.Encoding]::ASCII)
    }
    Write-Host "Verified $($expected.Count) files. SHA-256 $record"
} finally {
    $resolved = (Resolve-Path -LiteralPath $temp).ProviderPath
    if ($resolved -eq $temp -and [IO.Path]::GetDirectoryName($resolved) -eq $parent.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^screenkit-release-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
