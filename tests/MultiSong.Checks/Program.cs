using System.Globalization;
using System.Text.Json;
using MultiSong.Core;

var checks = new (string Name, Action Run)[]
{
    ("EQ modes use ordered band centers", CheckBandCenters),
    ("EQ presets round-trip in a decimal-comma locale", CheckPresetRoundTrip),
    ("Mode changes retain shared band centers", CheckConversion),
    ("Preset import rejects malformed and out-of-range values", CheckInvalidPresets),
    ("Calibration matches across sample rates and polarity", CalibrationChecks.FindsOffsetAcrossSampleRates),
    ("Calibration rejects silence and ambiguous arrivals", CalibrationChecks.RejectsSilenceAndAmbiguousOffset),
    ("Calibration keeps agreeing passes and discards a Bluetooth timing jump", CalibrationChecks.FindStablePasses),
    ("Calibration rejects competing timing groups", CalibrationChecks.RejectCompetingPasses),
    ("Bundled click and bong form a recognizable acoustic probe", CalibrationChecks.MatchesBundledProbe),
    ("Resampling retains channel values and clears a discontinuity", AudioBufferChecks.RetainsChannelValues),
    ("Elastic buffer compensates a sustained clock mismatch", AudioBufferChecks.FollowsClockMismatch),
    ("Continuous correction can be toggled without flushing or changing playback position", AudioBufferChecks.TogglesClockCorrectionDuringPlayback),
    ("A brief render underrun preserves the source timeline", AudioBufferChecks.BriefUnderrunKeepsTimeline),
    ("A coordinated recovery requires sustained starvation", AudioBufferChecks.RecoversOnlyFromSustainedStarvation),
    ("Source pauses preserve a healthy route and armed recovery marks the first fresh frame", AudioBufferChecks.DetectsTheFirstResumedFrame),
    ("Two output callback cadences share a resume boundary", AudioBufferChecks.ResumesOnCommonTimeline),
    ("A late output joins the current source frame and does not replay stale audio", AudioBufferChecks.JoinsAfterResumeBoundary)
};

var failures = 0;
foreach (var check in checks)
{
    try
    {
        check.Run();
        Console.WriteLine($"PASS {check.Name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {check.Name}. {error.Message}");
    }
}

return failures == 0 ? 0 : 1;

static void CheckBandCenters()
{
    var expected = new[] { (EqualizerMode.Simple, 3), (EqualizerMode.Medium, 10), (EqualizerMode.Advanced, 31) };
    foreach (var (mode, count) in expected)
    {
        var bands = EqualizerPreset.Flat(mode).GetBands();
        Require(bands.Count == count, "Wrong number of bands.");
        Require(bands.All(band => band.GainDb == 0 && band.Q > 0), "Expected flat bands with positive Q.");
        Require(bands.Select(band => band.Frequency).SequenceEqual(
            bands.Select(band => band.Frequency).Distinct().Order()), "Centers must be ascending and unique.");
    }
}

static void CheckPresetRoundTrip()
{
    var previous = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
        var preset = new EqualizerPreset { Mode = EqualizerMode.Simple, Gains = [1.25, -3.5, 0] };
        string json = preset.Export();
        Require(json.Contains("1.25", StringComparison.Ordinal), "Preset must use JSON decimal notation.");
        var restored = EqualizerPreset.Import(json);
        Require(restored.Mode == preset.Mode && restored.Gains.SequenceEqual(preset.Gains), "Export did not round-trip.");
    }
    finally
    {
        CultureInfo.CurrentCulture = previous;
    }
}

static void CheckConversion()
{
    var preset = new EqualizerPreset { Mode = EqualizerMode.Simple, Gains = [3, 1, -4] };
    var bands = preset.WithMode(EqualizerMode.Advanced).GetBands();
    Require(bands.Single(band => band.Frequency == 100).GainDb == 3, "100 Hz gain changed.");
    Require(bands.Single(band => band.Frequency == 1_000).GainDb == 1, "1 kHz gain changed.");
    Require(bands.Single(band => band.Frequency == 10_000).GainDb == -4, "10 kHz gain changed.");
    double interpolated = bands.Single(band => band.Frequency == 500).GainDb;
    Require(interpolated is > 1 and < 3, "Intermediate band must be interpolated.");
}

static void CheckInvalidPresets()
{
    string[] invalid =
    [
        """{"version":2,"mode":"simple","gains":[0,0,0]}""",
        """{"version":1,"gains":[0,0,0]}""",
        """{"version":1,"mode":"simple","gains":[0,0]}""",
        """{"version":1,"mode":"simple","gains":[0,0,13]}""",
        """{"version":1,"mode":"advanced","gains":null}""",
        """{"version":1,"mode":8,"gains":[0,0,0]}""",
        new string(' ', EqualizerPreset.MaximumJsonLength + 1)
    ];
    foreach (string content in invalid)
    {
        try
        {
            EqualizerPreset.Import(content);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            continue;
        }
        throw new InvalidOperationException("An invalid preset was accepted.");
    }
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
