using System.Text.Json;
using System.Text.Json.Serialization;

namespace MultiSong.Core;

public enum EqualizerMode { Simple, Medium, Advanced }

public sealed record EqualizerBand(double Frequency, double GainDb, double Q);

public sealed class EqualizerPreset
{
    public const double MinimumGain = -12;
    public const double MaximumGain = 12;
    public const int MaximumJsonLength = 16_384;

    private static readonly double[] SimpleFrequencies = [100, 1_000, 10_000];
    private static readonly double[] MediumFrequencies = [31.5, 63, 125, 250, 500, 1_000, 2_000, 4_000, 8_000, 16_000];
    private static readonly double[] AdvancedFrequencies =
    [
        20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500,
        630, 800, 1_000, 1_250, 1_600, 2_000, 2_500, 3_150, 4_000, 5_000,
        6_300, 8_000, 10_000, 12_500, 16_000, 20_000
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<EqualizerMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public EqualizerMode Mode { get; init; }
    public double[] Gains { get; init; } = new double[SimpleFrequencies.Length];

    public static EqualizerPreset Flat(EqualizerMode mode) => new()
    {
        Mode = mode,
        Gains = new double[Frequencies(mode).Length]
    };

    public IReadOnlyList<EqualizerBand> GetBands()
    {
        Validate();
        double[] frequencies = Frequencies(Mode);
        double q = Mode switch
        {
            EqualizerMode.Simple => 0.4,
            EqualizerMode.Medium => 1.414,
            EqualizerMode.Advanced => 4.318,
            _ => throw new ArgumentOutOfRangeException(nameof(Mode))
        };
        return frequencies.Select((frequency, index) => new EqualizerBand(frequency, Gains[index], q)).ToArray();
    }

    public EqualizerPreset WithMode(EqualizerMode mode)
    {
        Validate();
        double[] originalFrequencies = Frequencies(Mode);
        double[] gains = Frequencies(mode).Select(frequency => Interpolate(frequency, originalFrequencies)).ToArray();
        return new EqualizerPreset { Mode = mode, Gains = gains };
    }

    public string Export()
    {
        Validate();
        return JsonSerializer.Serialize(new PresetFile(1, Mode, Gains), JsonOptions);
    }

    public static EqualizerPreset Import(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaximumJsonLength)
            throw new InvalidDataException("The preset file is too large.");

        var file = JsonSerializer.Deserialize<PresetFile>(json, JsonOptions);
        if (file is null || file.Version != 1)
            throw new InvalidDataException("The preset version is unsupported.");

        var preset = new EqualizerPreset { Mode = file.Mode, Gains = file.Gains };
        preset.Validate();
        return preset;
    }

    private void Validate()
    {
        if (Gains is null || Gains.Length != Frequencies(Mode).Length ||
            Gains.Any(gain => !double.IsFinite(gain) || gain < MinimumGain || gain > MaximumGain))
            throw new InvalidDataException("The preset has an invalid band count or gain.");
    }

    private double Interpolate(double frequency, double[] frequencies)
    {
        int index = Array.BinarySearch(frequencies, frequency);
        if (index >= 0)
            return Gains[index];
        int upper = ~index;
        if (upper == 0 || upper == frequencies.Length)
            return Gains[Math.Clamp(upper, 0, frequencies.Length - 1)];

        int lower = upper - 1;
        double position = Math.Log(frequency / frequencies[lower]) / Math.Log(frequencies[upper] / frequencies[lower]);
        return Gains[lower] + position * (Gains[upper] - Gains[lower]);
    }

    private static double[] Frequencies(EqualizerMode mode) => mode switch
    {
        EqualizerMode.Simple => SimpleFrequencies,
        EqualizerMode.Medium => MediumFrequencies,
        EqualizerMode.Advanced => AdvancedFrequencies,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private sealed record PresetFile(int Version, [property: JsonRequired] EqualizerMode Mode, [property: JsonRequired] double[] Gains);
}
