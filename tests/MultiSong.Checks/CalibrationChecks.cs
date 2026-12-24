using System.Buffers.Binary;
using MultiSong.Core.Calibration;

internal static class CalibrationChecks
{
    public static void FindsOffsetAcrossSampleRates()
    {
        var matcher = new ProbeMatcher(Fixture(48_000), 48_000);
        var inserted = Fixture(44_100);
        var recording = new float[44_100];
        var arrivalFrame = (int)Math.Round(0.217 * 44_100);
        for (var frame = 0; frame < inserted.Length; frame++)
        {
            // The matcher should tolerate a quieter, polarity-inverted recording and a weak reflection.
            recording[frame + arrivalFrame] -= inserted[frame] * 0.35f;
            recording[frame + arrivalFrame + 300] += inserted[frame] * 0.06f;
        }

        var match = matcher.Find(recording, 44_100, 500);
        if (match is null || Math.Abs(match.Value.DelayMs - 217) > 2 || match.Value.Confidence < 0.8)
            throw new InvalidOperationException($"Expected a high-confidence match near 217 ms, got {match}.");
    }

    public static void RejectsSilenceAndAmbiguousOffset()
    {
        const int sampleRate = 8000;
        var sample = Fixture(sampleRate);
        var matcher = new ProbeMatcher(sample, sampleRate);
        var recording = new float[sampleRate];
        if (matcher.Find(recording, sampleRate, 600) is not null)
            throw new InvalidOperationException("Silence produced a match.");

        sample.CopyTo(recording, 800);
        sample.CopyTo(recording, 4000);
        if (matcher.Find(recording, sampleRate, 600) is not null)
            throw new InvalidOperationException("Two equally strong separate arrivals produced a match.");
    }

    public static void FindStablePasses()
    {
        ProbeMatch[][] passes =
        [
            [new(180, 0.96), new(214, 0.91)],
            [new(260, 0.93), new(380, 0.94)],
            [new(200, 0.88), new(235, 0.92)],
            [new(310, 0.94), new(343, 0.89)]
        ];
        var stable = ProbeConsensus.Find(passes, 3, 8);
        if (!stable.SequenceEqual(new[] { passes[0], passes[2], passes[3] }))
            throw new InvalidOperationException("The agreeing measurements were not isolated from the latency jump.");
    }

    public static void RejectCompetingPasses()
    {
        ProbeMatch[][] split =
        [
            [new(175, 0.95), new(208, 0.95)],
            [new(180, 0.95), new(216, 0.95)],
            [new(190, 0.95), new(255, 0.95)],
            [new(196, 0.95), new(264, 0.95)]
        ];
        ProbeMatch[][] overlapping =
        [
            [new(180, 0.95), new(210, 0.95)],
            [new(180, 0.95), new(216, 0.95)],
            [new(180, 0.95), new(222, 0.95)]
        ];
        if (ProbeConsensus.Find(split, 2, 8).Count != 0 || ProbeConsensus.Find(overlapping, 2, 8).Count != 0)
            throw new InvalidOperationException("Conflicting measurement candidates were accepted.");
    }

    public static void MatchesBundledProbe()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sync-probe.wav");
        if (!File.Exists(path))
            path = Path.Combine("src", "MultiSong.App", "Assets", "sync-probe.wav");
        var bytes = File.ReadAllBytes(path).AsSpan();
        const int sampleRate = 44_100;
        if (bytes.Length != 44 + sampleRate * 2 || !bytes[..4].SequenceEqual("RIFF"u8) ||
            !bytes.Slice(36, 4).SequenceEqual("data"u8))
            throw new InvalidOperationException("The bundled probe is not a one-second PCM WAV.");

        var probe = new float[sampleRate];
        var recording = new float[sampleRate * 2];
        const int offset = 18_300;
        for (var index = 0; index < probe.Length; index++)
        {
            probe[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(44 + index * 2)..]) / 32768f;
            recording[index + offset] = probe[index] / 10;
        }
        var result = new ProbeMatcher(probe, sampleRate).Find(recording, sampleRate, 700);
        if (result is null || Math.Abs(result.Value.DelayMs - offset * 1000.0 / sampleRate) > 2)
            throw new InvalidOperationException($"The bundled samples did not produce their expected offset. Got {result}.");
    }

    private static float[] Fixture(int sampleRate)
    {
        // Numeric fixture for envelope analysis. Nothing renders or exports these samples.
        var samples = new float[sampleRate * 2 / 5];
        Fill(samples, sampleRate, 55, 15, 0.20f);
        Fill(samples, sampleRate, 128, 35, 0.44f);
        Fill(samples, sampleRate, 244, 7, 0.12f);
        Fill(samples, sampleRate, 335, 12, 0.31f);
        return samples;
    }

    private static void Fill(float[] samples, int rate, int startMs, int durationMs, float value) =>
        samples.AsSpan(rate * startMs / 1000, rate * durationMs / 1000).Fill(value);
}
