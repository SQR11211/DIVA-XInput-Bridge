# Copyright (c) 2026 SQR11211.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

$ErrorActionPreference = 'Stop'
$vsroot = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio'
$vswhere = Join-Path $vsroot 'Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vcvars = if ($vs) {
    Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
} else {
    Get-ChildItem "$vsroot\*\BuildTools\VC\Auxiliary\Build\vcvars64.bat" | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$vcvars) { throw 'MSVC x64 tools not found' }
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    & cmd.exe /d /c "call `"$vcvars`" && pwsh.exe -NoProfile -File scripts\build-native.ps1"
    if ($LASTEXITCODE) { throw 'Native build or regression tests failed' }
} finally { Pop-Location }
