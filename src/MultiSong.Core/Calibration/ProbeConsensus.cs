using System.Numerics;

namespace MultiSong.Core.Calibration;

/// <summary>Finds a repeatable group of acoustic measurements despite missing or transiently delayed probes.</summary>
public static class ProbeConsensus
{
    public const int MaximumPasses = 5;

    public static IReadOnlyList<ProbeMatch[]> Find(
        IReadOnlyList<ProbeMatch[]> passes, int minimumAgreement, double toleranceMs)
    {
        if (passes.Count > MaximumPasses)
            throw new ArgumentOutOfRangeException(nameof(passes));
        if (minimumAgreement < 2 || !double.IsFinite(toleranceMs) || toleranceMs < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumAgreement));
        if (passes.Count < minimumAgreement)
            return [];

        var bestCount = 0;
        var bestMask = 0;
        var bestSpread = double.PositiveInfinity;
        var ambiguous = false;
        for (var mask = 1; mask < 1 << passes.Count; mask++)
        {
            var count = BitOperations.PopCount((uint)mask);
            if (count < minimumAgreement || count <= passes.Count / 2 || count < bestCount)
                continue;

            var spread = Spread(passes, mask);
            if (spread > toleranceMs)
                continue;
            if (count == bestCount)
            {
                // Overlapping majorities can represent two different plausible delays.
                ambiguous |= Spread(passes, bestMask | mask) > toleranceMs;
                if (spread >= bestSpread)
                    continue;
            }
            else
            {
                ambiguous = false;
            }
            bestCount = count;
            bestMask = mask;
            bestSpread = spread;
        }

        return ambiguous ? [] : passes.Where((_, index) => (bestMask & (1 << index)) != 0).ToArray();
    }

    private static double Spread(IReadOnlyList<ProbeMatch[]> passes, int mask)
    {
        var maximum = 0.0;
        for (var left = 0; left < passes.Count; left++)
        {
            if ((mask & (1 << left)) == 0)
                continue;
            for (var right = left + 1; right < passes.Count; right++)
            {
                if ((mask & (1 << right)) == 0)
                    continue;
                var lowestShift = double.PositiveInfinity;
                var highestShift = double.NegativeInfinity;
                for (var output = 0; output < passes[left].Length; output++)
                {
                    var shift = passes[left][output].DelayMs - passes[right][output].DelayMs;
                    lowestShift = Math.Min(lowestShift, shift);
                    highestShift = Math.Max(highestShift, shift);
                }
                maximum = Math.Max(maximum, highestShift - lowestShift);
            }
        }
        return maximum;
    }
}
