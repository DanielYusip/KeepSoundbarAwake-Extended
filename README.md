# KeepSoundbarAwake

This is a heavily modified version of [robsoft/KeepSoundbarAwake](https://github.com/robsoft/KeepSoundbarAwake). The original repo is what gave me the idea and the starting point, so thanks to robsoft for that.

The app plays a short high-frequency tone every few minutes so your soundbar, amp, TV, or speakers do not fall asleep when things get quiet.

The big difference in this version is the Windows experience. It runs as a tray app, can start with Windows, and can target a specific output device instead of just hoping the default one is the right one.

You also do not have to manage it from the terminal anymore. Once the app is running, you can open the tray icon and change the output device, interval, working hours, startup setting, and play the test tone from there.

## What this version adds

- Windows tray app with no terminal window staying open
- small settings window in the tray app, so you can manage it without terminal commands
- start with Windows support
- pick an output device by id, full name, partial name, or `default`
- `--list-devices` so setup is less annoying
- audible test tone for checking that the right device is being hit
- working hours window, including overnight ranges like `22:00-06:00`

## Windows quick start

Download the latest `KeepSoundbarAwake-win-x64-*.zip` release and extract it.

If you just want to try it, run:

```powershell
.\KeepSoundbarAwake.exe
```

If you want the "install it and forget about it" setup, run:

```powershell
.\Install-KeepSoundbarAwake.cmd -EnableStartup -Device default -Period 3
```

That copies the app into `%LocalAppData%\KeepSoundbarAwake`, makes a Start Menu shortcut, turns on startup, and starts the tray app right away.

If you want a specific speaker or soundbar instead of the default device:

```powershell
.\KeepSoundbarAwake.exe --list-devices
.\Install-KeepSoundbarAwake.cmd -EnableStartup -Device "Speakers (Realtek(R) Audio)" -Period 3
```

After that you can close the terminal. The tray app keeps running in the background, and it should come back on the next sign-in.

Once it is running, you can manage it from the tray icon:

- double-click the tray icon to open the settings window
- or right-click it and click `Settings...`

From there you can change the output device, interval, working hours, startup setting, and play the test tone without going back to the terminal.

## Useful commands

```powershell
.\KeepSoundbarAwake.exe --list-devices
.\KeepSoundbarAwake.exe --device default --period 3
.\KeepSoundbarAwake.exe --device "Realtek" --period 3
.\KeepSoundbarAwake.exe --startup on --device default --period 3
.\KeepSoundbarAwake.exe --startup status
.\KeepSoundbarAwake.exe --startup off
.\KeepSoundbarAwake.exe --console --device default --period 1 --test --verbose
```

## Options

- `--period`, `-p <minutes>`: how often to play the tone. default is `5`
- `--between`, `-b <HH:mm-HH:mm>`: only run inside that time window
- `--device`, `-d <id|name|default>`: choose the output device
- `--list-devices`: show available playback devices and exit
- `--startup <on|off|status>`: manage startup registration
- `--test`, `-t`: use the audible 1kHz test tone
- `--verbose`, `-v`: print status messages in console mode
- `--console`: force terminal mode
- `--background`: force tray mode on Windows

## Build and release notes

For normal local builds:

```powershell
dotnet build KeepSoundbarAwake.sln
```

For the Windows release zip:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

There is a longer write-up in [BUILDING.md](BUILDING.md). The short version is that the repo now has:

- a Windows release script
- install and uninstall scripts for the packaged Windows build
- a GitHub Actions workflow that builds the Windows release artifact
- a checked-in Windows release zip under `release-assets/` if you want the packaged build right from the repo

## Dependency and safety note

I checked the repo again before packaging it.

- the only NuGet package in use is `ManagedBass 3.1.1`
- the native audio libraries are the BASS binaries from Un4seen
- the Windows BASS DLLs in this repo are Authenticode-signed by Un4seen Developments Ltd
- the source code does not contain any network calls, download logic, self-update code, or shelling out to random commands
- Windows Defender did not report detections for this repo path during a custom scan on 2026-03-18

That is not some magical forever guarantee that any repo is "virus-free". It just means the dependency chain here is small, the shipped Windows native DLLs have a valid publisher signature, and nothing in the source looked like hidden installer nonsense.

## Credits

- original idea and base project: [robsoft/KeepSoundbarAwake](https://github.com/robsoft/KeepSoundbarAwake)
- tone files: https://www.wavtones.com/functiongenerator.php
- audio backend: BASS via `ManagedBass`

## License

MIT. See [LICENSE](LICENSE).
