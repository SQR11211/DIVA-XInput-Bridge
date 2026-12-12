param([string]$Source = "$PSScriptRoot\..\src", [int]$Seconds = 6, [string]$Label = 'current', [int]$Cycles = 0)
$ErrorActionPreference = 'Stop'
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$folder = "$PSScriptRoot\..\out\profile-$Label"
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = "$folder\Profile.exe"
& $csc /nologo /optimize+ /langversion:7.3 /codepage:65001 /platform:x64 /main:UiProfile "/out:$exe" "$Source\*.cs" "$PSScriptRoot\UiProfile.cs"
if ($LASTEXITCODE) { throw 'Profiler compilation failed' }
& $exe $Seconds $Cycles | Tee-Object -FilePath "$folder\results.txt"
if ($LASTEXITCODE) { throw 'UI profile failed' }
