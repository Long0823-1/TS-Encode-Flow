param([switch]$SkipPublish)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent

# Build the same publish output the MSI ships, unless it already exists.
if(-not $SkipPublish){ & (Join-Path $PSScriptRoot 'publish.ps1') }
$release=Join-Path $root 'build/release'
if(-not (Test-Path (Join-Path $release 'TS-Encode-Flow.exe'))){ throw 'Publish output is missing TS-Encode-Flow.exe. Run scripts/publish.ps1 first.' }

$version=(Select-String -Path (Join-Path $root 'src/App/EncodeFlow.App.csproj') -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value
$zip=Join-Path $root "build/TS-Encode-Flow-$version-win-x64.zip"
if(Test-Path $zip){ Remove-Item $zip -Force }
# Never use Compress-Archive here: Windows PowerShell writes backslash entry
# names and explicit directory entries, which the in-app updater cannot
# extract. ZipFile.CreateFromDirectory writes forward-slash file entries.
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($release,$zip,[System.IO.Compression.CompressionLevel]::Optimal,$false)
$hash=(Get-FileHash $zip -Algorithm SHA256).Hash
Write-Output "ZIP: $zip"
Write-Output "SHA-256: $hash"
