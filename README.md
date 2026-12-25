# HassAmp

A little Windows remote for Home Assistant in the classic Winamp 2.91 skin.
Pick a room and play something. The music comes out of the speaker in that room.

**[Download HassAmp for Windows x64](https://github.com/alphasixtyfive/HassAmp/releases/latest)**

![HassAmp playing Breathe with the equalizer open and the playlist docked on the right](screenshots/side.png)

## Getting started

1. Grab **Standalone** or, if you have the .NET 10 Desktop Runtime, **Compact**.
   Unzip it and run `HassAmp.exe`.
2. Enter your Home Assistant address and a long-lived access token. You can
   create one under **Profile → Security** in Home Assistant.
3. Pick a player. Click **PL** to browse music or press **Ctrl+P** for Preferences.

Drag the playlist by its title bar to the top right corner of the player.
It snaps into place and moves with the player. You can dock it underneath too.
Drag a long song title to read it. Press **Alt+S** to load or switch classic skins.

Press **Ctrl+F1** and click **Check for updates**. Choose **Install** to
restart with the new version. Your settings and taskbar pin stay put.

## Music Assistant

Basic playback works with Home Assistant alone. For the queue, EQ and
visualizer, HassAmp talks to the Music Assistant app through the Home
Assistant sidebar. You only need the Home Assistant token.

Set up the [Music Assistant integration](https://www.home-assistant.io/integrations/music_assistant/).
If your speaker appears twice, pick the **Music Assistant** version and
start a track from its library.

Click **[Queue]** in the library or press **Ctrl+Q** from the player.
Press it again to go back. White marks the current song. Blue marks your selection.
Press **J**, type part of the artist or title, then hit Enter to jump.

![Jump to File showing all the Prodigy tracks in the queue](screenshots/jump.png)

## Equalizer

**EQ** opens ten bands and a preamp on compatible players. Click **ON**
to enable it. Try **Presets → Rock**, then click **ON** again to
compare. **AUTO** lowers the preamp by the largest boost.

The sliders adjust [digital signal processing](https://www.music-assistant.io/dsp/)
for that room in Music Assistant. Music Assistant saves the levels when you change them.
Grouped speakers and custom DSP setups open the speaker controls instead.
You can also get there by right clicking the equalizer.

![Speaker controls with volume, mute, input and sound mode](screenshots/speaker.png)

## Bouncing bars

In Music Assistant, open **Settings → Plugins → Add a plugin** and choose
[MilkDrop Visualizer](https://www.music-assistant.io/plugins/milkdrop-visualizer/).
HassAmp uses the playing queue's live waveform. The bars show how much
bass, midrange and treble are in the music. Click the display to switch
to the oscilloscope or turn it off. Right click to change the bands,
peaks and falloff speed.

![The oscilloscope follows the playing track](screenshots/oscilloscope.png)

**Radio on Sendspin** can show bars even when MilkDrop has no waveform.
HassAmp briefly appears as a display in the room while you listen. It draws
the bars on the speaker’s playback clock without opening the station again.
You can turn this off in **Preferences → Playback**.

## Build

On Windows x64 with the .NET 10 SDK, run `.\build.ps1` in PowerShell.
You'll find `HassAmp.exe` in `%LOCALAPPDATA%\HassAmpBuild\compact`.
Use `.\build.ps1 -SelfContained` to bundle the runtime.

[Manual](MANUAL.md) | [License](LICENSE) | [Skin credits](NOTICE.md)
