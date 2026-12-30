using MultiSong.Core;
using MultiSong.WindowsAudio;

namespace MultiSong.App;

internal sealed class OutputViewModel(AudioEndpoint endpoint, OutputSettings settings,
    Action<OutputViewModel, bool> changed) : Bindable
{
    private EqualizerPreset equalizer = SettingsStore.ReadEqualizer(settings.Equalizer);
    private double automaticDelay;
    private bool measured;
    private bool measurementVerified;
    private double appliedDelay;
    private double peak;
    private OutputStatus? status;

    internal AudioEndpoint Endpoint { get; } = endpoint;
    public string Id => Endpoint.Id;
    public string Name => Endpoint.Name;

    public bool Selected
    {
        get => settings.Selected;
        set
        {
            if (settings.Selected == value)
                return;
            settings.Selected = value;
            Notify();
            changed(this, true);
        }
    }

    public double Volume
    {
        get => settings.Volume;
        set
        {
            if (Math.Abs(settings.Volume - value) < 0.01)
                return;
            settings.Volume = value;
            Notify();
            Notify(nameof(VolumeText));
            changed(this, false);
        }
    }

    public string VolumeText => $"{Volume:0}%";

    public int ManualTrim
    {
        get => settings.ManualTrim;
        set
        {
            int trim = Math.Clamp(value, -500, 500);
            if (settings.ManualTrim == trim)
                return;
            settings.ManualTrim = trim;
            Notify();
            Notify(nameof(ManualTrimText));
            changed(this, false);
        }
    }

    public string ManualTrimText => $"{ManualTrim:+0;-0;0} ms";
    public string AutomaticText => $"{automaticDelay:0.#} ms · {Localizer.Format(DelayLabel)}";
    private string DelayLabel => !measured ? "EstimateLabel" : measurementVerified ? "MeasuredLabel" : "SavedDelayLabel";
    public string AppliedText => $"{appliedDelay:0.#} ms";
    public double Peak => peak;
    public string EngineDetails => status switch
    {
        { Failed: true } => Localizer.Format("FailedLabel"),
        { } live => Localizer.Format("EngineDetails", live.DriftPpm, live.BufferedMs, live.Underruns,
            live.LateRenderCallbacks),
        _ => ""
    };

    internal EqualizerPreset Equalizer
    {
        get => equalizer;
        set
        {
            equalizer = value;
            settings.Equalizer = value.Export();
            changed(this, false);
        }
    }

    internal void SetCompensation(double automatic, bool isMeasured, bool isVerified, double applied)
    {
        automaticDelay = automatic;
        measured = isMeasured;
        measurementVerified = isVerified;
        appliedDelay = applied;
        Notify(nameof(AutomaticText));
        Notify(nameof(AppliedText));
    }

    internal void UpdateStatus(OutputStatus? updated)
    {
        status = updated;
        peak = Math.Clamp(updated?.Peak ?? 0, 0, 1);
        Notify(nameof(Peak));
        Notify(nameof(EngineDetails));
    }

    internal void RefreshLocalization()
    {
        Notify(nameof(VolumeText));
        Notify(nameof(ManualTrimText));
        Notify(nameof(AutomaticText));
        Notify(nameof(AppliedText));
        Notify(nameof(EngineDetails));
    }
}
