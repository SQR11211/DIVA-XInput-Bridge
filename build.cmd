@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Cannot find .NET Framework 4.8 csc.exe
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:x64 /out:XInputBridge.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll XInputBridge.cs
if errorlevel 1 pause
