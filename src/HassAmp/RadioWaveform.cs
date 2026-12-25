using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace HassAmp;

// A private, silent MP3 decode for stations without a Music Assistant waveform.
// Only the current 1024 mono samples are shared with the visualizer.
internal sealed class RadioWaveform : IDisposable
{
    private const int FrameSamples = 1024;
    private const int MaxMp3Bytes = 1441;
    private sealed record Frame(long At, byte[] Samples);
    private CancellationTokenSource? _stop = new();
    private volatile Frame? _latest;
    private volatile string? _error;

    public RadioWaveform(Uri station)
    {
        if (!station.IsAbsoluteUri || station.Scheme is not ("https" or "http") || station.UserInfo.Length != 0 ||
            station.Query.Length != 0 || station.Fragment.Length != 0)
            throw new ArgumentException("Expected a direct radio stream.", nameof(station));

        var token = _stop.Token;
        _ = Task.Run(() => ListenAsync(station, token));
    }

    public string? Error => _error;

    public byte[]? Read() => _stop != null && _latest is { } frame && Environment.TickCount64 - frame.At < 180
        ? frame.Samples : null;

    public void Dispose()
    {
        using var stop = Interlocked.Exchange(ref _stop, null);
        stop?.Cancel();
        _latest = null;
    }

    private static readonly IPNetwork GlobalV6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] Reserved = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16",
        "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
        "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
    }.Select(s => IPNetwork.Parse(s)).ToArray();

    private static bool IsPublic(IPAddress ip) =>
        (ip.AddressFamily == AddressFamily.InterNetwork || GlobalV6.Contains(ip) && ip.ScopeId == 0) &&
        !Reserved.Any(range => range.Contains(ip));

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var endpoint = context.DnsEndPoint;
        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, token);
        if (addresses.Length == 0 || !addresses.All(IsPublic)) throw new HttpRequestException();
        // Connect to exactly the addresses we checked, without another DNS lookup.
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(addresses, endpoint.Port, token);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    private async Task ListenAsync(Uri station, CancellationToken token)
    {
        using var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            ConnectCallback = ConnectAsync, MaxResponseHeadersLength = 32
        });
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using var response = await client.GetAsync(station, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                await DecodeAsync(stream, timeout);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                _error = ex is InvalidDataException or NotSupportedException
                    ? "The radio visualizer needs a direct MP3 stream."
                    : "Waiting to reconnect to the radio station.";
            }
            finally { _latest = null; }

            try { await Task.Delay(TimeSpan.FromSeconds(30), token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task DecodeAsync(Stream stream, CancellationTokenSource timeout)
    {
        var token = timeout.Token;
        var input = GC.AllocateArray<byte>(4096, pinned: true);
        var pcm = GC.AllocateArray<short>(4096, pinned: true);
        await stream.ReadExactlyAsync(input, token);

        // A live connection can start in the middle of a frame. Confirm the
        // next header too before passing the compressed data to Windows.
        var start = 0;
        while (start < input.Length - 4)
        {
            var size = FrameSize(input.AsSpan(start), out var rate, out var channels, out _);
            if (size > 0 && start + size + 4 <= input.Length &&
                FrameSize(input.AsSpan(start + size), out var nextRate, out var nextChannels, out _) > 0 &&
                rate == nextRate && channels == nextChannels) break;
            start++;
        }
        if (start >= input.Length - 4) throw new InvalidDataException();
        var first = FrameSize(input.AsSpan(start), out var sampleRate, out var channelCount, out var bitrate);
        var source = new Format
        {
            Tag = 0x55, Channels = channelCount, Rate = sampleRate, BytesPerSecond = bitrate * 125,
            Alignment = 1, Extra = 12, Id = 1, BlockSize = (short)first, FramesPerBlock = 1
        };
        var target = new Format
        {
            Tag = 1, Channels = channelCount, Rate = sampleRate, BytesPerSecond = sampleRate * channelCount * 2,
            Alignment = (short)(channelCount * 2), Bits = 16
        };
        if (acmStreamOpen(out var decoder, 0, ref source, ref target, 0, 0, 0, 0) != 0)
            throw new NotSupportedException();

        try
        {
            var buffer = new byte[FrameSamples];
            var filled = 0;
            var next = (double)Environment.TickCount64;
            int empty = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (input.Length - start < MaxMp3Bytes)
                {
                    int remaining = input.Length - start;
                    input.AsSpan(start).CopyTo(input);
                    timeout.CancelAfter(TimeSpan.FromSeconds(12));
                    await stream.ReadExactlyAsync(input.AsMemory(remaining), token);
                    start = 0;
                }

                var size = FrameSize(input.AsSpan(start), out var rate, out var channels, out _);
                if (size == 0 || rate != sampleRate || channels != channelCount) throw new InvalidDataException();
                var samples = Decode(decoder, input, start, size, pcm);
                start += size;
                empty = samples == 0 ? empty + 1 : 0;
                if (samples % channels != 0 || empty > 32) throw new InvalidDataException();
                for (int i = 0; i < samples; i += channelCount)
                {
                    int mono = channelCount == 1 ? pcm[i] : (pcm[i] + pcm[i + 1]) / 2;
                    buffer[filled++] = (byte)((mono >> 8) + 128);
                    if (filled != buffer.Length) continue;
                    var wait = (int)(next - Environment.TickCount64);
                    if (wait > 0) await Task.Delay(wait, token);
                    _error = null;
                    _latest = new Frame(Environment.TickCount64, buffer);
                    next = Math.Max(next, Environment.TickCount64 - 50) + FrameSamples * 1000d / sampleRate;
                    buffer = new byte[FrameSamples];
                    filled = 0;
                }
            }
        }
        finally { acmStreamClose(decoder, 0); }
    }

    private static int FrameSize(ReadOnlySpan<byte> frame, out int rate, out short channels, out int bitrate)
    {
        int version = (frame[1] >> 3) & 3;
        ReadOnlySpan<int> rates = [44100, 48000, 32000, 0];
        ReadOnlySpan<int> kbps = version == 3
            ? [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0]
            : [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];
        rate = rates[(frame[2] >> 2) & 3] >> (version == 3 ? 0 : version == 2 ? 1 : 2);
        channels = (short)(frame[3] >= 192 ? 1 : 2);
        bitrate = kbps[frame[2] >> 4];
        if (frame[0] != 255 || (frame[1] & 0xe6) != 0xe2 || version == 1 || rate == 0 || bitrate == 0)
            return 0;
        return (version == 3 ? 144000 : 72000) * bitrate / rate + ((frame[2] >> 1) & 1);
    }

    private static int Decode(nint decoder, byte[] input, int start, int size, short[] pcm)
    {
        var header = new Header
        {
            Size = Marshal.SizeOf<Header>(),
            Source = Marshal.UnsafeAddrOfPinnedArrayElement(input, start), SourceSize = size,
            Target = Marshal.UnsafeAddrOfPinnedArrayElement(pcm, 0), TargetSize = pcm.Length * 2
        };
        if (acmStreamPrepareHeader(decoder, ref header, 0) != 0) throw new NotSupportedException();
        try
        {
            if (acmStreamConvert(decoder, ref header, 4) != 0 || header.SourceUsed != size ||
                (uint)header.TargetUsed > header.TargetSize) throw new InvalidDataException();
            return header.TargetUsed / 2;
        }
        finally
        {
            acmStreamUnprepareHeader(decoder, ref header, 0);
            GC.KeepAlive(input);
            GC.KeepAlive(pcm);
        }
    }

    // MPEGLAYER3WAVEFORMAT and ACMSTREAMHEADER (x64, including 15 reserved DWORDs).
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public short Tag, Channels;
        public int Rate, BytesPerSecond;
        public short Alignment, Bits, Extra, Id;
        public int Flags;
        public short BlockSize, FramesPerBlock, Delay;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1, Size = 124)]
    private struct Header
    {
        public int Size, Status;
        public nint User, Source;
        public int SourceSize, SourceUsed;
        public nint SourceUser, Target;
        public int TargetSize, TargetUsed;
        public nint TargetUser;
    }

    [DllImport("msacm32.dll")] private static extern int acmStreamOpen(out nint stream, nint driver,
        ref Format source, ref Format target, nint filter, nint callback, nint instance, int flags);
    [DllImport("msacm32.dll")] private static extern int acmStreamPrepareHeader(nint stream, ref Header header, int flags);
    [DllImport("msacm32.dll")] private static extern int acmStreamConvert(nint stream, ref Header header, int flags);
    [DllImport("msacm32.dll")] private static extern int acmStreamUnprepareHeader(nint stream, ref Header header, int flags);
    [DllImport("msacm32.dll")] private static extern int acmStreamClose(nint stream, int flags);
}
