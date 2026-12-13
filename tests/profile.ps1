# Copyright (c) 2026 DIVA XInput Bridge copyright holder.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

param([string]$Source = "$PSScriptRoot\..\src", [int]$Seconds = 6, [string]$Label = 'current', [int]$Cycles = 0)
$ErrorActionPreference = 'Stop'
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$folder = "$PSScriptRoot\..\out\profile-$Label"
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = "$folder\Profile.exe"
& $csc /nologo /optimize+ /langversion:7.3 /codepage:65001 /platform:x64 /main:UiProfile "/out:$exe" "$Source\*.cs" "$PSScriptRoot\UiProfile.cs"
if ($LASTEXITCODE) { throw 'Profiler compilation failed' }
# -1 uses synthetic input. -2 opts into real USB and virtual XInput output.
if ($Cycles -eq -2) {
    $client = "$PSScriptRoot\..\out\ViGEmClient.dll"
    $sha=[Security.Cryptography.SHA256]::Create()
    try { $digest=[BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($client))).Replace('-', '') }
    finally { $sha.Dispose() }
    if ($digest -ne '00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875') { throw 'Unexpected client' }
    Copy-Item -LiteralPath $client -Destination $folder
}
& $exe $Seconds $Cycles | Tee-Object -FilePath "$folder\results.txt"
if ($LASTEXITCODE) { throw 'UI profile failed' }
