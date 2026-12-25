param(
    [Parameter(Mandatory)][string]$AppPath,
    [string]$CaptureDirectory,
    [string]$SkinPath
)

# Exercise only windows from our isolated process. No real credentials or desktop input.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class TestWindow {
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr awareness);
    delegate bool Callback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback f, IntPtr arg);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int process);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr w, StringBuilder caption, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr w, int mode);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w,int msg,int p,int data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr w,int msg,int p,string text);
    [DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=CharSet.Unicode)] public static extern IntPtr ReadText(IntPtr w,int msg,int size,StringBuilder text);
    [DllImport("user32.dll")] public static extern IntPtr ChildWindowFromPointEx(IntPtr w,long pt,int flags);
    [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, [In,Out] int[] point, int count);
    public static void ClickPreference(IntPtr w, int x, int y, bool button) {
        int[] b = new int[4];
        GetWindowRect(w,b);
        double scale = (b[2]-b[0])/470.0;
        int[] p = {(int)(scale*x),(int)(scale*y)};
        IntPtr child;
        while ((child = ChildWindowFromPointEx(w, ((long)p[1]<<32) + p[0],1)) != w && child != IntPtr.Zero) {
            MapWindowPoints(w,child,p,1);
            w = child;
        }
        if (button) {
            PostMessage(w,0xf5,0,0);
            return;
        }
        int pt = (p[1]<<16)+p[0];
        PostMessage(w,0x201,1,pt);
        PostMessage(w,0x202,0,pt);
    }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, [Out] int[] rect);
    [DllImport("gdi32.dll")] public static extern bool SetViewportOrgEx(IntPtr dc,int x,int y,IntPtr old);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,int flags);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr w, IntPtr dc,int flags);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr w,int attribute,out int value,int size);
    public static void CheckPixels(int[] pixels, int width, int scale, string view) {
        int height = pixels.Length / width;
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                // Windows paints the caret and selection in native edit fields.
                if ((view == "setup" || view == "missingtoken") && (y/scale >= 41 && y/scale < 55 || y/scale >= 81 && y/scale < 95)) continue;
                if (view.StartsWith("picker") && y/scale >= 24 && y/scale < 38) continue;
                int a = pixels[y*width+x];
                int b = pixels[(y-y%scale)*width+x-x%scale];
                if ((a & 0xffffff) != (b & 0xffffff))
                    throw new Exception(view + " has a split pixel at " + x + ", " + y);
            }
        }
        if (view == "picker" || view == "pickerBottom" || view == "pickerSelected") {
            int y = view == "picker" ? 46 : 118;
            if ((pixels[(y*width+248)*scale] & 0xffffff) != 0x8d7138)
                throw new Exception("The player list scrollbar is missing or out of sync.");
        }
        if (view == "graphicAfterZoom" && (pixels[(22*width+45)*scale] & 0xffffff) != 0x00d600)
            throw new Exception("Changing size switched off AUTO.");
        if (view == "player" || view == "paused") {
            int bass = pixels[(58*width+32)*scale] & 0xffffff;
            int treble = pixels[(58*width+96)*scale] & 0xffffff;
            if ((bass == 0x188408) != (view == "player") || treble == 0x188408)
                throw new Exception("Unexpected audio response in " + view);
        }
        if (view == "wide" || view == "wideWave" || view == "wideOff") {
            // Inspect the 71 by 16 pixel display in the playlist footer.
            bool bars = false, wave = false;
            for (int y = height / scale - 26; y < height / scale - 10; y++)
            for (int x = width / scale - 222; x < width / scale - 151; x++) {
                int color = pixels[(y*width+x)*scale] & 0xffffff;
                bars |= color == 0x188408;
                wave |= color == 0xffffff;
            }
            if (bars != (view == "wide") || wave != (view == "wideWave"))
                throw new Exception("Wrong playlist visualization in " + view);
        }
        if (view == "restoredqueue" && (pixels[(32*width+13)*scale] & 0xffffff) != 0x0000c6)
            throw new Exception("Did not restore the selected queue row.");
        if (view == "following") {
            // Track four must scroll into the second visible row with both white text and a blue selection.
            bool current = false;
            for (int y = 32; y < 44; y++)
            for (int x = 15; x < 180; x++)
                current |= (pixels[(y*width+x)*scale] & 0xffffff) == 0xffffff;
            if (!current || (pixels[(32*width+13)*scale] & 0xffffff) != 0x0000c6)
                throw new Exception("The queue did not follow the new song.");
        }
        if (view == "audio") {
            int name = pixels[(21*width+83)*scale] & 0xffffff;
            int arrow = pixels[(22*width+200)*scale] & 0xffffff;
            if (name != 0x00ff00 || arrow != 0xd4a80c) throw new Exception("Misaligned EQ player selector.");
        }
        if (view == "player" || view == "normal" || view == "triple" || view == "off" || view == "variable") {
            for (int y = 24; y < 36; y++)
            for (int x = 109; x <= 265; x++)
                if ((x < 112 || x >= 262) && (pixels[(y*width+x)*scale] & 0xffffff) != 0)
                    throw new Exception("Song text crossed the inset in " + view);
        }
        if (view == "player" || view == "normal" || view == "triple") {
            int title = pixels[(27*width+113)*scale] & 0xffffff;
            int button = pixels[(88*width+16)*scale] & 0xffffff;
            if (title != 0x00e200 || button != 0xadb5c6) throw new Exception("Misaligned song title or transport.");
        }
    }

    public static IntPtr Find(int pid, string pattern) {
        var found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr w, IntPtr unused) {
            int id;
            GetWindowThreadProcessId(w, out id);
            if (id != pid || !IsWindowVisible(w)) return true;
            var title = new StringBuilder(512);
            GetWindowText(w, title, 512);
            if (!title.ToString().Contains(pattern)) return true;
            found = w;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}
"@

$work = Join-Path ([IO.Path]::GetTempPath()) ('HassAmp-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$previous = $env:HASSAMP_PROFILE
$env:HASSAMP_PROFILE = $work
$process = $null
$server = Start-Job -ArgumentList $work -ScriptBlock {
    param($folder)
    $ErrorActionPreference = 'Stop'
    function Send-Frame($message) {
        $data = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $message -Depth 7 -Compress))
        $socket.SendAsync([ArraySegment[byte]]::new($data),'Text',$true,[Threading.CancellationToken]::None).Wait()
    }
    function Read-Frame {
        $data = [byte[]]::new(4096)
        $read = $socket.ReceiveAsync([ArraySegment[byte]]::new($data),[Threading.CancellationToken]::None).Result
        [Text.Encoding]::UTF8.GetString($data,0,$read.Count) | ConvertFrom-Json
    }
    function Start-Visualizer {
        if ($request.QueryString['player'] -ne 'study-queue' -or $request.Cookies['ingress_session'].Value -ne 'fixture' -or
            $request.Headers['Authorization']) { throw 'Wrong player or credentials on waveform connection.' }
        Send-Frame @{type='stream/start'}
        $ping = Read-Frame
        if ($ping.type -ne 'client/time') { throw 'Expected a clock request.' }
        $now = [Environment]::TickCount64 * 1000 + 90000000
        Send-Frame @{type='server/time';payload=@{client_transmitted=$ping.payload.client_transmitted;server_transmitted=$now}}
        [IO.File]::AppendAllText((Join-Path $folder 'requests'), 'waveform study-queue' + [Environment]::NewLine)
        # A known chord on a different server clock, with timed frames like the relay's lookahead.
        $frame = [byte[]]::new(1033)
        $frame[0] = 22
        for ($i=0; $i -lt 1024; $i++) {
            $phase = 2 * [Math]::PI * $i / 1024
            $frame[9+$i] = 128 + 36*[Math]::Sin(3*$phase) + 24*[Math]::Sin(9*$phase) + 11*[Math]::Sin(45*$phase)
        }
        $script:feed = @{Socket=$socket; Frame=$frame; Time=$now}
    }
    function Send-Audio {
        if (!$script:feed) { return }
        $end = [Environment]::TickCount64 * 1000 + 91000000
        try {
            while ($script:feed.Time -lt $end) {
                $stamp = [Net.IPAddress]::HostToNetworkOrder([long]$script:feed.Time)
                [BitConverter]::GetBytes($stamp).CopyTo($script:feed.Frame,1)
                $script:feed.Socket.SendAsync([ArraySegment[byte]]::new($script:feed.Frame),'Binary',$true,[Threading.CancellationToken]::None).Wait()
                $script:feed.Time += 24000
            }
        } catch { $script:feed.Socket.Dispose(); $script:feed = $null }
    }
    function Get-StudyState {
        return @{entity_id='media_player.study'; state=$playing; attributes=@{
            friendly_name='Study'; supported_features=6815743; app_id='music_assistant'; active_queue='study-queue'; source="Music";source_list=@("Music","TV");sound_mode="Stereo";sound_mode_list=@("Stereo","Surround"); media_title=$track;media_content_id="track:$track"; media_artist='The Prodigy'
            media_position=$position; media_duration=330; volume_level=0.5; is_volume_muted=$false
        }}
    }
    function Send-Playback {
        if (!$script:events) { return }
        $socket = $script:events
        $patch = @{s=$playing; a=@{media_title=$track; media_content_id="track:$track"; media_position=$position}}
        Send-Frame @{type='event';id=1;event=@{c=@{'media_player.study'=@{'+'=$patch}}}}
    }
    function Open-Session {
        Send-Frame @{type='auth_required'}
        if ((Read-Frame).access_token -ne 'test-only') { throw 'Wrong WebSocket token' }
        Send-Frame @{type='auth_ok'}
        $query = Read-Frame
        if ($query.type -eq 'subscribe_entities') {
            if ($query.entity_ids.Count -ne 1) { throw 'Subscribe to only one player.' }
            $id = $query.entity_ids[0]
            if ($script:events) { $script:events.Dispose() }
            $script:events = $socket
            if ($id -eq 'media_player.study') { $initial = Get-StudyState }
            elseif ($id -eq 'media_player.kitchen') { $initial = @{state='off';attributes=@{friendly_name='Kitchen';supported_features=128;source='Music Assistant Queue'}} }
            else { throw 'Unexpected subscription' }
            [IO.File]::AppendAllText((Join-Path $folder 'requests'), "subscribe $id" + [Environment]::NewLine)
            Send-Frame @{type='result';id=1;success=$true}
            Send-Frame @{type='event';id=1;event=@{a=@{$id=@{s=$initial.state;a=$initial.attributes}}}}
            return
        }
        if ($query.type -eq 'get_panels') {
            Send-Frame @{type='result';id=1;success=$true;result=@{ma=@{config=@{addon='abc123_music_assistant_beta'}}}}
            if ((Read-Frame).type -ne 'supervisor/ingress/info') { throw 'Missing ingress info.' }
            Send-Frame @{type='result';id=2;success=$true;result=@{ingress_url='/api/hassio_ingress/fixture'}}
            if ((Read-Frame).type -ne 'supervisor/ingress/session') { throw 'Missing ingress session.' }
            Send-Frame @{type='result';id=3;success=$true;result=@{session='fixture'}}
            return
        }
        if ($query.entity_id -ne 'media_player.study') { throw 'Wrong library player' }
        [IO.File]::AppendAllText((Join-Path $folder 'requests'), $query.type + ' ' + $query.media_content_id + [Environment]::NewLine)
        $tracks = @('Breathe','Firestarter','Diesel Power','Narayan','Fuel My Fire') | ForEach-Object {
            @{title=$_;media_content_id="track:$_";media_content_type='music';media_class='track';can_play=$true;can_expand=$false}
        }
        if ($query.type -eq 'media_player/search_media') {
            $result = @{result=@($tracks[1])}
        } elseif ($query.media_content_id) {
            $result = @{title='The Fat of the Land';children=@($tracks)}
        } else {
            $result = @{title='Music';children=@(
                @{title='The Fat of the Land';media_content_id='album1';media_content_type='album';media_class='album';can_play=$true;can_expand=$true}
                @{title='Music for the Jilted Generation';media_content_id='album2';media_content_type='album';can_play=$true;can_expand=$true}
            ) + $tracks}
        }
        Send-Frame @{type='result';id=1;success=$true;result=$result}
    }

    $listener = [Net.HttpListener]::new()
    $address = 'http://127.0.0.1:' + (Get-Random -Minimum 30000 -Maximum 60000) + '/'
    $listener.Prefixes.Add($address)
    $listener.Start()
    $playing = 'playing'
    $track = 'Breathe'
    $position = 243
    $autoplay = $true
    $advance = Join-Path $folder 'playback'
    [IO.File]::WriteAllText((Join-Path $folder 'url'), $address)
    try {
        while ($true) {
            Send-Audio
            $pending = $listener.GetContextAsync()
            while (!$pending.Wait(150)) {
                Send-Audio
                $drop = Join-Path $folder 'disconnect'
                if (Test-Path $drop) {
                    Remove-Item -LiteralPath $drop
                    $script:events.Abort()
                    $script:events.Dispose()
                    $script:events = $null
                }
                if (Test-Path $advance) {
                    $track = [IO.File]::ReadAllText($advance)
                    Remove-Item -LiteralPath $advance
                    Send-Playback
                }
                if (Test-Path (Join-Path $folder 'stop')) { return }
            }
            $context = $pending.Result
            $request = $context.Request
            $response = $context.Response
            try {
                if ($request.IsWebSocketRequest) {
                    $socket = $context.AcceptWebSocketAsync([NullString]::Value).Result.WebSocket
                    if ($request.Url.AbsolutePath -eq '/api/hassio_ingress/fixture/milkdrop_visualizer') {
                        if ($script:feed) { $script:feed.Socket.Dispose() }
                        Start-Visualizer
                    } else {
                        try { Open-Session } finally { if ($socket -ne $script:events) { $socket.Dispose() } }
                    }
                    continue
                }
                if ($request.Url.AbsolutePath -eq '/api/hassio_ingress/fixture/api') {
                    $command = [IO.StreamReader]::new($request.InputStream).ReadToEnd() | ConvertFrom-Json
                    if ($command.command -in 'players/get','config/players/dsp/get','config/players/dsp/save') {
                        if ($command.args.player_id -ne 'study-queue' -or $request.Cookies['ingress_session'].Value -ne 'fixture' -or
                            $request.Headers['Authorization']) { throw 'Unexpected DSP player or credentials.' }
                        if (!(Test-Path (Join-Path $folder 'dsp'))) { $response.StatusCode=404; continue }
                        if (!$dsp) { $dsp = @{enabled=$false;filters=@(@{type='gain';enabled=$true;gain=0.0})} }
                        if ($command.command -eq 'config/players/dsp/save') {
                            $dsp = $command.args.config
                            $curve = $dsp.filters[1].bands
                            $message = "DSP $($dsp.enabled) $($curve.Count) $($curve[0].gain) $($curve[9].gain)"
                            [IO.File]::AppendAllText((Join-Path $folder 'requests'), $message + [Environment]::NewLine)
                        }
                        $data = if ($command.command -eq 'players/get') {
                            @{player_id='study-queue';type='player';enabled=$true;available=$true;group_members=@()}
                        } else { $dsp }
                        $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $data -Depth 9 -Compress))
                        $response.ContentType = 'application/json'
                        $response.OutputStream.Write($bytes,0,$bytes.Length)
                        continue
                    }
                    if ($command.args.queue_id -ne 'study-queue' -or $request.Cookies['ingress_session'].Value -ne 'fixture' -or
                        $request.Headers['Authorization']) { throw 'Unexpected queue or Music Assistant credentials.' }
                    if ($command.command -eq 'player_queues/autoplay') {
                        $autoplay = $command.args.autoplay_enabled
                        [IO.File]::AppendAllText((Join-Path $folder 'requests'), "autoplay $autoplay" + [Environment]::NewLine)
                    } elseif ($command.command -notin 'player_queues/get','player_queues/items','player_queues/play_index','player_queues/delete_item') { throw 'Unexpected Music Assistant command.' }
                    $index = if ($track -eq 'Narayan') { 3 } else { 1 }
                    $format = if ($track -eq 'Narayan') { @{content_type='flac';bit_rate=0;sample_rate=48000;channels=2} }
                        else { @{bit_rate=199;sample_rate=44100;channels=2} }
                    $queue = @{queue_id='study-queue';active=$true;autoplay_enabled=$autoplay;current_index=$index;items=4;current_item=@{
                        queue_item_id="q$($index+1)";media_item=@{uri="track:$track"};added_by_autoplay=$false
                        streamdetails=@{audio_format=$format}
                    }}
                    if ($command.command -eq 'player_queues/items') {
                        $queue = @(
                            @{queue_item_id='q1';name='The Prodigy - Firestarter';duration=282;media_item=@{uri='track:Firestarter'}}
                            @{queue_item_id='q2';name='The Prodigy - Breathe';duration=330;media_item=@{uri='track:Breathe'}}
                            @{queue_item_id='q3';name='The Prodigy - Breathe';duration=330;media_item=@{uri='track:Breathe'}}
                            @{queue_item_id='q4';name='The Prodigy - Narayan';duration=545;media_item=@{uri='track:Narayan'};added_by_autoplay=$true}
                        )
                    }
                    [IO.File]::AppendAllText((Join-Path $folder 'requests'), $command.command + ' ' + $command.args.index + ' ' + $command.args.item_id_or_index + [Environment]::NewLine)
                    $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $queue -Depth 6 -Compress))
                    $response.ContentType = 'application/json'
                    $response.OutputStream.Write($bytes,0,$bytes.Length)
                    continue
                }
                if ($request.Headers['Authorization'] -ne 'Bearer test-only') {
                    $response.StatusCode = 401
                    continue
                }
                $path = $request.Url.AbsolutePath
                $study = Get-StudyState
                if ($path -eq '/api/states') {
                    $body = @($study, @{entity_id='light.lamp'; state='on'})
                    foreach ($name in 'Bedroom','Denon AVR','Dining room','Front door','Front gate','Guest room','Hall','Kitchen','Lounge','Office','TV') {
                        $id = $name.ToLowerInvariant().Replace(' ', '_')
                        $availability = switch ($id) {
                            'front_door' { 'unavailable' }
                            'front_gate' { 'unknown' }
                            'denon_avr' { 'off' }
                            default { 'idle' }
                        }
                        $body += @{entity_id="media_player.$id"; state=$availability; attributes=@{friendly_name=$name}}
                    }
                } elseif ($path -eq '/api/states/media_player.study') {
                    [IO.File]::AppendAllText((Join-Path $folder 'requests'), "read study" + [Environment]::NewLine)
                    $body = $study
                } elseif ($path -eq '/api/states/media_player.kitchen') {
                    $body = @{entity_id='media_player.kitchen';state='off';attributes=@{friendly_name='Kitchen';supported_features=128;source='Music Assistant Queue'}}
                } elseif ($path.StartsWith('/api/services/media_player/')) {
                    $json = [IO.StreamReader]::new($request.InputStream).ReadToEnd()
                    if (($json | ConvertFrom-Json).entity_id -ne 'media_player.study') { throw 'Wrong player.' }
                    if ($path.EndsWith('/play_media') -and ($json | ConvertFrom-Json).enqueue -eq 'play') {
                        $selection = $json | ConvertFrom-Json
                        if ($selection.enqueue -ne 'play') { throw 'Missing explicit play action.' }
                        $track = $selection.media_content_id.Substring(6)
                        $position = 74
                    }
                    if ($path.EndsWith('/media_seek') -and ($json | ConvertFrom-Json).seek_position -eq 0) { $position = 0 }
                    if ($path.EndsWith('/media_pause')) { $playing = 'paused' }
                    if ($path.EndsWith('/media_play')) { $playing = 'playing' }
                    Send-Playback
                    [IO.File]::AppendAllText((Join-Path $folder 'requests'), "$path $json" + [Environment]::NewLine)
                    $body = @()
                } else {
                    $response.StatusCode = 404
                    continue
                }
                $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $body -Depth 5 -Compress))
                $response.ContentType = 'application/json'
                $response.OutputStream.Write($bytes,0,$bytes.Length)
            } finally { if (!$request.IsWebSocketRequest) { $response.Close() } }
        }
    } finally {
        if ($script:feed) { $script:feed.Socket.Dispose() }
        if ($script:events) { $script:events.Dispose() }
        $listener.Close()
    }
}

function Wait-For([scriptblock]$Condition, [string]$Description, [int]$Attempts = 65) {
    for ($i=0; $i -lt $Attempts; $i++) {
        if ($process -and $process.HasExited) { throw "HassAmp exited with $($process.ExitCode)." }
        if ($server.State -ne 'Running') { Receive-Job $server; throw 'Test server exited' }
        $result = & $Condition
        if ($result) { return $result }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for $Description."
}
function Wait-Window([string]$Title) {
    $found = Wait-For { $h = [TestWindow]::Find($process.Id,$Title); if ($h -ne [IntPtr]::Zero) { $h } } $Title
    Start-Sleep -Milliseconds 140
    return $found
}
function Wait-Request([string]$Pattern) {
    $log = Join-Path $work 'requests'
    [void](Wait-For { (Test-Path $log) -and ([IO.File]::ReadAllText($log) -match $Pattern) } $Pattern)
}
function Get-Box($Window) {
    $bounds = [int[]]::new(4)
    if (![TestWindow]::GetWindowRect($Window, $bounds)) { throw 'Window no longer exists.' }
    return $bounds
}
function Check-Size($Window, $Width, $Height) {
    $b = Get-Box $Window
    if ($b[2]-$b[0] -ne $Width -or $b[3]-$b[1] -ne $Height) { throw "Expected $Width x $Height, got $b." }
}
function Test-Format($Image, [int]$Scale, [string]$Rate, [string]$Frequency) {
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot '../src/HassAmp/Assets/base-2.91.wsz'))
    $stream = $archive.GetEntry('TEXT.BMP').Open()
    try {
        $glyphs = [Drawing.Bitmap]::FromStream($stream)
        foreach ($field in @(@(111,$Rate),@(156,$Frequency))) {
            $left,$text = $field
            foreach ($char in $text.ToCharArray()) {
                $top = if ([char]::IsDigit($char)) { 6 } else { 0 }
                $column = if ($top) { [int]$char - 48 } else { [int]$char - 65 }
                foreach ($y in 0..5) {
                    foreach ($x in 0..3) {
                        $a = $glyphs.GetPixel($column*5+$x, $top+$y)
                        $b = $Image.GetPixel(($left+$x)*$Scale,(43+$y)*$Scale)
                        if ($a.ToArgb() -ne $b.ToArgb()) { throw "Incorrect audio format. Expected $text at $left." }
                    }
                }
                $left += 5
            }
        }
    } finally {
        if ($glyphs) { $glyphs.Dispose() }
        $stream.Dispose()
        $archive.Dispose()
    }
}
function Test-PlayerTitle($Image, [int]$Scale, [bool]$Shade) {
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot '../src/HassAmp/Assets/base-2.91.wsz'))
    $stream = $archive.GetEntry('TITLEBAR.BMP').Open()
    $data = [IO.MemoryStream]::new()
    try {
        $stream.CopyTo($data)
        $data.Position = 0
        $original = [Drawing.Bitmap]::FromStream($data)
        $left = if ($Shade) { 20 } else { 114 }
        $inactive = $Image.GetPixel(($left+1)*$Scale,5*$Scale).R -lt 240
        $alternate = if ($inactive) { 77 } else { 62 }
        $ampX = if ($Shade) { 65 } else { 163 }
        $ampY = if ($Shade) { if ($inactive) { 47 } else { 34 } } elseif ($inactive) { 20 } else { 5 }
        foreach ($part in @(@(0,6,167,$alternate),@(7,6,$ampX,$ampY),@(14,5,233,$alternate),@(20,5,233,$alternate),@(26,21,$ampX,$ampY))) {
            $offset,$width,$sx,$sy = $part
            for ($y=0; $y -lt 6; $y++) {
                for ($x=0; $x -lt $width; $x++) {
                    $expected = $original.GetPixel($sx+$x,$sy+$y)
                    $actual = $Image.GetPixel(($left+$offset+$x)*$Scale,(5+$y)*$Scale)
                    if ($actual.ToArgb() -ne $expected.ToArgb()) { throw "Changed title pixel at $sx+$x, $sy+$y." }
                }
            }
        }
    } finally {
        if ($original) { $original.Dispose() }
        $data.Dispose()
        $stream.Dispose()
        $archive.Dispose()
    }
}
function Test-PlaylistFooter($Image, [int]$Scale) {
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot '../src/HassAmp/Assets/base-2.91.wsz'))
    $stream = $archive.GetEntry('PLEDIT.BMP').Open()
    $data = [IO.MemoryStream]::new()
    try {
        $stream.CopyTo($data)
        $data.Position = 0
        $original = [Drawing.Bitmap]::FromStream($data)
        $top = $Image.Height - 38 * $Scale
        $extra = $Image.Width / $Scale - 275
        # The clock and status text are drawn at runtime. Check every other pixel
        # of the original left and right strips including the miniature transport.
        for ($y=0; $y -lt 38; $y++) {
            for ($x=0; $x -lt 275; $x++) {
                if ($x -ge 132 -and $x -lt 222 -and $y -ge 10 -and $y -lt 16) { continue }
                if ($x -ge 192 -and $x -lt 221 -and $y -ge 23 -and $y -lt 29) { continue }
                $sx = $dx = $x
                if ($x -ge 125) { $sx++; $dx += $extra }
                $a = $original.GetPixel($sx,72+$y)
                $b = $Image.GetPixel(($dx*$Scale),($top+$y*$Scale))
                if ($a.ToArgb() -ne $b.ToArgb()) { throw "Playlist artwork changed at $x,$y." }
            }
        }
    } finally {
        if ($original) { $original.Dispose() }
        $data.Dispose()
        $stream.Dispose()
        $archive.Dispose()
    }
}
function Save-View($Window, $Name) {
    if ($CaptureDirectory) { [void][IO.Directory]::CreateDirectory($CaptureDirectory) }
    if ($Name -ne 'menu') { Start-Sleep -Milliseconds 120 }
    $b = Get-Box @($Window)[0]
    $last = Get-Box @($Window)[-1]
    $image = [Drawing.Bitmap]::new(($b[2]-$b[0]),($last[3]-$b[1]))
    $graphics = [Drawing.Graphics]::FromImage($image)
    $dc = $graphics.GetHdc()
    try {
        foreach ($panel in $Window) {
            $rect = Get-Box $panel
            [void][TestWindow]::SetViewportOrgEx($dc,0,($rect[1]-$b[1]),[IntPtr]::Zero)
            [void][TestWindow]::PrintWindow($panel, $dc, 0)
        }
    }
    finally { $graphics.ReleaseHdc($dc); $graphics.Dispose() }
    try {
        if ($CaptureDirectory) { $image.Save((Join-Path $CaptureDirectory "$Name.png"), [Drawing.Imaging.ImageFormat]::Png) }
        if ($Name -notlike 'about*' -and $Name -notin 'menu','jump','presets','visualmenu','settings','settings1','settings1selected','triplesettings','forget','skins','playback','connection','plsettings') {
            $rect = [Drawing.Rectangle]::new(0,0,$image.Width,$image.Height)
            $bits = $image.LockBits($rect, [Drawing.Imaging.ImageLockMode]::ReadOnly, $image.PixelFormat)
            $pixels = [int[]]::new($image.Width * $image.Height)
            try { [Runtime.InteropServices.Marshal]::Copy($bits.Scan0,$pixels,0,$pixels.Length) }
            finally { $image.UnlockBits($bits) }
            $scale = if ($Name -like "wide*") { 2 } else { $image.Width / 275 }
            [TestWindow]::CheckPixels($pixels, $image.Width, $scale, $Name)
            if ($Name -in 'library','wide','normallibrary','triplelibrary') {
                Test-PlaylistFooter $image $scale
            }
            if ($Name -in 'normal','player','triple') { Test-Format $image $scale '199' '44' }
            if ($Name -eq 'variable') { Test-Format $image $scale 'VBR' '48' }
            if ($Name -in 'normal','player','triple','shade','stack') {
                Test-PlayerTitle $image $scale ($Name -eq 'shade')
            }
        }
    } finally { $image.Dispose() }
}
function Get-ChildControl($Window,[long]$X,[long]$Y) {
    $child = [TestWindow]::ChildWindowFromPointEx($Window,(($Y*2 -shl 32) + $X*2),1)
    if ($child -eq $Window -or $child -eq [IntPtr]::Zero) { throw "No control at $X $Y" }
    return $child
}
function Set-Field($Window,$X,$Y,$Value) {
    $child = Get-ChildControl $Window $X $Y
    [void][TestWindow]::SendMessage($child,12,0,$Value)
}
function Invoke-Button($Window,$X,$Y) {
    $child = Get-ChildControl $Window $X $Y
    [void][TestWindow]::PostMessage($child,0xf5,0,0)
    Start-Sleep -Milliseconds 160
}
function Invoke-Preference([int]$x, [int]$y, [switch]$Select) {
    [TestWindow]::ClickPreference($prefs,$x,$y,!$Select)
    Start-Sleep -Milliseconds 240
    if ($x -eq 62 -and $y -eq 300 -and [TestWindow]::IsWindowVisible($prefs)) { throw 'Close button did not close Preferences' }
}
function Resize-Library([int]$fromX,[int]$fromY,[int]$toX,[int]$toY) {
    $start = ($fromY * 2 -shl 16) + $fromX * 2
    $end = ($toY * 2 -shl 16) + $toX * 2
    [void][TestWindow]::PostMessage($pl,0x201,1,$start)
    [void][TestWindow]::PostMessage($pl,0x200,1,$end)
    [void][TestWindow]::PostMessage($pl,0x202,0,$end)
    Start-Sleep -Milliseconds 200
}
function Open-SkinMenu($Window, $X, $Y) {
    # A popup closes when another window takes focus. Look it up just before clicking it.
    Invoke-Skin $Window $X $Y
    $popup = [TestWindow]::Find($process.Id,'HassAmp Menu')
    if ($popup -eq [IntPtr]::Zero) {
        Invoke-Skin $Window $X $Y
        return Wait-Window 'HassAmp Menu'
    }
    return $popup
}
function Invoke-Skin($Window,$X,$Y,[switch]$Double) {
    $point = (($Y*2 -shl 16) + $X*2)
    [void][TestWindow]::PostMessage($Window,0x200,0,$point)
    [void][TestWindow]::PostMessage($Window,0x201,1,$point)
    [void][TestWindow]::PostMessage($Window,0x202,0,$point)
    if ($Double) {
        [void][TestWindow]::PostMessage($Window,0x203,1,$point)
        [void][TestWindow]::PostMessage($Window,0x202,0,$point)
    }
    Start-Sleep -Milliseconds 150
}

$dpi = [TestWindow]::SetThreadDpiAwarenessContext([IntPtr](-4))
try {
    $url = Join-Path $work 'url'
    [void](Wait-For { Test-Path $url } 'test server')
    $process = Start-Process -FilePath $AppPath -PassThru -WindowStyle Hidden
    $setup = Wait-Window 'HassAmp Connection'
    Save-View $setup setup
    Invoke-Button $setup 190 166
    Save-View $setup missingtoken
    Set-Field $setup 40 48 ([IO.File]::ReadAllText($url))
    Set-Field $setup 40 88 'test-only'
    Invoke-Button $setup 190 166
    $picker = Wait-Window 'HassAmp Players'
    $list = Get-ChildControl $picker 40 50
    [void](Wait-For { [TestWindow]::SendMessage($list,0x18b,0,$null).ToInt32() -eq 12 } 'player discovery')
    Save-View $picker picker
    $scroll = Get-ChildControl $picker 250 50
    [void][TestWindow]::PostMessage($scroll,0x201,1,((16 -shl 16) + 10))
    [void][TestWindow]::PostMessage($scroll,0x200,1,((160 -shl 16) + 10))
    [void][TestWindow]::PostMessage($scroll,0x202,0,((160 -shl 16) + 10))
    [void](Wait-For { [TestWindow]::SendMessage($list,0x18e,0,$null).ToInt32() -eq 6 } 'scrollbar drag')
    Save-View $picker pickerBottom
    [void][TestWindow]::PostMessage($list,0x20a,(120 -shl 16),0)
    [void](Wait-For { [TestWindow]::SendMessage($list,0x18e,0,$null).ToInt32() -lt 6 } 'mouse wheel')
    Invoke-Skin $scroll 5 1
    [void](Wait-For { [TestWindow]::SendMessage($list,0x18e,0,$null).ToInt32() -eq 0 } 'scrollbar page up')
    $field = Get-ChildControl $picker 65 30
    [void][TestWindow]::PostMessage($field,0x100,40,0)
    [void](Wait-For { [TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -eq 1 } 'arrow selection')
    [void][TestWindow]::PostMessage($field,0x100,34,0)
    [void](Wait-For { [TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -eq 7 } 'page down')
    if ([TestWindow]::SendMessage($list,0x18e,0,$null).ToInt32() -lt 2) { throw 'Keyboard selection is offscreen.' }
    [void][TestWindow]::PostMessage($field,0x100,33,0)
    [void](Wait-For { [TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -eq 1 } 'page up')
    Set-Field $picker 65 30 'no results'
    Set-Field $picker 65 30 ''
    if ([TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -ne 1) { throw 'Filter lost selection.' }
    Set-Field $picker 65 30 'study'
    Save-View $picker pickerFiltered
    if ((Get-ChildControl $picker 250 50) -ne $list) { throw 'Filtered player list kept a scrollbar.' }
    Invoke-Skin $list 25 6
    Set-Field $picker 65 30 ''
    if ([TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -ne 10) { throw 'Explicit selection lost on clearing the filter.' }
    $available = Get-ChildControl $picker 158 145
    Set-Field $picker 65 30 'front'
    [void][TestWindow]::PostMessage($available,0x100,32,0)
    [void][TestWindow]::PostMessage($available,0x101,32,0)
    Save-View $picker pickerNoMatches
    if ([TestWindow]::SendMessage($list,0x18b,0,$null).ToInt32() -ne 0) { throw 'Unavailable players were not hidden.' }
    Set-Field $picker 65 30 ''
    if ([TestWindow]::SendMessage($list,0x18b,0,$null).ToInt32() -ne 10) { throw 'Missing idle or powered off players.' }
    if ([TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -ne 8) { throw 'Lost selection after availability filter.' }
    Save-View $picker pickerAvailable
    Write-Host 'Verified picker scrolling, keyboard selection, filtering and availability'
    Invoke-Button $picker 200 166
    $main = Wait-Window 'Breathe'
    Check-Size $main 550 232
    $corner = 0
    if ([TestWindow]::DwmGetWindowAttribute($main,33,[ref]$corner,4) -eq 0 -and $corner -ne 1) { throw 'Rounded corners' }
    Wait-Request 'waveform study-queue'
    Start-Sleep -Milliseconds 350
    Save-View $main player
    [void][TestWindow]::PostMessage($main,0x201,1,((60 -shl 16) + 224))
    [void][TestWindow]::PostMessage($main,0x200,1,((60 -shl 16) + 510))
    [void][TestWindow]::PostMessage($main,0x202,0,((60 -shl 16) + 510))
    Start-Sleep -Milliseconds 180
    Save-View $main dragged
    $menu = Open-SkinMenu $main 10 7
    $menuBounds = Get-Box $menu
    Invoke-Skin $menu 44 ([int](($menuBounds[3] - $menuBounds[1]) * 0.45))
    $about = Wait-Window 'About HassAmp'
    Save-View $about about
    if ($CaptureDirectory) {
        Start-Sleep -Milliseconds 200
        Save-View $about aboutFrame
    }
    $bounds = Get-Box $about
    $scale = ($bounds[2] - $bounds[0]) / 474.0
    $versionLine = Get-ChildControl $about (118*$scale) (177*$scale)
    $text = [Text.StringBuilder]::new(64)
    [void][TestWindow]::ReadText($versionLine, 0xD, $text.Capacity, $text)
    $version = (Get-Item -LiteralPath $AppPath).VersionInfo.FileVersionRaw.ToString(3)
    if ($text.ToString() -ne "v$version (x64)") { throw "About does not match the executable version $version." }
    foreach ($tab in 1,2,3,0) {
        Invoke-Button $about ((34+56.5*$tab)*$scale) (19*$scale)
        Save-View $about "about$tab"
    }
    [void][TestWindow]::PostMessage($about,0x100,27,0)
    [void](Wait-For { ![TestWindow]::IsWindowVisible($about) } 'Escape to close About')
    Write-Host "Verified About HassAmp $version"

    # A restored player can receive a final paint while Windows closes the active playlist.
    foreach ($playlistOpen in $false, $true) {
        if ($playlistOpen) {
            Invoke-Skin $main 251 62
            $pl = Wait-Window 'HassAmp Playlist'
            $b = Get-Box $main
            [void][TestWindow]::PostMessage($pl,0x231,0,0)
            [void][TestWindow]::SetWindowPos($pl,[IntPtr]::Zero,($b[2]+6),$b[1],0,0,21)
            [void][TestWindow]::PostMessage($pl,0x232,0,0)
            [void](Wait-For { (Get-Box $pl)[0] -eq (Get-Box $main)[2] } 'right dock before restart')
        }
        [void][TestWindow]::PostMessage($main,0x10,0,0)
        if (!$process.WaitForExit(3000) -or $process.ExitCode) { throw "Failed to exit during playback (playlist open = $playlistOpen)." }
        $process = Start-Process -FilePath $AppPath -PassThru -WindowStyle Hidden
        $main = Wait-Window 'Breathe'
    }
    $pl = Wait-Window 'HassAmp Playlist'
    Check-Size $pl 550 406
    $b = Get-Box $main
    if ((Get-Box $pl)[0] -ne $b[2] -or (Get-Box $pl)[1] -ne $b[1]) { throw 'Did not restore side by side docking.' }
    [void][TestWindow]::PostMessage($pl,0x231,0,0)
    [void][TestWindow]::SetWindowPos($pl,[IntPtr]::Zero,($b[0]+7),$b[3],0,0,21)
    [void][TestWindow]::PostMessage($pl,0x232,0,0)
    [void](Wait-For { (Get-Box $pl)[0] -eq $b[0] } 'docking below the player')
    Invoke-Skin $main 251 62
    Write-Host 'Verified right dock, close and restore during playback'

    Invoke-Skin $main 14 26
    $prefs = Wait-Window 'HassAmp Preferences'
    Save-View $prefs settings
    Invoke-Preference 202 160
    Invoke-Preference 62 300
    Check-Size $main 275 116
    Save-View $main normal
    Invoke-Skin $main 126 31
    $pl = Wait-Window 'HassAmp Playlist'
    Wait-Request 'media_player/browse_media'
    Start-Sleep -Milliseconds 300
    Save-View $pl normallibrary
    Invoke-Skin $main 126 31
    [void][TestWindow]::PostMessage($main,0x201,1,((26 -shl 16) + 14))
    [void][TestWindow]::PostMessage($main,0x202,0,((26 -shl 16) + 14))
    $prefs = Wait-Window 'HassAmp Preferences'
    Save-View $prefs settings1
    Invoke-Preference 391 160
    Save-View $prefs settings1selected
    Invoke-Preference 62 300
    Check-Size $main 825 348
    Save-View $main triple
    Invoke-Skin $main 378 94
    $pl = Wait-Window 'HassAmp Playlist'
    Wait-Request 'media_player/browse_media'
    Start-Sleep -Milliseconds 300
    Save-View $pl triplelibrary
    Invoke-Skin $main 378 94
    Invoke-Skin $main 21 39
    $prefs = Wait-Window 'HassAmp Preferences'
    Save-View $prefs triplesettings
    Invoke-Preference 298 160
    Invoke-Preference 62 300
    Check-Size $main 550 232
    Write-Host 'Connected, selected player and verified square 1x, 2x and 3x skins'
    foreach ($key in 90,86,66) {
        [void][TestWindow]::PostMessage($main,0x100,$key,0)
        [void][TestWindow]::PostMessage($main,0x101,$key,0)
    }
    Wait-Request 'media_previous_track'
    Wait-Request 'media_stop'
    Wait-Request 'media_next_track'
    Invoke-Skin $main 70 97
    Wait-Request 'media_pause'
    Save-View $main paused
    Invoke-Skin $main 50 97
    Wait-Request 'media_play '
    [void][TestWindow]::PostMessage($main,0x204,2,((106 -shl 16)+90))
    [void][TestWindow]::PostMessage($main,0x205,0,((106 -shl 16)+90))
    $visualMenu = Wait-Window 'HassAmp Menu'
    Save-View $visualMenu visualmenu
    Invoke-Skin $visualMenu 35 9
    Invoke-Skin $main 141 62
    Invoke-Skin $main 190 75
    if ([IO.File]::ReadAllText((Join-Path $work 'requests')) -match '/(volume_set|media_seek) ') {
        throw 'Grabbing a slider without moving it sent a command.'
    }
    Invoke-Skin $main 150 62
    Wait-Request 'volume_set'
    Invoke-Skin $main 160 75
    Wait-Request 'media_seek'
    Invoke-Skin $main 185 95
    Wait-Request 'shuffle_set'
    Invoke-Skin $main 225 95
    Wait-Request 'repeat_set'
    Invoke-Skin $main 258 7
    Check-Size $main 550 28
    Save-View $main shade
    Invoke-Skin $main 93 7
    Save-View $main shadeWave
    Invoke-Skin $main 93 7
    Invoke-Skin $main 93 7
    Invoke-Skin $main 258 7
    Check-Size $main 550 232
    Invoke-Skin $main 251 62
    $pl = Wait-Window 'HassAmp Playlist'
    Check-Size $pl 550 406
    Wait-Request 'media_player/browse_media'
    Start-Sleep -Milliseconds 200
    Save-View $pl library
    Invoke-Skin $pl 185 25
    Wait-Request 'player_queues/items'
    Save-View $pl queue
    Invoke-Skin $pl 166 178
    Invoke-Skin $pl 268 7
    $menu = Open-SkinMenu $main 10 7
    Invoke-Skin $menu 44 59
    $pl = Wait-Window 'HassAmp Playlist'
    [void](Wait-For { ([IO.File]::ReadAllLines((Join-Path $work 'requests')) -match 'player_queues/items').Count -ge 2 } 'opening queue with playlist closed')
    Start-Sleep -Milliseconds 160
    Save-View $pl directqueue
    Invoke-Skin $main 251 62
    Invoke-Skin $main 251 62
    $pl = Wait-Window 'HassAmp Playlist'
    Start-Sleep -Milliseconds 300
    Save-View $pl restoredqueue
    [void][TestWindow]::PostMessage($main,0x100,74,0)
    [void][TestWindow]::PostMessage($main,0x101,74,0)
    $jump = Wait-Window 'Jump to File'
    $bounds = Get-Box $jump
    $scale = ($bounds[2]-$bounds[0])/370.0
    $edit = Get-ChildControl $jump (20*$scale/2) (38*$scale/2)
    [void][TestWindow]::SendMessage($edit,12,0,'prodigy nar')
    Save-View $jump jump
    [void][TestWindow]::PostMessage($edit,0x100,13,0)
    Wait-Request 'player_queues/play_index q4'
    Write-Host 'Verified Jump to File filtering and queue selection'
    Resize-Library 268 195 268 79
    Check-Size $pl 550 174
    Wait-Request 'subscribe media_player.study'
    if ([IO.File]::ReadAllText((Join-Path $work 'requests')) -match 'read study') { throw 'Polled while subscribed.' }
    $started = [Environment]::TickCount64
    [IO.File]::WriteAllText((Join-Path $work 'playback'), 'Narayan')
    [void](Wait-Window 'Narayan')
    if ([Environment]::TickCount64 - $started -gt 1500) { throw 'Slow player update.' }
    Write-Host 'Verified immediate track change without polling'
    Save-View $pl following
    Save-View $main variable

    # Drop only the player subscription. The fallback should see Breathe before reconnecting.
    $requests = Join-Path $work 'requests'
    $connections = ([IO.File]::ReadAllLines($requests) -match 'subscribe media_player.study').Count
    [IO.File]::WriteAllText((Join-Path $work 'disconnect'), '')
    Wait-Request 'read study'
    [IO.File]::WriteAllText((Join-Path $work 'playback'), 'Breathe')
    [void](Wait-Window 'Breathe')
    [void](Wait-For { ([IO.File]::ReadAllLines($requests) -match 'subscribe media_player.study').Count -gt $connections } 'player reconnect' 130)
    Write-Host 'Verified fallback playback and automatic reconnection'
    Resize-Library 268 79 268 195
    Check-Size $pl 550 406
    Invoke-Skin $pl 50 50 -Double
    Wait-Request 'player_queues/play_index q3'
    Invoke-Skin $pl 203 190
    Save-View $pl remaining
    Invoke-Skin $pl 203 190
    $menu = Open-SkinMenu $pl 53 181
    Invoke-Skin $menu 14 63
    Wait-Request 'player_queues/delete_item  q3'
    Invoke-Skin $pl 166 178
    Save-View @($main,$pl) dock
    Invoke-Skin $main 225 63
    $eq = Wait-Window 'HassAmp Sound Controls'
    Save-View @($main,$eq,$pl) stack
    $before = Get-Box $main
    [void][TestWindow]::PostMessage($main,0x201,1,((10 -shl 16) + 60))
    [void][TestWindow]::PostMessage($main,0x200,1,((10 -shl 16) + 92))
    [void][TestWindow]::PostMessage($main,0x202,0,((10 -shl 16) + 60))
    Start-Sleep -Milliseconds 250
    $moved = Get-Box $main
    if ($moved[0] -eq $before[0] -and $moved[1] -eq $before[1]) { throw 'The player did not move.' }
    if ($moved[0] -ne (Get-Box $eq)[0] -or $moved[0] -ne (Get-Box $pl)[0]) { throw 'Group drag failed.' }
    # Windows can deliver extra moves while the player owns mouse capture.
    [void][TestWindow]::SetWindowPos($main,[IntPtr]::Zero,$before[0],$before[1],0,0,21)
    $b = Get-Box $main
    $top = (Get-Box $eq)[3]
    [void][TestWindow]::PostMessage($pl,0x231,0,0)
    [void][TestWindow]::SetWindowPos($pl,[IntPtr]::Zero,($b[2]+8),($b[1]+3),0,0,21)
    [void][TestWindow]::PostMessage($pl,0x232,0,0)
    [void](Wait-For { (Get-Box $pl)[0] -eq (Get-Box $main)[2] -and (Get-Box $pl)[1] -eq (Get-Box $main)[1] } 'snapping to the right')
    [void][TestWindow]::SetWindowPos($main,[IntPtr]::Zero,($b[0]+12),($b[1]+15),0,0,21)
    [void](Wait-For { (Get-Box $pl)[0] -eq $b[2]+12 -and (Get-Box $pl)[1] -eq $b[1]+15 } 'moving the right dock')
    [void][TestWindow]::SetWindowPos($main,[IntPtr]::Zero,$b[0],$b[1],0,0,21)
    Write-Host 'Verified side by side docking and group movement'
    [void][TestWindow]::PostMessage($pl,0x231,0,0)
    [void][TestWindow]::SetWindowPos($pl,[IntPtr]::Zero,($b[0]+70),$top,0,0,21)
    [void][TestWindow]::PostMessage($pl,0x232,0,0)
    Invoke-Skin $main 258 7
    if ((Get-Box $pl)[0] -ne $b[0] + 70) { throw 'Detached library did not stay in place.' }
    Invoke-Skin $main 258 7
    [void][TestWindow]::PostMessage($pl,0x231,0,0)
    [void][TestWindow]::SetWindowPos($pl,[IntPtr]::Zero,($b[0]+6),$top,0,0,21)
    [void][TestWindow]::PostMessage($pl,0x232,0,0)
    [void](Wait-For { (Get-Box $pl)[0] -eq $b[0] } 'snapping the library back into place')
    Invoke-Skin $main 225 63
    Invoke-Skin $pl 258 7
    Check-Size $pl 550 28
    Save-View $pl plshade
    Invoke-Skin $pl 258 7
    Invoke-Skin $pl 50 39 -Double
    Wait-Request 'browse_media album1'
    Save-View $pl album
    Invoke-Skin $pl 50 51
    Resize-Library 268 195 368 253
    Save-View $pl wide
    Invoke-Skin $pl 185 241
    Save-View $pl wideWave
    Invoke-Skin $pl 185 241
    Save-View $pl wideOff
    Invoke-Skin $pl 185 241
    Check-Size $pl 750 522
    Invoke-Skin $pl 358 7
    Check-Size $pl 750 28
    Invoke-Skin $pl 358 7
    Check-Size $pl 750 522
    Invoke-Skin $main 14 26
    $prefs = Wait-Window 'HassAmp Preferences'
    Invoke-Preference 67 71 -Select
    Save-View $prefs plsettings
    Invoke-Preference 62 300
    Save-View $pl widefolder
    Invoke-Skin $pl 242 250
    if ([IO.File]::ReadAllText((Join-Path $work 'requests')) -match '/play_media ') {
        throw 'Mini play started the highlighted library selection.'
    }
    $menu = Open-SkinMenu $pl 23 240
    Invoke-Skin $menu 14 45
    Wait-Request 'enqueue":"add"'
    Invoke-Skin $pl 50 51 -Double
    Wait-Request 'enqueue":"play"'
    Wait-Request 'seek_position":0\b'
    [void](Wait-Window 'Firestarter')
    Write-Host 'Verified live visualizer modes and restart of a bookmarked song'
    Invoke-Skin $pl 332 26
    Set-Field $pl 72 25 'fire'
    $query = Get-ChildControl $pl 72 25
    [void][TestWindow]::PostMessage($query,0x100,13,0)
    Wait-Request 'media_player/search_media'
    Save-View $pl widesearch
    [void][TestWindow]::PostMessage($pl,0x100,116,0)
    [void](Wait-For { ([IO.File]::ReadAllLines((Join-Path $work 'requests')) -match 'media_player/search_media').Count -ge 2 } 'refreshing the same search')
    Invoke-Skin $pl 368 7
    Invoke-Skin $main 251 62
    $pl = Wait-Window 'HassAmp Playlist'
    Check-Size $pl 750 522
    Resize-Library 373 80 273 80
    Check-Size $pl 550 522
    Resize-Library 80 259 80 201
    Check-Size $pl 550 406
    Write-Host 'Verified horizontal and vertical resizing, expanded controls, and saved library size'
    Write-Host 'Verified keyboard, transport, sliders, WindowShade, library, search, folders and playback'
    Invoke-Skin $main 225 63
    $eq = Wait-Window 'HassAmp Sound Controls'
    Save-View $eq audio
    Invoke-Skin $eq 202 24
    $picker = Wait-Window 'HassAmp Players'
    $list = Get-ChildControl $picker 40 50
    [void](Wait-For { [TestWindow]::SendMessage($list,0x188,0,$null).ToInt32() -eq 8 } 'remembered player and availability preference')
    if ([TestWindow]::SendMessage($list,0x18e,0,$null).ToInt32() -lt 3) { throw 'Current player is offscreen.' }
    Save-View $picker pickerSelected
    $available = Get-ChildControl $picker 158 145
    [void][TestWindow]::PostMessage($available,0x100,32,0)
    [void][TestWindow]::PostMessage($available,0x101,32,0)
    Start-Sleep -Milliseconds 160
    if ([TestWindow]::SendMessage($list,0x18b,0,$null).ToInt32() -ne 12) { throw 'Could not restore all players.' }
    Invoke-Button $picker 132 165
    Invoke-Skin $eq 258 7
    Check-Size $eq 550 28
    Save-View $eq eqshade
    Invoke-Skin $eq 86 6
    Wait-Request 'volume_level":0.25'
    Invoke-Skin $eq 258 7
    if ((Get-Box $eq)[1] -ne (Get-Box $main)[3] -or (Get-Box $pl)[1] -ne (Get-Box $eq)[3]) { throw 'Docking failed.' }
    Invoke-Skin $eq 27 43
    Wait-Request 'volume_level":1'
    Invoke-Skin $eq 55 24
    Wait-Request 'volume_mute'
    Write-Host 'Verified EQ player selection, volume, mute and WindowShade'
    $menu = Open-SkinMenu $eq 110 57
    Invoke-Skin $menu 34 25
    Wait-Request 'select_source'
    Write-Host 'Verified input selection'
    $menu = Open-SkinMenu $eq 240 24
    Invoke-Skin $menu 34 25
    Wait-Request 'select_sound_mode'
    Write-Host 'Verified sound mode selection'
    Invoke-Skin $main 248 7
    [void](Wait-For { [TestWindow]::IsIconic($main) } 'minimize')
    $duplicate = Start-Process -FilePath $AppPath -WindowStyle Hidden -PassThru
    if (!$duplicate.WaitForExit(8000) -or $duplicate.ExitCode) { throw 'Second launch did not exit cleanly.' }
    [void](Wait-For { ![TestWindow]::IsIconic($main) } 'second launch restoring player')
    [void](Wait-For { [TestWindow]::IsWindowVisible($pl) -and [TestWindow]::IsWindowVisible($eq) } 'restore')
    Invoke-Skin $eq 268 7
    [IO.File]::WriteAllText((Join-Path $work 'dsp'), 'available')
    Invoke-Skin $main 225 63
    $eq = Wait-Window 'HassAmp Sound Controls'
    Start-Sleep -Milliseconds 400
    Invoke-Skin $eq 26 24
    Wait-Request 'DSP True 10 0'
    $menu = Open-SkinMenu $eq 239 24
    Save-View $menu presets
    $rect = Get-Box $menu
    Invoke-Skin $menu 35 ([int](($rect[3]-$rect[1])*3/32))
    Wait-Request 'DSP True 10 4'
    Save-View $eq graphic
    Invoke-Skin $eq 52 24
    Invoke-Skin $main 14 50
    Check-Size $eq 275 116
    Invoke-Skin $main 7 25
    Check-Size $eq 550 232
    Save-View $eq graphicAfterZoom
    foreach ($preset in @(@(4,6,0),@(5,5,5),@(6,0,-5),@(7,6,-6))) {
        $menu = Open-SkinMenu $eq 239 24
        Invoke-Skin $menu 35 ([int](($rect[3]-$rect[1])*(2*$preset[0]+1)/32))
        Wait-Request "DSP True 10 $($preset[1]) $($preset[2])"
        Save-View $eq "preset$($preset[0])"
    }
    Invoke-Skin $eq 268 7
    Write-Host 'Verified graphic equalizer and preset changes'
    Invoke-Skin $pl 268 7
    $menu = Open-SkinMenu $main 10 7
    Save-View $menu menu
    $menuBounds = Get-Box $menu
    Invoke-Skin $menu 44 ([int](($menuBounds[3] - $menuBounds[1]) * 0.21))
    Wait-Request 'autoplay False'
    $menu = Open-SkinMenu $main 10 7
    Invoke-Skin $menu 44 26
    $prefs = Wait-Window 'HassAmp Preferences'
    Save-View $prefs settings
    Invoke-Preference 67 55 -Select
    Save-View $prefs playback
    Invoke-Preference 217 197
    Invoke-Preference 62 300
    Start-Sleep -Milliseconds 250
    Save-View $main wave
    if ($SkinPath) {
        Copy-Item -LiteralPath $SkinPath -Destination (Join-Path $work 'classic.wsz')
        $skins = New-Item -ItemType Directory -Path (Join-Path $work 'Skins')
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../src/HassAmp/Assets/base-2.91.wsz') -Destination $skins.FullName
        Invoke-Skin $main 14 26
        $prefs = Wait-Window 'HassAmp Preferences'
        Invoke-Preference 44 87 -Select
        Save-View $prefs skins
        Invoke-Preference 215 86 -Select
        Invoke-Preference 62 300
        Save-View $main custom
        Invoke-Skin $main 14 26
        $prefs = Wait-Window 'HassAmp Preferences'
        Invoke-Preference 44 87 -Select
        Invoke-Preference 215 100 -Select
        Save-View $main secondSkin
        Invoke-Preference 215 71 -Select
        Invoke-Preference 62 300
    }
    Invoke-Skin $main 256 98
    $picker = Wait-Window 'HassAmp Players'
    Set-Field $picker 65 30 'kitchen'
    Invoke-Button $picker 200 166
    [void](Wait-Window 'Kitchen')
    Wait-Request 'subscribe media_player.kitchen'
    Save-View $main off
    Invoke-Skin $main 251 62
    $pl = Wait-Window 'HassAmp Playlist'
    Save-View $pl unsupported
    Invoke-Skin $main 225 63
    $eq = Wait-Window 'HassAmp Sound Controls'
    Save-View $eq audioReadOnly
    Invoke-Skin $eq 258 7
    Invoke-Skin $pl 258 7
    Invoke-Skin $main 258 7
    $saved = Get-Box $main
    Invoke-Skin $main 268 7
    if (!$process.WaitForExit(3000) -or $process.ExitCode) { throw 'Failed to exit.' }
    $process = Start-Process -FilePath $AppPath -PassThru -WindowStyle Hidden
    $main = Wait-Window 'Kitchen'
    $pl = Wait-Window 'HassAmp Playlist'
    $eq = Wait-Window 'HassAmp Sound Controls'
    Check-Size $main 550 28
    Check-Size $eq 550 28
    Check-Size $pl 550 28
    if ((Get-Box $eq)[1] -ne (Get-Box $main)[3] -or (Get-Box $pl)[1] -ne (Get-Box $eq)[3]) { throw 'Docking was not restored.' }
    Save-View @($main, $eq, $pl) rolled
    $restored = Get-Box $main
    if ($restored[0] -ne $saved[0] -or $restored[1] -ne $saved[1]) { throw 'Player position was not restored.' }
    Invoke-Skin $main 258 7
    Invoke-Skin $main 14 26
    $prefs = Wait-Window 'HassAmp Preferences'
    Invoke-Preference 63 103 -Select
    Save-View $prefs connection
    Invoke-Preference 222 260
    Save-View $prefs forget
    [void][TestWindow]::PostMessage($prefs,0x100,27,0)
    Start-Sleep -Milliseconds 150
    if (![TestWindow]::IsWindowVisible($prefs)) { throw 'Escape exited Preferences during confirmation.' }
    Invoke-Preference 222 260
    Invoke-Preference 205 260
    [void](Wait-Window 'HassAmp Connection')
    if (Test-Path (Join-Path $work 'connection.dat')) { throw 'Sign out left credentials.' }
    Write-Host 'Verified audio controls, docking, minimize and restore, preferences, player switch, restart and sign out'
} finally {
    [void][TestWindow]::SetThreadDpiAwarenessContext($dpi)
    $env:HASSAMP_PROFILE = $previous
    if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id }
    [IO.File]::WriteAllText((Join-Path $work 'stop'),'')
    [void](Wait-Job $server -Timeout 2)
    Remove-Job $server -Force
    if ($work -like ([IO.Path]::GetTempPath() + 'HassAmp-*')) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
