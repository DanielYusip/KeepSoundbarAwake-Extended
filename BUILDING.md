# Building

This repo is just .NET 9 plus the BASS native libraries. No weird build system.

## What you need

- .NET 9 SDK
- Windows if you want the tray build or the Windows install scripts

## Normal dev build

```powershell
dotnet build KeepSoundbarAwake.sln
```

Useful outputs after that:

- console build: `KeepSoundbarAwake\bin\Debug\net9.0\KeepSoundbarAwake.exe`
- Windows tray build: `KeepSoundbarAwake\bin\Debug\net9.0-windows\KeepSoundbarAwake.exe`

## Windows release build

Use the PowerShell script from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

That makes:

- `dist\KeepSoundbarAwake-win-x64-v0.4\`
- `dist\KeepSoundbarAwake-win-x64-v0.4.zip`
- `dist\KeepSoundbarAwake-win-x64-v0.4.sha256.txt`

The zip is the thing to upload to GitHub Releases.

## What goes in the Windows zip

- `KeepSoundbarAwake.exe`
- `bass_x64.dll`
- `Install-KeepSoundbarAwake.cmd`
- `Install-KeepSoundbarAwake.ps1`
- `Uninstall-KeepSoundbarAwake.cmd`
- `Uninstall-KeepSoundbarAwake.ps1`
- `README.md`
- `LICENSE`

The Windows tray build now includes a small settings window. Once the app is running, open the tray icon and click `Settings...` or just double-click the icon.

## Install flow for end users

If someone just wants to try it, they can extract the zip and run `KeepSoundbarAwake.exe`.

If they want the cleaner install path, they can run:

```powershell
.\Install-KeepSoundbarAwake.cmd -EnableStartup -Device default -Period 3
```

That copies the release to `%LocalAppData%\KeepSoundbarAwake`, makes a Start Menu shortcut, turns on startup, and starts the tray app.

## GitHub Actions

There is a simple workflow in `.github/workflows/build.yml`.
It builds the solution on Windows and uploads the release zip and hash file as artifacts.
