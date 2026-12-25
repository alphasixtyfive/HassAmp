# HassAmp

A little Windows remote for Home Assistant with the classic Winamp 2.91 skin.

**[Download for Windows x64](https://github.com/alphasixtyfive/HassAmp/releases/latest)**

Choose **Standalone** to get everything in one ZIP. If you already have the
.NET 10 Desktop Runtime, grab **Compact**. Unzip it and run `HassAmp.exe`.

![HassAmp playing The Prodigy with the classic playlist open](hassamp.png)

Enter your Home Assistant URL and a long-lived access token, then pick a
player. The music plays in that room.

**PL** opens the library. Press **Ctrl+Q** to see the Music Assistant queue
or **J** to jump to a song. Drag the playlist to the right edge of the
player to snap them together.

**EQ** opens the equalizer on supported Music Assistant players.
Right click it for speaker controls. **Ctrl+P** opens Preferences.

For the bouncing bars, enable **MilkDrop Visualizer** in Music Assistant.
If a public MP3 station has no waveform, HassAmp can read the same stream
silently on your PC. Switch this off in **Preferences → Playback**.

## Build

On Windows x64 with the .NET 10 SDK, run `.\build.ps1` in PowerShell.
You'll find `HassAmp.exe` in `%LOCALAPPDATA%\HassAmpBuild\compact`.
Use `.\build.ps1 -SelfContained` to bundle the runtime.

[Manual](MANUAL.md) | [License](LICENSE) | [Skin credits](NOTICE.md)
