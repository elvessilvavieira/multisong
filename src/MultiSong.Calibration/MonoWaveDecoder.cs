using System.Buffers.Binary;
using NAudio.Wave;

namespace MultiSong.Calibration;

internal sealed class MonoWaveDecoder
{
    private readonly WaveFormat format;
    private readonly int sampleBytes;

    public MonoWaveDecoder(WaveFormat format)
    {
        this.format = format is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : format;
        sampleBytes = this.format.BitsPerSample / 8;
        var supported = this.format.Encoding switch
        {
            WaveFormatEncoding.IeeeFloat => this.format.BitsPerSample == 32,
            WaveFormatEncoding.Pcm => this.format.BitsPerSample is 16 or 24 or 32,
            _ => false
        };

        if (!supported || format.Channels < 1 || format.BlockAlign != sampleBytes * format.Channels)
            throw new NotSupportedException($"Unsupported calibration audio format: {format}.");
    }

    public float[] Decode(ReadOnlySpan<byte> bytes)
    {
        var samples = new float[bytes.Length / format.BlockAlign];
        for (var frame = 0; frame < samples.Length; frame++)
        {
            double sum = 0;
            var frameOffset = frame * format.BlockAlign;
            for (var channel = 0; channel < format.Channels; channel++)
            {
                var sample = ReadSample(bytes.Slice(frameOffset + channel * sampleBytes, sampleBytes));
                if (float.IsFinite(sample))
                    sum += sample;
            }

            samples[frame] = (float)Math.Clamp(sum / format.Channels, -1, 1);
        }

        return samples;
    }

    private float ReadSample(ReadOnlySpan<byte> bytes)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat)
            return BinaryPrimitives.ReadSingleLittleEndian(bytes);

        return sampleBytes switch
        {
            2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
            3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
            _ => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f
        };
    }
}
