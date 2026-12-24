using NAudio.Wave;

namespace MultiSong.Calibration;

internal sealed record RecordedProbe(float[] Samples, int SampleRate)
{
    private const int MaximumDurationSeconds = 3;
    private const float PlaybackPeak = 0.18f;

    public double DurationMs => Samples.Length * 1000.0 / SampleRate;

    public static RecordedProbe Load(string path)
    {
        using var reader = new WaveFileReader(path);
        var format = reader.WaveFormat;
        var decoder = new MonoWaveDecoder(format);
        if (format.SampleRate is < 8000 or > 192000 || format.Channels is < 1 or > 8 ||
            reader.Length <= 0 || reader.Length % format.BlockAlign != 0 ||
            reader.Length > (long)MaximumDurationSeconds * format.SampleRate * format.BlockAlign)
        {
            throw new InvalidDataException("Use a mono or multichannel PCM or floating-point WAV probe up to three seconds long.");
        }

        var bytes = new byte[checked((int)reader.Length)];
        reader.ReadExactly(bytes);
        var samples = decoder.Decode(bytes);
        var peak = samples.Max(static sample => Math.Abs(sample));
        if (peak < 0.0002f)
            throw new InvalidDataException("The calibration WAV contains no audible signal.");

        var scale = PlaybackPeak / peak;
        for (var frame = 0; frame < samples.Length; frame++)
            samples[frame] *= scale;

        return new RecordedProbe(samples, format.SampleRate);
    }
}
