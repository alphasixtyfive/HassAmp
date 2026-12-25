using System.Numerics;

namespace HassAmp.Classic;

internal sealed class SpectrumAnalyzer
{
    private const int Size = 1024;
    private readonly Complex[] _spectrum = new Complex[Size];
    private static readonly double[] Window = Enumerable.Range(0, Size)
        .Select(i => 0.5 - 0.5 * Math.Cos(Math.Tau * i / (Size - 1))).ToArray();
    private static readonly Complex[] Twiddle = Enumerable.Range(0, Size / 2)
        .Select(i => Complex.FromPolarCoordinates(1, -Math.Tau * i / Size)).ToArray();

    // Widen the bands at higher frequencies. Keep separate bins for bass notes.
    private static ReadOnlySpan<int> Edges => [1, 2, 3, 4, 5, 7, 10, 13, 18, 24, 33, 45, 61, 83, 112, 152, 207, 280, 379, 512];
    public double[] Levels { get; } = new double[19];
    public double[] Peaks { get; } = new double[19];
    public double[] Wave { get; } = new double[75];
    private byte[]? _last;
    public bool HasFrame => _last != null;

    public void Update(byte[]? samples)
    {
        if (samples == _last) return;
        _last = samples;
        if (samples == null)
        {
            Array.Clear(Levels);
            Array.Clear(Peaks);
            Array.Clear(Wave);
            return;
        }

        // The relay sends unsigned mono PCM with silence at 128.
        for (var i = 0; i < Size; i++) _spectrum[i] = (samples[i] - 128) * Window[i] / 127;
        Transform(_spectrum);
        for (var band = 0; band < Levels.Length; band++)
        {
            double power = 0;
            for (var bin = Edges[band]; bin < Edges[band + 1]; bin++)
                power = Math.Max(power, _spectrum[bin].Magnitude);

            // Compensate for the Hann window and map a 54 dB range onto 15 pixels.
            var db = 20 * Math.Log10(Math.Max(power * 4 / Size, 0.0001));
            var level = Math.Clamp((db + 60) * 15 / 54, 0, 15);
            Levels[band] = Math.Max(level, Levels[band] - 1.6);
            Peaks[band] = Math.Max(Levels[band], Peaks[band] - 0.45);
        }

        // Use the same part of the waveform in all three windows.
        var start = samples.Length - Wave.Length * 4;
        for (var i = 0; i < Wave.Length; i++)
        {
            var x = start + 4 * i;
            var mean = (samples[x] + samples[x + 1] + samples[x + 2] + samples[x + 3]) * 0.25;
            Wave[i] = Math.Clamp((mean - 128) / 64, -1, 1);
        }
    }

    // In-place radix-2 FFT. Reuse the same workspace every frame.
    private static void Transform(Complex[] data)
    {
        for (int i = 1, j = 0; i < Size; i++)
        {
            var bit = Size >> 1;
            while ((j & bit) != 0) { j ^= bit; bit >>= 1; }
            j ^= bit;
            if (i < j) (data[i], data[j]) = (data[j], data[i]);
        }

        for (var width = 2; width <= Size; width *= 2)
        {
            var half = width / 2;
            for (var start = 0; start < Size; start += width)
            for (var i = 0; i < half; i++)
            {
                var even = data[start + i];
                var odd = data[start + i + half] * Twiddle[i * Size / width];
                data[start + i] = even + odd;
                data[start + i + half] = even - odd;
            }
        }
    }
}
