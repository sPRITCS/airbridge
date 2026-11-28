# AirBridge

Hear your phone and your PC at the same time, in one pair of Bluetooth headphones: a
call on the PC, videos on your phone, music, all at once.

**[Download the latest version](../../releases/latest)** (Windows 10 2004 or newer, or Windows 11).

![The AirBridge window](docs/main-window.png)

## How it works

Bluetooth headphones like AirPods can only listen to one device at a time. That limit
is in their firmware, so no app can make them connect to two devices at once. AirBridge
gets around it by sending everything through the PC:

```
Phone ──Bluetooth (the PC acts as a speaker)──► Windows PC ──Bluetooth──► Headphones
                                                 ▲
                                   PC's own sound ┘  (Windows mixes both)
```

The headphones stay connected to the PC. The phone plays its sound to the PC as if the PC
were a Bluetooth speaker, and Windows mixes it with the PC's own sound. Nothing needs to
be installed on the phone.

## Get started

1. Download **AirBridge.zip** from the [latest release](../../releases/latest), unzip it
   anywhere, and double-click **AirBridge.exe**.
   If Windows says *"Windows protected your PC"*, click **More info**, then **Run
   anyway**. AirBridge isn't signed by a publisher, so Windows asks once.
2. Follow the setup guide. It takes about two minutes and checks each step for you:
   1. Connect your headphones to the PC.
   2. Pair your phone with the PC.
   3. Play something on your phone.

![The setup guide](docs/setup-welcome.png)

**Needs:** Windows 10 version 2004 or newer, or Windows 11, with Bluetooth. Works with
iPhone and Android phones (tested with an iPhone and AirPods Pro).

## Everyday use

AirBridge lives in the system tray (the **^** next to the clock). Click the icon to open
it, or right-click it for Connect/Disconnect, the setup guide, Start with Windows, and
Quit. The rings of the logo, in the tray and in the window, show what's happening:

| Rings | Meaning |
|---|---|
| Green, rippling outwards | Playing your phone's sound |
| White | Connected, waiting for sound |
| Amber | Looking for the phone (Bluetooth off, out of range, or not connected yet) |
| Dimmed | Off, or no phone paired |

The window shows the sound's route (your phone, this PC, and the output with their real
names), and lets you switch phones or outputs from there. On Windows 11 it uses the Mica
material, like the Settings app; on Windows 10 it's plain dark.

Tick **Start AirBridge when I sign in to Windows** and it connects to your phone by
itself every time.

## If something doesn't work

| Problem | Fix |
|---|---|
| Stuck on "Searching", or connected but silent | Click **↻** next to "Devices" to drop the link and reconnect straight away. |
| Connected, but no sound | Send the phone's audio to the PC. **iPhone:** Control Center > AirPlay icon on the music controls > your PC's name. **Android:** the output button in the media controls > your PC's name. |
| "Isn't connected to this PC yet" | Unlock the phone, open its Bluetooth settings, and tap your PC's name. |
| Too quiet | Turn the phone's volume all the way up and leave it there, then set the loudness on the PC. The phone turns its audio down before sending it, so a half-volume phone sounds very quiet. |
| The iPhone keeps taking the AirPods back | On the iPhone: Settings > Bluetooth > (i) next to the AirPods > Connect to This iPhone > **When Last Connected to This iPhone**. |
| Sound comes from the wrong device | In AirBridge, click **Change…** next to "Sound plays on" and pick your headphones. For AirPods, pick **Headphones**, not "Hands-Free". |
| Crackles or dropouts | Keep the phone close to the PC, and use 5 GHz Wi-Fi rather than 2.4 GHz if you can: the PC's one Bluetooth radio carries both connections. |

## Good to know

- **Delay.** The phone's sound crosses Bluetooth twice, so it arrives late. Music,
  podcasts and calls are fine; phone videos will be slightly out of sync. Measured on
  one PC: about 35 ms inside the PC, and about 277 ms from the PC to AirPods (the AirPods
  buffer that much themselves). The phone-to-PC trip comes on top. Software on the PC
  can't shorten the Bluetooth trips; we tried a faster playback path and switching
  between the AAC and SBC codecs, and neither helped.
- **Calls.** AirBridge carries media audio. When something on the PC uses the AirPods'
  microphone, Windows switches the AirPods to a lower-quality "Hands-Free" mode until the
  mic is released, so a separate mic gives better sound on PC calls.
- **Range.** The phone has to stay within Bluetooth range of the PC, about 10 m.

## For tinkerers

**Build it yourself:** double-click `build.cmd`. It uses the C# compiler that ships with
Windows, so nothing needs to be installed. `build.cmd -Package` also makes
`dist\AirBridge.zip` (the app plus `Start here.txt`) for sharing.

| Path | What it is |
|---|---|
| `src\PhoneBridge.cs` | Connects to the phone with Windows' `AudioPlaybackConnection` API (A2DP sink), reconnects, and works out the status messages |
| `src\Native.cs` | Awaiting WinRT calls, detecting phone audio from the audio session Windows plays it in, and the Windows 11 Mica backdrop |
| `src\Logo.cs` | The logo as vector shapes, and the animated version that shows the state |
| `src\Icons.cs` | The logo as bitmaps: tray icons per state, and the app icon |
| `src\Theme.cs` | Colours, fonts and control styles (WPF, as XAML parsed at startup) |
| `src\MainWindow.cs` | The window, title bar, and view transitions |
| `src\HomeView.cs` | The home screen |
| `src\SetupView.cs` | The setup guide |
| `src\Parts.cs` | The device route, phone picker, and setup status lines |
| `src\Tray.cs` | Tray icon and its menu |
| `src\App.cs` | Startup, single instance, and the `--tray` / `--screenshots <folder>` options |
| `tools\AirBridge.ps1` | Command-line version, with `-LowLatency` and `-CompareDelay` experiments |
| `tools\Measure-Delay.ps1` | Measures the PC's share of the delay while the phone plays |
| `tools\Measure-AirPodsDelay.ps1` | Measures the PC → headphones delay with a desk microphone |
| `tools\Set-AirPodsCodec.ps1` | Switches Windows' Bluetooth audio codec between AAC and SBC (needs admin) |

Settings are stored in `%APPDATA%\AirBridge\settings.ini`. "Start with Windows" is an
entry named AirBridge under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

## License

MIT. See [LICENSE](LICENSE).
