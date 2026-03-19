[CmdletBinding()]
param(
    [string]$Version = "v0.4"
)

$ErrorActionPreference = "Stop"

$repoRoot = $PSScriptRoot
$projectFile = Join-Path $repoRoot "KeepSoundbarAwake\KeepSoundbarAwake.csproj"
$distRoot = Join-Path $repoRoot "dist"
$publishDir = Join-Path $distRoot "_publish\win-x64"
$releaseName = "KeepSoundbarAwake-win-x64-$Version"
$releaseDir = Join-Path $distRoot $releaseName
$zipPath = Join-Path $distRoot "$releaseName.zip"
$hashPath = Join-Path $distRoot "$releaseName.sha256.txt"

Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $releaseDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
Remove-Item $hashPath -Force -ErrorAction SilentlyContinue

New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

dotnet publish $projectFile `
    -c Release `
    -f net9.0-windows `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDir

$filesToCopy = @(
    "KeepSoundbarAwake.exe",
    "bass_x64.dll"
)

foreach ($name in $filesToCopy)
{
    Copy-Item (Join-Path $publishDir $name) $releaseDir -Force
}

$packagingRoot = Join-Path $repoRoot "packaging\windows"

Copy-Item (Join-Path $packagingRoot "Install-KeepSoundbarAwake.cmd") $releaseDir -Force
Copy-Item (Join-Path $packagingRoot "Install-KeepSoundbarAwake.ps1") $releaseDir -Force
Copy-Item (Join-Path $packagingRoot "Uninstall-KeepSoundbarAwake.cmd") $releaseDir -Force
Copy-Item (Join-Path $packagingRoot "Uninstall-KeepSoundbarAwake.ps1") $releaseDir -Force
Copy-Item (Join-Path $repoRoot "README.md") $releaseDir -Force
Copy-Item (Join-Path $repoRoot "LICENSE") $releaseDir -Force

Compress-Archive -Path (Join-Path $releaseDir "*") -DestinationPath $zipPath -CompressionLevel Optimal

$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash *$(Split-Path $zipPath -Leaf)" | Set-Content $hashPath -NoNewline

Write-Host "release folder: $releaseDir"
Write-Host "zip: $zipPath"
Write-Host "sha256: $hashPath"

