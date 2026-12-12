param([string]$Client = "$PSScriptRoot\..\XInputBridge\ViGEmClient.dll")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
function Get-BridgeHash([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).Path)
        return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
    } finally { $sha.Dispose() }
}
if ((Get-BridgeHash $Client) -ne '00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875') {
    throw 'Use the reviewed ViGEmClient x64 1.21.233.0 binary'
}
& "$PSScriptRoot\build.ps1"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$version = (Get-Item out\XInputBridge.exe).VersionInfo.ProductVersion
$archive = "DIVA-XInput-Bridge-v$version-win-x64.zip"
$dest = Join-Path "$PSScriptRoot\out" $archive
$source = @('out\XInputBridge.exe', $Client, 'README.md','LICENSE','THIRD_PARTY_NOTICES.txt','CHANGELOG.md')
$stream = [IO.File]::Open($dest,[IO.FileMode]::Create)
try {
    $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($path in $source) {
            $leaf = Split-Path -Leaf $path
            $e = $zip.CreateEntry($leaf, [IO.Compression.CompressionLevel]::Optimal)
            $e.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $data = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $path).Path)
            if ($leaf -notmatch '\.(dll|exe)$') {
                $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path)
                $data = [Text.Encoding]::UTF8.GetBytes($text.Replace("`r`n","`n"))
            }
            $output = $e.Open()
            try { $output.Write($data,0,$data.Length) } finally { $output.Dispose() }
        }
    } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
$hash = Get-BridgeHash $dest
"$hash  $archive" | Set-Content -Encoding ASCII "$dest.sha256"
Write-Output "$dest  $hash"

