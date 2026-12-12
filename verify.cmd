@echo off
setlocal
cd /d "%~dp0"
if not exist "out\Tests.exe" call build.cmd
if not exist "out\Tests.exe" exit /b 1
out\Tests.exe --verify
if errorlevel 1 pause
