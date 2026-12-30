using MultiSong.Core;
using NAudio.Dsp;

namespace MultiSong.WindowsAudio;

internal sealed record SignalSettings(float Gain, double DelayMs, EqualizerBand[] Bands)
{
    public static SignalSettings Default { get; } = new(1, 0, []);
}

internal sealed class StereoEqualizer(int sampleRate)
{
    private EqualizerBand[]? appliedBands;
    private (BiQuadFilter Left, BiQuadFilter Right)[] filters = [];
    private float currentGain;
    private bool initialized;

    public float Process(Span<float> samples, SignalSettings settings)
    {
        if (!initialized)
        {
            currentGain = settings.Gain;
            initialized = true;
        }

        if (!ReferenceEquals(appliedBands, settings.Bands))
        {
            filters = settings.Bands
                .Where(band => Math.Abs(band.GainDb) >= 0.001 && band.Frequency < sampleRate * 0.48)
                .Select(band => (CreateFilter(band), CreateFilter(band)))
                .ToArray();
            appliedBands = settings.Bands;
        }

        var peak = 0f;
        for (var index = 0; index < samples.Length; index += 2)
        {
            currentGain += (settings.Gain - currentGain) * 0.004f;
            var left = samples[index];
            var right = samples[index + 1];
            foreach (var (leftFilter, rightFilter) in filters)
            {
                left = leftFilter.Transform(left);
                right = rightFilter.Transform(right);
            }

            left *= currentGain;
            right *= currentGain;
            samples[index] = float.IsFinite(left) ? left : 0;
            samples[index + 1] = float.IsFinite(right) ? right : 0;
            peak = Math.Max(peak, Math.Max(Math.Abs(samples[index]), Math.Abs(samples[index + 1])));
        }

        return peak;
    }

    private BiQuadFilter CreateFilter(EqualizerBand band) =>
        BiQuadFilter.PeakingEQ(sampleRate, (float)band.Frequency, (float)band.Q, (float)band.GainDb);
}

internal sealed class StereoDelay
{
    private readonly float[] history;
    private readonly int capacity;
    private readonly int fadeLength;
    private readonly double framesPerMs;
    private int cursor;
    private int previous;
    private int current;
    private int fadePosition;
    private bool initialized;

    public StereoDelay(int sampleRate, int maxDelayMs)
    {
        framesPerMs = sampleRate / 1000.0;
        capacity = (int)Math.Ceiling(framesPerMs * maxDelayMs) + 1;
        history = new float[capacity * 2];
        fadeLength = Math.Max(1, sampleRate / 25);
    }

    public void Reset()
    {
        Array.Clear(history);
        cursor = 0;
        initialized = false;
    }

    public void Process(Span<float> stereo, double delayMs)
    {
        var requestedDelay = Math.Clamp((int)Math.Round(framesPerMs * delayMs), 0, capacity - 1);
        if (!initialized)
        {
            initialized = true;
            previous = current = requestedDelay;
            fadePosition = fadeLength;
        }

        for (var frame = 0; frame < stereo.Length; frame += 2)
        {
            if (requestedDelay != current && fadePosition == fadeLength)
            {
                previous = current;
                current = requestedDelay;
                fadePosition = 0;
            }

            var write = cursor * 2;
            history[write] = stereo[frame];
            history[write + 1] = stereo[frame + 1];
            var read = ((cursor - current + capacity) % capacity) * 2;
            var left = history[read];
            var right = history[read + 1];
            if (fadePosition < fadeLength)
            {
                var oldRead = ((cursor - previous + capacity) % capacity) * 2;
                var mix = ++fadePosition / (float)fadeLength;
                left = history[oldRead] + (left - history[oldRead]) * mix;
                right = history[oldRead + 1] + (right - history[oldRead + 1]) * mix;
            }

            stereo[frame] = left;
            stereo[frame + 1] = right;
            cursor = (cursor + 1) % capacity;
        }
    }
}
