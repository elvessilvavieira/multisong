namespace MultiSong.Core.Audio;

// Short, normalized polyphase filter for fractional reads and endpoint rate conversion.
internal sealed class SincInterpolator
{
    private const int Taps = 24;
    private const int Phases = 256;
    internal const int LookAhead = Taps / 2;
    private readonly float[][] coefficients = new float[Phases][];

    public SincInterpolator(int sourceRate, int targetRate)
    {
        var cutoff = 0.96 * Math.Min(1, (double)targetRate / sourceRate);
        for (var phase = 0; phase < Phases; phase++)
        {
            var kernel = new float[Taps];
            var fraction = (double)phase / Phases;
            var sum = 0.0;
            for (var tap = 0; tap < Taps; tap++)
            {
                var distance = tap - LookAhead + 1 - fraction;
                var argument = Math.PI * cutoff * distance;
                var sinc = argument == 0 ? 1 : Math.Sin(argument) / argument;
                var windowAngle = Math.PI * distance / LookAhead;
                var window = 0.42 + 0.5 * Math.Cos(windowAngle) + 0.08 * Math.Cos(2 * windowAngle);
                kernel[tap] = (float)(sinc * window * cutoff);
                sum += kernel[tap];
            }

            for (var tap = 0; tap < Taps; tap++)
                kernel[tap] /= (float)sum;
            coefficients[phase] = kernel;
        }
    }

    public void Read(float[] buffer, int capacity, long validFrom, long frame, double fraction,
        out float left, out float right)
    {
        var kernel = coefficients[(int)(fraction * Phases)];
        var first = frame - LookAhead + 1;
        var skipped = (int)Math.Clamp(validFrom - first, 0, Taps);
        var index = (int)((first + skipped) % capacity) * 2;
        var sampleCount = capacity * 2;
        left = 0;
        right = 0;
        for (var tap = skipped; tap < Taps; tap++)
        {
            var coefficient = kernel[tap];
            left += buffer[index] * coefficient;
            right += buffer[index + 1] * coefficient;
            index += 2;
            if (index == sampleCount)
                index = 0;
        }
    }
}
