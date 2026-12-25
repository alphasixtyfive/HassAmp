using System.Buffers.Binary;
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
    // Give each thin column a distinct bin in the bass, widening the intervals toward the treble.
    private const int Columns = 75;
    private static readonly int[] ThinEdges = Enumerable.Range(0, Columns + 1)
        .Select(i => 1 + i + (int)Math.Round((Size / 2 - 1 - Columns) * Math.Pow(i / (double)Columns, 3))).ToArray();

    // Pixels per audio frame and peak acceleration in pixels per frame squared.
    private static ReadOnlySpan<double> BarFalloff => [0.5, 0.9, 1.6, 2.5, 4];
    private static ReadOnlySpan<double> PeakFalloff => [0.015, 0.025, 0.04, 0.075, 0.15];
    private int _analyzerSpeed = 2, _peakSpeed = 2;
    private double[] _velocity = new double[Edges.Length - 1];
    public bool ThinBands { get; private set; }
    public bool ShowPeaks { get; private set; } = true;
    public double[] Levels { get; private set; } = new double[Edges.Length - 1];
    public double[] Peaks { get; private set; } = new double[Edges.Length - 1];
    public double[] Wave { get; } = new double[Columns];
    private byte[]? _last;
    public bool HasFrame => _last != null;

    public void Configure(bool thinBands, bool showPeaks, int analyzerSpeed, int peakSpeed)
    {
        _analyzerSpeed = Math.Clamp(analyzerSpeed, 0, BarFalloff.Length - 1);
        _peakSpeed = Math.Clamp(peakSpeed, 0, PeakFalloff.Length - 1);
        if (ShowPeaks != showPeaks)
        {
            ShowPeaks = showPeaks;
            Array.Clear(_velocity);
            if (showPeaks) Levels.CopyTo(Peaks, 0);
            else Array.Clear(Peaks);
        }

        if (ThinBands == thinBands) return;
        ThinBands = thinBands;
        var count = thinBands ? Columns : Edges.Length - 1;
        Levels = new double[count];
        Peaks = new double[count];
        _velocity = new double[count];
        if (_last?.Length == Columns * 2) ReadSpectrum(_last);
        else if (HasFrame) ReadBands();
    }

    // Merge neighboring bands in smaller displays so a narrow tone cannot fall between columns.
    public (double Level, double Peak) Band(int column, int count)
    {
        var first = column * Levels.Length / count;
        var end = (column + 1) * Levels.Length / count;
        double level = 0, peak = 0;
        for (var i = first; i < end; i++)
        {
            level = Math.Max(level, Levels[i]);
            peak = Math.Max(peak, Peaks[i]);
        }
        return (level, peak);
    }

    public void Update(byte[]? samples)
    {
        if (samples?.Length != Size) samples = null;
        if (samples == _last) return;
        _last = samples;
        if (samples == null)
        {
            Array.Clear(Levels);
            Array.Clear(Peaks);
            Array.Clear(_velocity);
            Array.Clear(Wave);
            return;
        }

        // The relay sends unsigned mono PCM with silence at 128.
        for (var i = 0; i < Size; i++) _spectrum[i] = (samples[i] - 128) * Window[i] / 127;
        Transform(_spectrum);
        ReadBands();

        // Use the same part of the waveform in all three windows.
        var start = samples.Length - Wave.Length * 4;
        for (var i = 0; i < Wave.Length; i++)
        {
            var x = start + 4 * i;
            var mean = (samples[x] + samples[x + 1] + samples[x + 2] + samples[x + 3]) * 0.25;
            Wave[i] = Math.Clamp((mean - 128) / 64, -1, 1);
        }
    }

    public void UpdateSpectrum(byte[]? frame)
    {
        if (frame?.Length != Columns * 2) { Update(null); return; }
        if (frame == _last) return;
        _last = frame;
        Array.Clear(Wave);
        ReadSpectrum(frame);
    }

    private void ReadSpectrum(ReadOnlySpan<byte> frame)
    {
        // Sendspin has already performed the FFT, with -60 to 0 dB encoded as 0 to 65535.
        for (var band = 0; band < Levels.Length; band++)
        {
            int peak = 0;
            var end = (band + 1) * Columns / Levels.Length;
            for (var i = band * Columns / Levels.Length; i < end; i++)
                peak = Math.Max(peak, (int)BinaryPrimitives.ReadUInt16BigEndian(frame[(i * 2)..]));
            ApplyLevel(band, Math.Min(15, peak * (60d * 15 / (65535 * 54))));
        }
    }

    private void ReadBands()
    {
        ReadOnlySpan<int> edges = ThinBands ? ThinEdges : Edges;
        for (var band = 0; band < Levels.Length; band++)
        {
            double power = 0;
            for (var bin = edges[band]; bin < edges[band + 1]; bin++)
                power = Math.Max(power, _spectrum[bin].Magnitude);

            // Compensate for the Hann window and map a 54 dB range onto 15 pixels.
            var db = 20 * Math.Log10(Math.Max(power * 4 / Size, 0.0001));
            var level = Math.Clamp((db + 60) * 15 / 54, 0, 15);
            ApplyLevel(band, level);
        }
    }

    private void ApplyLevel(int band, double level)
    {
        Levels[band] = Math.Max(level, Levels[band] - BarFalloff[_analyzerSpeed]);
        if (!ShowPeaks) return;
        _velocity[band] += PeakFalloff[_peakSpeed];
        Peaks[band] -= _velocity[band];
        if (Peaks[band] <= Levels[band])
        {
            Peaks[band] = Levels[band];
            _velocity[band] = 0;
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
