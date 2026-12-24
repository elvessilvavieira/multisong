namespace MultiSong.Core.Calibration;

public readonly record struct ProbeMatch(double DelayMs, double Confidence);

/// <summary>
/// Finds the playback offset from the relative energy of a recorded test signal.
/// Correlating envelopes tolerates polarity changes and some loudspeaker coloration.
/// </summary>
public sealed class ProbeMatcher
{
    private const int EnvelopeRate = 1000;
    private const double MinimumRms = 0.0002;
    private const double MinimumScore = 0.55;
    private const int CompetingPeakDistanceMs = 40;
    private const double MinimumPeakSeparation = 0.07;

    private readonly double[] template;
    private readonly double templateEnergy;

    public ProbeMatcher(ReadOnlySpan<float> samples, int sampleRate)
    {
        var envelope = CreateEnvelope(samples, sampleRate);
        if (envelope.Length < 15 || envelope.Max() < MinimumRms)
            throw new ArgumentException("The probe is too short or quiet to match.", nameof(samples));

        var mean = envelope.Average();
        template = Array.ConvertAll(envelope, value => value - mean);
        templateEnergy = template.Sum(value => value * value);
        if (templateEnergy <= MinimumRms * MinimumRms)
            throw new ArgumentException("The probe requires a distinct transient.", nameof(samples));
    }

    public ProbeMatch? Find(ReadOnlySpan<float> recording, int sampleRate, int maxDelayMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxDelayMs);
        var envelope = CreateEnvelope(recording, sampleRate);
        var lastOffset = Math.Min(maxDelayMs, envelope.Length - template.Length);
        if (lastOffset < 0 || envelope.Max() < MinimumRms)
            return null;

        var scores = new double[lastOffset + 1];
        var bestOffset = 0;
        for (var offset = 0; offset <= lastOffset; offset++)
        {
            scores[offset] = Score(envelope.AsSpan(offset, template.Length));
            if (scores[offset] > scores[bestOffset])
                bestOffset = offset;
        }

        var bestScore = scores[bestOffset];
        if (bestScore < MinimumScore)
            return null;

        double competingScore = 0;
        for (var offset = 0; offset <= lastOffset; offset++)
        {
            if (Math.Abs(offset - bestOffset) >= CompetingPeakDistanceMs)
                competingScore = Math.Max(competingScore, scores[offset]);
        }

        if (bestScore - competingScore < MinimumPeakSeparation)
            return null;

        var fractionalOffset = RefinePeak(scores, bestOffset);
        return new ProbeMatch(bestOffset + fractionalOffset, Math.Clamp(bestScore, 0, 1));
    }

    private double Score(ReadOnlySpan<double> recordedEnvelope)
    {
        double sum = 0;
        double sumOfSquares = 0;
        double dotProduct = 0;
        for (var index = 0; index < recordedEnvelope.Length; index++)
        {
            var sample = recordedEnvelope[index];
            sum += sample;
            sumOfSquares += sample * sample;
            dotProduct += sample * template[index];
        }

        var varianceEnergy = sumOfSquares - sum * sum / recordedEnvelope.Length;
        return varianceEnergy > MinimumRms * MinimumRms
            ? dotProduct / Math.Sqrt(varianceEnergy * templateEnergy)
            : 0;
    }

    private static double RefinePeak(double[] scores, int index)
    {
        if (index == 0 || index == scores.Length - 1)
            return 0;

        var left = scores[index - 1];
        var center = scores[index];
        var right = scores[index + 1];
        var curvature = left - 2 * center + right;
        return curvature < -1e-8 ? Math.Clamp(0.5 * (left - right) / curvature, -0.5, 0.5) : 0;
    }

    private static double[] CreateEnvelope(ReadOnlySpan<float> samples, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, EnvelopeRate);
        var bins = (int)((long)samples.Length * EnvelopeRate / sampleRate);
        var envelope = new double[bins];
        for (var bin = 0; bin < bins; bin++)
        {
            var start = (int)((long)bin * sampleRate / EnvelopeRate);
            var end = (int)((long)(bin + 1) * sampleRate / EnvelopeRate);
            double energy = 0;
            for (var sample = start; sample < end; sample++)
                energy += (double)samples[sample] * samples[sample];

            // Compress the dynamic range so a bass-heavy speaker cannot dominate the match.
            envelope[bin] = Math.Log(1 + 12 * Math.Sqrt(energy / (end - start)));
        }

        var smoothed = new double[bins];
        for (var bin = 0; bin < bins; bin++)
        {
            var start = Math.Max(0, bin - 2);
            var end = Math.Min(bins - 1, bin + 2);
            for (var neighbor = start; neighbor <= end; neighbor++)
                smoothed[bin] += envelope[neighbor];

            smoothed[bin] /= end - start + 1;
        }

        return smoothed;
    }
}
