using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Text.Json;

namespace HassAmp.HomeAssistant;

// The relay sends 1024 mono samples per frame, up to five seconds ahead of playback.
// Only the selected queue is subscribed. There is no player discovery or audio output here.
public sealed class PlaybackWaveform : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly WaveformBuffer _buffer = new();
    private volatile string? _error;

    public string QueueId { get; }
    public string? Error => _error;

    public PlaybackWaveform(HaClient client, string queueId)
    {
        QueueId = queueId;
        _ = ListenAsync(client, _stop.Token);
    }

    public byte[]? Read() => _buffer.Read(Now);
    private static long Now => Environment.TickCount64 * 1000;

    private async Task ListenAsync(HaClient client, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using var socket = await client.ConnectVisualizerAsync(QueueId, timeout.Token).ConfigureAwait(false);
                _error = null;
                await ReceiveAsync(socket, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (NotSupportedException)
            {
                _error = "Music Assistant is unavailable in Home Assistant.";
            }
            catch (Exception)
            {
                _error = "Cannot reach the waveform. Check MilkDrop Visualizer in Music Assistant.";
            }
            finally { _buffer.Clear(resetClock: true); }

            try { await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var data = new byte[8192];
        long nextSync = 0;
        while (true)
        {
            if (Now >= nextSync)
            {
                var ping = new { type = "client/time", payload = new { client_transmitted = Now } };
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(ping).AsMemory(),
                    WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
                nextSync = Now + 30_000_000;
            }

            var size = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                if (size == data.Length) throw new InvalidDataException();
                part = await socket.ReceiveAsync(data.AsMemory(size), ct).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
                size += part.Count;
            } while (!part.EndOfMessage);

            if (part.MessageType == WebSocketMessageType.Binary)
            {
                _buffer.Push(data.AsSpan(0, size));
                continue;
            }

            using var json = JsonDocument.Parse(data.AsMemory(0, size));
            var message = json.RootElement;
            switch (HaWebSocket.MessageType(message))
            {
                case "server/time":
                    var time = message.GetProperty("payload");
                    _buffer.Synchronize(time.GetProperty("client_transmitted").GetInt64(),
                        time.GetProperty("server_transmitted").GetInt64(), Now);
                    break;
                case "stream/clear":
                case "stream/end":
                    _buffer.Clear();
                    break;
                case "error":
                    throw new InvalidDataException();
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}

internal sealed class WaveformBuffer
{
    private readonly Queue<(long Time, byte[] Samples)> _frames = new();
    private long? _offset;
    private (long Time, byte[] Samples)? _current;

    public void Synchronize(long sent, long server, long received)
    {
        // Estimate the relay's monotonic clock at the midpoint of the round trip.
        if (received < sent || received - sent > 1_000_000) return;
        lock (_frames) _offset = server - sent - (received - sent) / 2;
    }

    public void Push(ReadOnlySpan<byte> packet)
    {
        // Tag 22 is waveform. Beat and color messages have no audio samples.
        if (packet.Length != 1033 || packet[0] != 22) return;
        Enqueue(packet);
    }

    public void PushSpectrum(ReadOnlySpan<byte> packet)
    {
        // Sendspin spectrum frames contain 75 big endian 16 bit levels, never PCM.
        if (packet.Length == 9 + 75 * 2 && packet[0] == 19) Enqueue(packet);
    }

    private void Enqueue(ReadOnlySpan<byte> packet)
    {
        var time = BinaryPrimitives.ReadInt64BigEndian(packet[1..]);
        lock (_frames)
        {
            if (_frames.Count >= 1024) _frames.Dequeue();
            _frames.Enqueue((time, packet[9..].ToArray()));
        }
    }

    public byte[]? Read(long now)
    {
        lock (_frames)
        {
            if (_offset is not long offset) return null;
            var playhead = now + offset;
            while (_frames.TryPeek(out var next) && next.Time <= playhead) _current = _frames.Dequeue();
            return _current is { } frame && playhead - frame.Time is >= 0 and < 180_000 ? frame.Samples : null;
        }
    }

    public void ClearFrom(long timestamp)
    {
        lock (_frames)
        {
            if (_current?.Time >= timestamp) _current = null;
            var keep = _frames.TakeWhile(frame => frame.Time < timestamp).ToArray();
            _frames.Clear();
            foreach (var frame in keep) _frames.Enqueue(frame);
        }
    }

    public void Clear(bool resetClock = false)
    {
        lock (_frames)
        {
            if (resetClock) _offset = null;
            _frames.Clear();
            _current = null;
        }
    }
}
