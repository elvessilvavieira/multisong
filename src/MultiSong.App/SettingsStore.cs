using System.IO;
using System.Text.Json;
using MultiSong.Core;
using MultiSong.WindowsAudio;

namespace MultiSong.App;

internal sealed class AppSettings
{
    public string Language { get; set; } = "en";
    public string? SourceId { get; set; }
    public string? MicrophoneId { get; set; }
    public string? ProbePath { get; set; }
    public bool MaintainAcousticSync { get; set; }
    public bool CorrectClockDrift { get; set; } = true;
    public double MasterVolume { get; set; } = 80;
    public string? MasterEqualizer { get; set; }
    public bool OutputSelectionSaved { get; set; }
    public Dictionary<string, OutputSettings> Outputs { get; set; } = new(StringComparer.Ordinal);
    public List<CalibrationProfile> Calibrations { get; set; } = [];
}

internal sealed class OutputSettings
{
    public Guid? BluetoothContainer { get; set; }
    public bool Selected { get; set; }
    public double Volume { get; set; } = 75;
    public int ManualTrim { get; set; }
    public string? Equalizer { get; set; }
}

internal sealed class CalibrationProfile
{
    public Dictionary<string, double> Delays { get; set; } = new(StringComparer.Ordinal);
}

internal static class SettingsStore
{
    private static readonly string StorageFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiSong");
    private static readonly string SettingsPath = Path.Combine(StorageFolder, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private const int MaximumDocumentSize = 1_000_000;

    internal static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath) || new FileInfo(SettingsPath).Length > MaximumDocumentSize)
                return new AppSettings();

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            settings.MasterVolume = NormalizeVolume(settings.MasterVolume, 80);
            settings.Outputs ??= new Dictionary<string, OutputSettings>(StringComparer.Ordinal);
            settings.Calibrations ??= [];
            foreach (var entry in settings.Outputs.ToArray())
            {
                if (entry.Value is null)
                {
                    settings.Outputs.Remove(entry.Key);
                    continue;
                }
                entry.Value.Volume = NormalizeVolume(entry.Value.Volume, 75);
                entry.Value.ManualTrim = Math.Clamp(entry.Value.ManualTrim, -500, 500);
            }
            settings.Calibrations.RemoveAll(profile => profile?.Delays is null || profile.Delays.Count < 2 ||
                profile.Delays.Values.Any(delay => !double.IsFinite(delay) || delay < 0 || delay > AudioRouter.MaximumDelayMs));
            return settings;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    internal static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(StorageFolder);
        string temporaryPath = Path.Combine(StorageFolder, $".settings-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporaryPath, SettingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    internal static EqualizerPreset ReadEqualizer(string? json)
    {
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                return EqualizerPreset.Import(json);
            }
            catch (Exception exception) when (exception is ArgumentException or FormatException or
                JsonException or InvalidDataException or NotSupportedException)
            {
            }
        }
        return EqualizerPreset.Flat(EqualizerMode.Medium);
    }

    private static double NormalizeVolume(double volume, double fallback)
    {
        return double.IsFinite(volume) ? Math.Clamp(volume, 0, 100) : fallback;
    }
}
