using System.Buffers.Binary;
using NAudio.Wave;

namespace MultiSong.WindowsAudio;

internal sealed class EndpointFormat
{
    private static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");

    private readonly bool floatingPoint;
    private readonly int sampleBytes;

    public EndpointFormat(WaveFormat format)
    {
        FloatingFormatCheck(format, out floatingPoint, out var integer);
        if ((!floatingPoint || format.BitsPerSample != 32) &&
            (!integer || format.BitsPerSample is not (16 or 24 or 32)))
            throw new NotSupportedException($"Unsupported WASAPI mix format: {format}.");

        Format = format;
        sampleBytes = format.BitsPerSample / 8;
    }

    public WaveFormat Format { get; }

    public void Decode(ReadOnlySpan<byte> source, Span<float> stereo)
    {
        for (int frame = 0, offset = 0; frame < stereo.Length; frame += 2, offset += Format.BlockAlign)
        {
            var first = ReadSample(source[offset..]);
            stereo[frame] = first;
            stereo[frame + 1] = Format.Channels == 1 ? first : ReadSample(source[(offset + sampleBytes)..]);
        }
    }

    public void Encode(ReadOnlySpan<float> stereo, Span<byte> destination)
    {
        destination.Clear();
        for (int frame = 0, offset = 0; frame < stereo.Length; frame += 2, offset += Format.BlockAlign)
        {
            if (Format.Channels == 1)
            {
                WriteSample(destination[offset..], (stereo[frame] + stereo[frame + 1]) * 0.5f);
            }
            else
            {
                WriteSample(destination[offset..], stereo[frame]);
                WriteSample(destination[(offset + sampleBytes)..], stereo[frame + 1]);
            }
        }
    }

    private float ReadSample(ReadOnlySpan<byte> source)
    {
        if (floatingPoint)
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(source);
            return float.IsFinite(value) ? value : 0;
        }

        return sampleBytes switch
        {
            2 => BinaryPrimitives.ReadInt16LittleEndian(source) / 32768f,
            3 => ((source[0] << 8) | (source[1] << 16) | (source[2] << 24)) / 2147483648f,
            4 => BinaryPrimitives.ReadInt32LittleEndian(source) / 2147483648f,
            _ => 0
        };
    }

    private void WriteSample(Span<byte> destination, float value)
    {
        value = Math.Clamp(value, -1, 1);
        if (floatingPoint)
        {
            BinaryPrimitives.WriteSingleLittleEndian(destination, value);
            return;
        }

        switch (sampleBytes)
        {
            case 2:
                BinaryPrimitives.WriteInt16LittleEndian(destination,
                    (short)Math.Clamp(Math.Round(value * 32768), short.MinValue, short.MaxValue));
                break;
            case 3:
                var sample = (int)Math.Clamp(Math.Round(value * 8388608), -8388608, 8388607);
                destination[0] = (byte)sample;
                destination[1] = (byte)(sample >> 8);
                destination[2] = (byte)(sample >> 16);
                break;
            case 4:
                BinaryPrimitives.WriteInt32LittleEndian(destination,
                    (int)Math.Clamp(Math.Round(value * 2147483648.0), int.MinValue, int.MaxValue));
                break;
        }
    }

    private static void FloatingFormatCheck(WaveFormat format, out bool floating, out bool integer)
    {
        var subtype = (format as WaveFormatExtensible)?.SubFormat;
        floating = format.Encoding is WaveFormatEncoding.IeeeFloat || subtype == FloatSubtype;
        integer = format.Encoding is WaveFormatEncoding.Pcm || subtype == PcmSubtype;
    }
}
