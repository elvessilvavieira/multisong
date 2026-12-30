using System.Diagnostics;

namespace MultiSong.Core.Audio;

// One producer and one reader share a bounded elastic queue. All indices use frames.
internal sealed class StereoBuffer
{
    private const double MaxRateCorrection = 0.003;
    private readonly object gate = new();
    private readonly float[] samples;
    private readonly int capacity;
    private readonly bool keepTimelineOnUnderrun;
    private double readPosition;
    private long writePosition;
    private long validFrom;
    private SincInterpolator? interpolator;
    private int renderRate;
    private double filteredError;
    private double drift;
    private bool primed;
    private long resumeAt;

    public StereoBuffer(int sampleRate, int capacityMs = 400, bool keepTimelineOnUnderrun = false)
    {
        SampleRate = sampleRate;
        this.keepTimelineOnUnderrun = keepTimelineOnUnderrun;
        capacity = sampleRate * capacityMs / 1000;
        samples = new float[capacity * 2];
    }

    public int SampleRate { get; }
    public bool IsAwaitingResume => Volatile.Read(ref resumeAt) != 0;

    public void Append(ReadOnlySpan<float> frames)
    {
        lock (gate)
            AppendFrames(frames);
    }

    public void AppendAtResume(ReadOnlySpan<float> frames, long presentationTime)
    {
        lock (gate)
        {
            readPosition = writePosition;
            validFrom = writePosition;
            filteredError = 0;
            primed = false;
            AppendFrames(frames);
            Volatile.Write(ref resumeAt, presentationTime);
        }
    }

    private void AppendFrames(ReadOnlySpan<float> frames)
    {
        for (var offset = 0; offset < frames.Length; offset += 2)
        {
            var index = (int)(writePosition % capacity) * 2;
            samples[index] = frames[offset];
            samples[index + 1] = frames[offset + 1];
            writePosition++;
        }

        if (writePosition - readPosition > capacity)
        {
            readPosition = writePosition - capacity;
            primed = false;
            Volatile.Write(ref resumeAt, 0);
        }
        validFrom = Math.Max(validFrom, writePosition - capacity);
    }

    public bool Read(Span<float> destination, int targetRate, double targetMs, long firstSampleTime = 0,
        bool correctClockDrift = true) =>
        Read(destination, targetRate, targetMs, out _, firstSampleTime, correctClockDrift);

    public bool Read(Span<float> destination, int targetRate, double targetMs,
        out int missingFrames, long firstSampleTime = 0, bool correctClockDrift = true)
    {
        lock (gate)
        {
            missingFrames = 0;
            if (!correctClockDrift)
            {
                filteredError = 0;
                drift = 0;
            }
            if (interpolator is null || targetRate != renderRate)
            {
                interpolator = new SincInterpolator(SampleRate, targetRate);
                renderRate = targetRate;
            }

            var baseRatio = (double)SampleRate / targetRate;
            var target = targetMs * SampleRate / 1000;
            var available = writePosition - readPosition;
            if (resumeAt != 0)
            {
                // The render callback may have begun before the producer scheduled the resume.
                // Keep writing silence until the callback supplies an endpoint presentation time.
                if (firstSampleTime == 0)
                {
                    destination.Clear();
                    return true;
                }

                var untilResume = (resumeAt - firstSampleTime) / (double)Stopwatch.Frequency;
                var leadingFrames = (int)Math.Clamp(Math.Ceiling(untilResume * targetRate), 0, destination.Length / 2);
                destination[..(leadingFrames * 2)].Clear();
                destination = destination[(leadingFrames * 2)..];
                if (destination.IsEmpty)
                    return true;

                // If this callback missed the boundary, join the other outputs at their current frame.
                readPosition += Math.Max(0, -untilResume * SampleRate);
                available = writePosition - readPosition;
                primed = true;
                Volatile.Write(ref resumeAt, 0);
            }

            if (!primed)
            {
                if (available < target)
                {
                    missingFrames = destination.Length / 2;
                    destination.Clear();
                    return false;
                }

                readPosition = Math.Max(readPosition, writePosition - target);
                available = writePosition - readPosition;
                filteredError = 0;
                drift = 0;
                primed = true;
            }

            var ratio = correctClockDrift
                ? CorrectedRatio(baseRatio, (available - target) / target, destination.Length / 2.0 / targetRate)
                : baseRatio;

            for (var offset = 0; offset < destination.Length; offset += 2)
            {
                var whole = (long)readPosition;
                if (whole + SincInterpolator.LookAhead >= writePosition)
                {
                    destination[offset..].Clear();
                    missingFrames = (destination.Length - offset) / 2;
                    if (keepTimelineOnUnderrun)
                    {
                        // The device still plays these frames as silence. Move its source cursor
                        // with the device so late audio does not shift it behind the other outputs.
                        readPosition += missingFrames * ratio;
                    }
                    else
                    {
                        readPosition = writePosition;
                        validFrom = writePosition;
                        primed = false;
                    }
                    return false;
                }

                interpolator.Read(samples, capacity, validFrom, whole, readPosition - whole,
                    out destination[offset], out destination[offset + 1]);
                readPosition += ratio;
            }

            return true;
        }
    }

    private double CorrectedRatio(double baseRatio, double error, double duration)
    {
        filteredError += Math.Clamp(duration / 1.5, 0, 1) * (error - filteredError);
        // The integral term eliminates a persistent clock-rate mismatch.
        drift = Math.Clamp(drift + 0.0015 * filteredError * duration, -MaxRateCorrection, MaxRateCorrection);
        var correction = Math.Clamp(drift + 0.012 * filteredError, -MaxRateCorrection, MaxRateCorrection);
        return baseRatio * (1 + correction);
    }

    public (double BufferedMs, double DriftPpm) GetStatus()
    {
        lock (gate)
            return (Math.Max(0, writePosition - readPosition) * 1000 / SampleRate, drift * 1_000_000);
    }

    public void Clear()
    {
        lock (gate)
        {
            readPosition = writePosition;
            validFrom = writePosition;
            primed = false;
            Volatile.Write(ref resumeAt, 0);
        }
    }

}
