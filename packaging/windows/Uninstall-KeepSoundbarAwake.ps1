[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "KeepSoundbarAwake")
)

$ErrorActionPreference = "Stop"

$exePath = Join-Path $InstallDir "KeepSoundbarAwake.exe"
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\KeepSoundbarAwake"
$shortcutPath = Join-Path $startMenuDir "KeepSoundbarAwake.lnk"
$resolvedExePath = $null

if (Test-Path $exePath)
{
    $resolvedExePath = (Resolve-Path $exePath).Path
}

if ($resolvedExePath)
{
    $startupEntry = (Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "KeepSoundbarAwake" -ErrorAction SilentlyContinue).KeepSoundbarAwake

    if ($startupEntry -and $startupEntry.IndexOf($resolvedExePath, [System.StringComparison]::OrdinalIgnoreCase) -ge 0)
    {
        & $exePath --startup off | Out-Host
    }
}

Get-Process KeepSoundbarAwake -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $resolvedExePath -and $_.Path.Equals($resolvedExePath, [System.StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force -ErrorAction SilentlyContinue

Start-Sleep -Milliseconds 500

if (Test-Path $shortcutPath)
{
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)

    if ($resolvedExePath -and $shortcut.TargetPath.Equals($resolvedExePath, [System.StringComparison]::OrdinalIgnoreCase))
    {
        Remove-Item $shortcutPath -Force -ErrorAction SilentlyContinue
    }
}

if (Test-Path $startMenuDir)
{
    $remainingItems = Get-ChildItem $startMenuDir -Force -ErrorAction SilentlyContinue

    if (-not $remainingItems)
    {
        Remove-Item $startMenuDir -Force -ErrorAction SilentlyContinue
    }
}

Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "removed $InstallDir"
