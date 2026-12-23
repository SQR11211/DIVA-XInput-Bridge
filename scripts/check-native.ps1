# SPDX-License-Identifier: GPL-3.0-or-later
# Run in an x64 MSVC developer shell. Never opens a controller or a virtual gamepad.
param([string]$Reference)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $build = 'out/asan'
    New-Item -ItemType Directory -Force -Path $build | Out-Null
    $sources = (Get-ChildItem -LiteralPath native -Filter '*.c').FullName
    & cl.exe /nologo /std:c17 /utf-8 /DUNICODE /D_UNICODE /DWIN32_LEAN_AND_MEAN /D_WIN32_WINNT=0x0A00 /D_CRT_SECURE_NO_WARNINGS /W4 /WX /analyze:only /analyze:external- /external:anglebrackets /external:W0 /Foout\asan\ $sources
    if ($LASTEXITCODE) { throw 'Static analysis failed' }
    cmake -S . -B $build -G Ninja -DCMAKE_C_COMPILER=cl -DCMAKE_BUILD_TYPE=RelWithDebInfo -DBRIDGE_ASAN=ON
    if ($LASTEXITCODE) { throw 'ASan configure failed' }
    cmake --build $build
    if ($LASTEXITCODE) { throw 'ASan build failed' }
    ctest --test-dir $build --output-on-failure
    if ($LASTEXITCODE) { throw 'ASan regression failed' }
    if ($Reference) {
        & "$build/native_tests.exe" $Reference
        if ($LASTEXITCODE) { throw 'Reference mismatch' }
    }
} finally {
    Pop-Location
}
