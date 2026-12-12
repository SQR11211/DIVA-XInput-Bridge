$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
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
