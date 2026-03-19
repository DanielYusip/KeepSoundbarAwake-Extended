[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "KeepSoundbarAwake"),
    [string]$Device = "default",
    [ValidateRange(1, 1440)]
    [int]$Period = 5,
    [switch]$EnableStartup,
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

$sourceDir = $PSScriptRoot
$exeName = "KeepSoundbarAwake.exe"
$sourceExe = Join-Path $sourceDir $exeName
$installedExe = Join-Path $InstallDir $exeName
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\KeepSoundbarAwake"
$shortcutPath = Join-Path $startMenuDir "KeepSoundbarAwake.lnk"

if (-not (Test-Path $sourceExe))
{
    throw "KeepSoundbarAwake.exe was not found next to this script."
}

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null

Get-ChildItem $sourceDir -File | ForEach-Object {
    Copy-Item $_.FullName (Join-Path $InstallDir $_.Name) -Force
}

New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $installedExe
$shortcut.WorkingDirectory = $InstallDir
$shortcut.IconLocation = $installedExe
$shortcut.Save()

if ($EnableStartup)
{
    & $installedExe --startup on --device $Device --period $Period

    if ($LASTEXITCODE -ne 0)
    {
        throw "startup setup failed"
    }
}

if (-not $NoLaunch)
{
    Start-Process -FilePath $installedExe -WorkingDirectory $InstallDir
}

Write-Host "installed to $InstallDir"
Write-Host "start menu shortcut: $shortcutPath"

if ($EnableStartup)
{
    Write-Host "startup is on"
}
else
{
    Write-Host "startup is still off"
}

