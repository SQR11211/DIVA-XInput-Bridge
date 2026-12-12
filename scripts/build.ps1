# Copyright (c) 2026 DIVA XInput Bridge copyright holder.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force out | Out-Null
$flags = @('/nologo','/noconfig','/nostdlib+','/langversion:7.3','/deterministic+','/optimize+','/platform:x64','/warnaserror+','/codepage:65001')
foreach ($lib in 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms') { $flags += "/r:$fx\$lib.dll" }
& $csc @flags /target:winexe /out:out\XInputBridge.exe /main:XInputBridge.Program src\*.cs
if ($LASTEXITCODE) { throw 'Application compilation failed' }
& $csc @flags /target:exe /out:out\Tests.exe /main:Tests src\*.cs tests\*.cs
if ($LASTEXITCODE) { throw 'Test compilation failed' }
& .\out\Tests.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
