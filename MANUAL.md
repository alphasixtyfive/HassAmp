# HassAmp

A portable Home Assistant remote for Windows, built around the original
Winamp 2.91 skin. The player opens at double size (550 × 232 pixels) with
square corners. Audio plays on the Home Assistant device you select.
Launching HassAmp again brings your existing player back.

![Classic stacked layout with the equalizer and playlist](hassamp.png)

## Connect

1. [Download the latest release](https://github.com/alphasixtyfive/HassAmp/releases/latest).
   Extract the ZIP and run **HassAmp.exe**. The compact version uses
   the Windows x64 .NET 10 Desktop Runtime. The standalone version
   includes its own runtime.
2. Enter your Home Assistant address, including its port. Use HTTPS when
   available. HTTP sends the token over the network in clear text.
3. In Home Assistant, open **Profile → Security** and create a long-lived
   access token. Paste it into HassAmp and click **Find players**.
4. Choose a room and click **Use player**. You can filter by name or entity ID.

Click the lightning bolt or song title to switch players.
The picker opens on your current player. **Only show available** hides
players with an unknown or unavailable state. Idle and powered-off players
remain selectable. **Use player** remembers the filter. Use the arrow keys
or Page Up and Page Down to move through the results, then press Enter.

Open **Preferences → Home Assistant** to change the server or token. Changing the
address clears the token field. **Forget connection** asks for confirmation before
removing the saved connection. To revoke the token, remove it in Home Assistant.

## Preferences

Press **Ctrl+P** to open the classic preferences dialog. Select a category
in the tree at the left. Changes take effect immediately. Use **Close** or
Escape to return to the player. Windows scales this dialog independently
of the player artwork. Turn on the system tray icon under **General Preferences**
for playback controls on right click. Double click the icon to restore the player.

## Player

HassAmp listens for changes to the selected player over Home Assistant's
WebSocket connection. If it disconnects, HassAmp checks the player every
three seconds until the connection is back.

| Control | Action |
| --- | --- |
| Top left button, right click or Alt+F | Open the player menu |
| Ctrl+F1 | About HassAmp, keyboard shortcuts and version history |
| Top right buttons | Minimize, roll up into WindowShade, close |
| Double click the title bar or Ctrl+W | Toggle WindowShade |
| Z, X, C, V, B | Previous, play, pause or resume, stop, next |
| Left and right arrows | Seek five seconds |
| Mouse wheel or up and down arrows | Change volume |
| Balance control or M | Mute or unmute |
| S and R | Toggle shuffle and cycle repeat |
| Clock or Ctrl+T | Switch between elapsed and remaining time |
| Song title | Drag to read a long title or click to choose a player |
| Playback display | Cycle bars, waveform and off, or power on an idle device marked POWER ON |
| O, A, I, D, V at left | Preferences, always on top, player picker, double size, visualization |
| Ctrl+P, Ctrl+A, Ctrl+D | Preferences, always on top, double size |
| EQ or Alt+G | Open the equalizer or speaker controls |
| J | Find a song in the queue or current folder and jump to it |
| PL or Alt+E | Show or hide the music library |
| Ctrl+Q | Open the playing queue or switch back to the library |
| Alt+S | Switch skins |
| Eject or L | Open the music library |

The version number is below the logo in **About HassAmp**. Use the left and
right arrows to switch tabs and **Esc** to close the window.

To update, click **Check for updates**. If a newer release is available,
click **Install** to download it and restart HassAmp. The player checks
the ZIP against GitHub's SHA256 digest, then replaces the executable in
its current folder. Your shortcuts, settings and skin stay in place.
Keep HassAmp in a folder you can write to.

Drag the player to move the windows together. Hold Shift to ignore screen edges.
Drag a panel away by its title bar to detach it. Dock the playlist below
the stack or line it up with the top right corner of the player. It moves
with the main window. Hold Shift while dragging to skip snapping.
Minimize and restore the group from the main window and taskbar. The small
square on each title bar rolls that window up separately. Ctrl+W rolls up
the active window. HassAmp restores open panels, positions and WindowShade
settings the next time it starts.

## Music Assistant

HassAmp uses the [Music Assistant integration](https://www.home-assistant.io/integrations/music_assistant/)
to control playback through Home Assistant. For the queue, EQ and waveform it
also needs the Music Assistant app in the Home Assistant sidebar. A standalone
Music Assistant server with only the integration can still provide basic controls.

If two players have the same name, choose the one the integration created.
Play a track from the Music Assistant library and press **Ctrl+Q**.
A queue with the current song highlighted confirms the connection.

## Equalizer

On a compatible Music Assistant player, **EQ** opens the ten-band equalizer.
**ON** switches processing on or off. Drag a slider to change its gain.
The faders run from bass on the left to treble on the right. A change is
sent when you release the slider. **AUTO** lowers the preamp by the largest
boost. For example, a 4 dB boost sets the preamp to −4 dB. Moving the
preamp yourself switches AUTO off.

**PRESETS** offers Flat, Rock, Pop, Voice, Dance, Techno, Classical and
Full Bass. Music Assistant saves the
band levels and preamp for that room. AUTO lasts until you close the EQ
window or change players. Some changes can briefly interrupt playback.

Right click the equalizer to switch to **Sound controls**. HassAmp uses this
view for grouped speakers, custom DSP setups and players without compatible
equalizer controls. The fader adjusts volume. Use **ON** for power, **MUTE**
to silence the speaker, **INPUT** to change source or **PRESETS** for sound modes.

## Live visualization

Open **Settings → Plugins → Add a plugin** in Music Assistant. Pick
[MilkDrop Visualizer](https://www.music-assistant.io/plugins/milkdrop-visualizer/)
and play a track through the Music Assistant queue. HassAmp uses the
selected queue's timestamped waveform for the spectrum and oscilloscope.
The same display appears in WindowShade and the wide playlist. Click the
display to cycle modes. Right click it to choose wide or thin bars, turn
peaks on or off and adjust how fast the bars and peaks fall.

![Visualizer menu with band width, peaks and falloff controls](screenshots/visualizer.png)

The oscilloscope draws the audio samples in time order. The spectrum analyzer
splits those same samples into frequency bands. The peak markers hang briefly
above the bars. Switching the EQ off leaves the visualizer running.

### Radio on Sendspin

If MilkDrop has no waveform for a radio station, select **Spectrum analyzer**.
On a single compatible [Sendspin](https://www.sendspin-audio.com/build/guide/use-cases/)
player, HassAmp joins as a temporary display named **HassAmp Spectrum**.
Music Assistant sends frequency levels with playback timestamps. HassAmp
holds them until the speaker clock reaches each frame. The station stays
open only on Music Assistant. HassAmp neither plays nor records audio.

The display leaves when you stop, pause, mute, minimize or change players.
To disable it, clear **Sync radio bars with Sendspin** in **Preferences →
Playback**. You can also see the connection status there.

This requires the Music Assistant app to accept a visualizer through its
Sendspin connection and allow the current user to control the player.
HassAmp leaves existing speaker groups alone. The oscilloscope always
needs a waveform from MilkDrop. If neither source has data for the selected
mode, the meter stays blank.

The kbps, kHz and stereo indicators use the playing track's source format.
Hover over them for the codec and exact sample rate. The player shows the
reported bitrate or calculates the average from file size and duration.
FLAC without either value shows **VBR**. Other unknown values stay blank.

## Music library

PL browses the selected player's Home Assistant media library. Double click
a folder or track, or press Enter to open or play it. Selecting a song
starts it from the beginning on seekable players. The transport's Play
button still resumes paused playback. Press Backspace or
click the folder heading to go back. Drag the right or bottom edge to resize one
dimension, or the lower right grip to resize both. The library remembers
its size, current folder or queue, and scroll position. **Preferences → Playlist → Reset window size** restores the default.

Click **[Queue]** in the library. Click the upper counter in the footer
or press **Ctrl+Q** to go back. In the queue the counter
shows the selected track's duration and total time of the displayed tracks.
The queue follows the playing row and scrolls it into view. Selecting another
row or filtering lets you browse without losing your place. Use **SEL →
SEL NOW** to follow again. Double click a queue entry to play
that exact copy, even when the same track appears twice. The small transport
buttons control the playing track. Clicking the small clock switches both
clocks between elapsed and remaining time.

At 350 pixels wide (700 at double size), the classic playlist adds a small
visualizer beside the playback controls. Click it to cycle through bars,
waveform and off. Press F5 to refresh the current folder and keep your filter.

A blue row is the library selection. White text marks the current song
when it appears in this folder. Music Assistant may continue with related
tracks after your choices finish. Hover over the title or queue row to see
whether Autoplay picked it. Right click the player and clear **Autoplay recommendations** to stop that behavior for this
queue. Music Assistant removes upcoming recommendations when you do this.

Ctrl+F filters a folder as you type. Press Enter to search the server when
available. Escape clears the search, goes back, or closes the library.
The footer buttons follow the original playlist artwork.

| Button | Action |
| --- | --- |
| ADD | Add the selection to the queue, play it next or find music |
| REM | Remove a queue item, clear the filter or go back |
| SEL | Select the playing track, open a folder or play the selection |
| MISC | Open Preferences, change players or jump to a song |
| LIST OPTS | Refresh, switch views or return to the library root |

Queue controls depend on the selected player's capabilities. Music Assistant
may protect the current track, the next buffered track and past entries from
removal. Removing a queue entry leaves the library intact.

## Skins and local data

Press **Alt+S** and click **Load skin** to add a classic `.wsz` or `.zip` file.
Click a name in the list to switch skins. Loading another skin keeps the others.
**Winamp Classic** restores the bundled artwork. Missing sheets use the base skin.
HassAmp reads bitmap sheets, playlist colors, the visualizer palette in
`VISCOLOR.TXT` and window shapes in `REGION.TXT`. It does not run plugins or
support modern `.wal` skins.

Windows DPAPI protects your profile for the current user at
`%LOCALAPPDATA%\HassAmp\connection.dat`. Imported skins are kept in the
`Skins` folder beside it. An earlier `classic.wsz` still appears in the list.

## Build and test

Use Windows x64, PowerShell 7 and the .NET SDK specified in global.json.

```powershell
./build.ps1
./tests/WindowsSmoke.ps1 -AppPath "$env:LOCALAPPDATA\HassAmpBuild\compact\HassAmp.exe"
```

The build runs the unit tests and creates one executable in `compact`.
Use `./build.ps1 -SelfContained` for the larger bundle in `standalone`.
Both include the default skin and icon and ship with LICENSE and NOTICE.md.
There are no third party runtime packages. The standalone executable
extracts native runtime files to the .NET cache on first launch.
The smoke test starts a temporary REST and WebSocket server on loopback and
uses an isolated profile. Pass `-CaptureDirectory` to save window captures
and `-SkinPath` to test a second classic skin.

The Home Assistant client lives in `src/HomeAssistant`. The app in
`src/HassAmp` uses borderless Windows Forms windows. The `Classic` folder
contains the bitmap renderer, archive reader and shared window controls.
See [NOTICE.md](NOTICE.md) for artwork credits and redistribution terms.
