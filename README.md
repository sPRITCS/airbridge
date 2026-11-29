<p align="center">
  <img src="docs/logo-dark.png#gh-dark-mode-only" width="380" alt="AirBridge">
  <img src="docs/logo-light.png#gh-light-mode-only" width="380" alt="AirBridge">
</p>

<div align="center">

[![License][shield-license]][repo-license]
[![Downloads][shield-downloads]][repo-releases]
[![Version][shield-version]][repo-latest]
[![Platform][shield-platform]][repo-latest]

</div>

----

AirBridge lets you hear your phone and your PC at the same time, in one pair of Bluetooth headphones. It turns your Windows PC into a Bluetooth speaker for your phone and mixes the phone's sound in with the PC's own, so a call on the PC, a video on your phone and your music all play in the same AirPods.

Running into a problem? See [Troubleshooting](#troubleshooting). If that doesn't cover it, or you have an idea, please [open an issue][repo-issues].

AirBridge runs on Windows 10 (version 2004 or newer) and Windows 11.

> [!CAUTION]
> Only download AirBridge from this repository's [Releases][repo-releases] page. The app isn't code-signed, so a copy from anywhere else could have been tampered with.

## Frequently Asked Questions

**Q: How can headphones play two devices at once?**

**A:** On their own they can't, and that's the problem AirBridge solves. Bluetooth headphones like AirPods only stream from one device at a time. With AirBridge, the headphones stay connected to the PC, your phone plays to the PC as if it were a speaker, and Windows mixes the two.

**Q: Do I need to install anything on my phone?**

**A:** No. AirBridge uses the standard Bluetooth audio your phone already has, so iPhone and Android both work.

**Q: Why does Windows say "Windows protected your PC"?**

**A:** AirBridge isn't signed by a publisher, so SmartScreen doesn't recognize it yet. Click **More info**, then **Run anyway**. You only need to do this once.

**Q: My antivirus flagged AirBridge. Is it safe?**

**A:** AirBridge's full source code is in this repository, and it never asks for admin rights. Antivirus "reputation" checks sometimes flag programs that are new, rarely downloaded and not code-signed, just for being unfamiliar. To check your copy, compare its fingerprint with the SHA-256 listed in the [release notes][repo-latest]: in PowerShell, run `Get-FileHash .\AirBridge-Setup.exe`. If they match, it's the genuine file; you can restore it from **Windows Security › Protection history** and [report the false positive to Microsoft][ms-submit].

**Q: Why are videos on my phone slightly out of sync?**

**A:** The phone's sound travels over Bluetooth twice (phone to PC, then PC to headphones). That adds a delay the phone doesn't know about, so it can't make up for it. Music and podcasts aren't affected, and neither is anything playing on the PC.

**Q: Can I take phone calls through it?**

**A:** Windows only lets specially permitted apps such as Phone Link handle phone calls, so calls still go through Phone Link; AirBridge carries everything else. Tip: give the PC a separate microphone for calls. Whenever anything uses the AirPods' own mic, Windows drops them into a lower-quality "Hands-Free" mode.

## Features

- Hear your phone and your PC together in any Bluetooth headphones paired with the PC
- Nothing to install on the phone; works with iPhone and Android
- A two-minute setup guide that checks each step for you
- Connects by itself, reconnects when the phone comes back in range, and has a refresh button for when it gets stuck
- Shows the sound's route at a glance: your phone, the PC and the output, by name
- Lives in the system tray, where the icon's rings show the state (green playing, white connected, amber searching), and can start with Windows
- A quick installer that needs no admin rights, or a portable .exe if you'd rather not install anything

## Installing

Download **AirBridge-Setup.exe** from the [latest release][repo-latest] and run it. It installs AirBridge for just you (no admin prompt), adds it to the Start menu, and can start it with Windows. When it opens, the setup guide walks you through connecting your headphones, pairing your phone and playing something. That's it.

Rather not install anything? Download **AirBridge.zip** instead, unzip it anywhere, and run **AirBridge.exe**.

The first time you run either one, Windows SmartScreen will probably show a warning. That's because AirBridge is new and unsigned, not because anything was found in it. Click **More info**, then **Run anyway**.

AirBridge needs nothing else: it runs on the .NET Framework 4.8 that comes with Windows 10 and 11.

To update, run the new installer; it closes AirBridge first. To uninstall, go to **Settings › Apps › Installed apps › AirBridge › Uninstall**, which also removes its settings and startup entry.

## Screenshots

<p align="center">
  <img src="docs/main-window.png" width="32%" alt="The main window, playing from a phone">
  <img src="docs/setup-welcome.png" width="32%" alt="The setup guide's welcome page">
  <img src="docs/setup-phone.png" width="32%" alt="The setup guide's phone pairing step">
</p>

## How it works

```
Phone ──Bluetooth──► Windows PC ──Bluetooth──► Headphones
                         ▲
          PC's own sound ┘   (Windows mixes both)
```

AirBridge uses Windows' built-in Bluetooth audio receiver (the `AudioPlaybackConnection` API, an A2DP sink) to make the PC a speaker for your phone. Windows plays the phone's audio on the default output and mixes it with everything else, so AirBridge's job is to keep that link up and tell you what's going on.

The delay, measured on one PC: about 35 ms inside the PC, and about 277 ms from the PC to AirPods, which is mostly the AirPods' own buffer. A faster playback path and switching between the AAC and SBC codecs were both tried, and neither made a real difference.

## Troubleshooting

| Problem | Fix |
|---|---|
| Stuck on "Searching", or connected but silent | Click **↻** next to "Devices" to drop the link and reconnect straight away. |
| Connected, but the sound stays on the phone | Send the phone's audio to the PC. **iPhone:** Control Center › AirPlay icon on the music controls › your PC's name. **Android:** the output button in the media controls › your PC's name. |
| "Isn't connected yet" | Unlock the phone, open its Bluetooth settings, and tap your PC's name. |
| Too quiet | Turn the phone's volume all the way up and leave it there, then set the loudness on the PC. The phone turns its audio down before sending it. |
| The iPhone keeps taking the AirPods back | On the iPhone: Settings › Bluetooth › (i) next to the AirPods › Connect to This iPhone › **When Last Connected to This iPhone**. |
| Sound comes out of the wrong device | Click **Change** next to "Plays on" and pick your headphones. For AirPods, pick **Headphones**, not "Hands-Free". |
| Crackles, dropouts, or it disconnects when you walk away | Keep the phone within about 10 m of the PC, and use 5 GHz Wi-Fi rather than 2.4 GHz if you can: the PC's one Bluetooth radio carries both connections. |

## Building from source

Double-click `build.cmd`. It uses the C# compiler that ships with Windows, so there's nothing to install. `build.cmd -Package` also makes `dist\AirBridge.zip` and, if [Inno Setup 6][inno] is installed (`winget install JRSoftware.InnoSetup`), the installer `dist\AirBridge-Setup.exe` from [`installer\AirBridge.iss`](installer/AirBridge.iss). It prints each file's SHA-256 for the release notes.

The app is WPF on .NET Framework 4.8, written in C# 5 so that built-in compiler can build it. The source is in [`src`](src), and [`tools`](tools) has a command-line version plus scripts that measure the delay and switch Bluetooth codecs. Settings are stored in `%APPDATA%\AirBridge\settings.ini`, and "Start with Windows" is an `AirBridge` entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

## License

AirBridge is released under the [MIT License][repo-license].

[shield-license]: https://img.shields.io/github/license/sPRITCS/airbridge?color=3dd68c
[shield-downloads]: https://img.shields.io/github/downloads/sPRITCS/airbridge/total?color=3dd68c
[shield-version]: https://img.shields.io/github/v/release/sPRITCS/airbridge?color=3dd68c
[shield-platform]: https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4

[repo-license]: LICENSE
[repo-releases]: https://github.com/sPRITCS/airbridge/releases
[repo-latest]: https://github.com/sPRITCS/airbridge/releases/latest
[repo-issues]: https://github.com/sPRITCS/airbridge/issues
[ms-submit]: https://www.microsoft.com/wdsi/filesubmission
[inno]: https://jrsoftware.org/isinfo.php
