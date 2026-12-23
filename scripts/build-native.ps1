# SPDX-License-Identifier: GPL-3.0-or-later
# From an x64 Visual Studio developer shell with Ninja on PATH.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'out/cpu'
cmake -S $root -B $build -G Ninja -DCMAKE_C_COMPILER=cl -DCMAKE_BUILD_TYPE=Release
if ($LASTEXITCODE) { throw 'CMake configuration failed' }
cmake --build $build
if ($LASTEXITCODE) { throw 'Native build failed' }
ctest --test-dir $build --output-on-failure
if ($LASTEXITCODE) { throw 'Native tests failed' }

$client = Join-Path $root 'out/ViGEmClient.dll'
if (Test-Path -LiteralPath $client) {
    $expected = '00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875'
    if ((Get-FileHash -LiteralPath $client).Hash -ne $expected) { throw 'Unexpected ViGEmClient.dll' }
    Copy-Item -LiteralPath $client -Destination $build
} else {
    Write-Warning 'HID monitor only. Run python scripts/restore-client.py and rebuild for ViGEm output.'
}
