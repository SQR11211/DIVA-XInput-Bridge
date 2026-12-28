# Copyright (c) 2026 SQR11211.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

param([string]$Client = "$PSScriptRoot\..\out\ViGEmClient.dll")
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
function Get-BridgeHash([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).Path)
        return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
    } finally { $sha.Dispose() }
}
if ((Get-BridgeHash $Client) -ne '00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875') {
    throw 'Use the reviewed ViGEmClient x64 1.21.233.0 binary'
}
& "$PSScriptRoot\build.ps1"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$version = (Get-Item out\cpu\XInputBridge.exe).VersionInfo.ProductVersion
if ($version -ne '2.0.0') { throw 'Unexpected executable version' }
$archive = "DIVA-XInput-Bridge-v$version-win-x64.zip"
$dest = Join-Path "$PSScriptRoot\..\out" $archive
$source = @('out\cpu\XInputBridge.exe', $Client, 'README.md','LICENSE','THIRD_PARTY_NOTICES.txt','CHANGELOG.md')
$stream = [IO.File]::Open($dest,[IO.FileMode]::Create)
try {
    $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($path in $source) {
            $leaf = Split-Path -Leaf $path
            if ($path -eq $Client) { $leaf = 'ViGEmClient.dll' }
            $e = $zip.CreateEntry($leaf, [IO.Compression.CompressionLevel]::Optimal)
            $e.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $data = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $path).Path)
            if ($leaf -notmatch '\.(dll|exe)$') {
                $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path)
                $data = [Text.Encoding]::UTF8.GetBytes($text.Replace("`r`n","`n"))
            }
            $output = $e.Open()
            try { $output.Write($data,0,$data.Length) } finally { $output.Dispose() }
        }
    } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
$hash = Get-BridgeHash $dest
"$hash  $archive" | Set-Content -Encoding ASCII "$dest.sha256"
Write-Output "$dest  $hash"
