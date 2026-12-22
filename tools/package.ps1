# Builds the MOD and puts the DLL and manifest into dist\RelicChoiceStandalonePatch-<version>.zip. Nothing is installed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
dotnet build (Join-Path $root 'src') -c Release -nologo -v q
if ($LASTEXITCODE) { exit 1 }
$manifest = Join-Path $root 'src\RelicChoiceStandalonePatch.json'
$version = (Get-Content $manifest -Raw -Encoding UTF8 | ConvertFrom-Json).version
$folder = Join-Path $root 'dist\RelicChoiceStandalonePatch'
New-Item -ItemType Directory -Force $folder | Out-Null
Copy-Item (Join-Path $root 'src\bin\Release\net9.0\RelicChoiceStandalonePatch.dll'), $manifest, (Join-Path $root 'LICENSE') $folder
$zip = Join-Path $root "dist\RelicChoiceStandalonePatch-$version.zip"
Compress-Archive -Path $folder -DestinationPath $zip -Force
"$zip"
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path (Join-Path $root 'dist\SHA256SUMS') -Value "$hash  $(Split-Path $zip -Leaf)" -Encoding ascii
