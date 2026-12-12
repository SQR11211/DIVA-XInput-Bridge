@echo off
rem Copyright (c) 2026 DIVA XInput Bridge copyright holder.
rem SPDX-License-Identifier: GPL-3.0-or-later
rem
rem This file is part of DIVA XInput Bridge.
rem You may redistribute and/or modify this program under the GNU General
rem Public License as published by the Free Software Foundation, either
rem version 3 of the License, or (at your option) any later version.
rem This program comes WITHOUT ANY WARRANTY. See LICENSE or
rem https://www.gnu.org/licenses/ for details.

setlocal
cd /d "%~dp0"
if not exist "out\Tests.exe" call build.cmd
if not exist "out\Tests.exe" exit /b 1
out\Tests.exe --verify
if errorlevel 1 pause
