using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using MultiSong.Calibration;
using MultiSong.Core;
using MultiSong.WindowsAudio;

namespace MultiSong.App;

internal sealed class MainViewModel : Bindable, IDisposable
{
    internal sealed record Choice<T>(T Key, string Name);
    private const string MasterTarget = "";
    private static readonly TimeSpan AutoProbeDeferral = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RouteSettlingTime = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(10);
    private const double AutomaticAdjustmentDeadbandMs = 2;
    private readonly AppSettings settings;
    private readonly AudioRouter router = new();
    private readonly AcousticCalibrator calibrator;
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer deviceTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private IReadOnlyList<AudioEndpoint> sources = [];
    private IReadOnlyList<AudioEndpoint> microphones = [];
    private IReadOnlyList<OutputViewModel> outputs = [];
    private IReadOnlyList<Choice<string>> equalizerTargets = [];
    private IReadOnlyList<Choice<EqualizerMode>> equalizerModes = [];
    private IReadOnlyList<EqualizerFader> equalizerFaders = [];
    private EqualizerPreset masterEqualizer;
    private string equalizerTarget = MasterTarget;
    private CancellationTokenSource? probeRun;
    private string? activeSource;
    private string[] activeOutputs = [];
    private string? statusKey;
    private RouteDiagnostics? diagnostics;
    private object[] statusArguments = [];
    private bool refreshingDevices;
    private bool rebuildingEqualizer;
    private bool wantsRouting;
    private bool disposed;
    private bool calibrationVerified;
    private DateTimeOffset nextAcousticCheck = DateTimeOffset.MaxValue;
    private DateTimeOffset nextRouteRetry;
    internal Task? AutomaticProbeTask { get; private set; }

    internal MainViewModel(AppSettings settings)
    {
        this.settings = settings;
        router.SetClockDriftCorrection(settings.CorrectClockDrift);
        masterEqualizer = SettingsStore.ReadEqualizer(settings.MasterEqualizer);
        calibrator = new AcousticCalibrator(router);
        saveTimer.Tick += (_, _) => SaveSettings();
        statusTimer.Tick += (_, _) => UpdateTelemetry();
        deviceTimer.Tick += (_, _) => CheckDevicesAndSync();
        RebuildEqualizerChoices();
        RebuildEqualizerFaders();
    }

    internal void Initialize()
    {
        RefreshDevices();
        statusTimer.Start();
        deviceTimer.Start();
    }

    public IReadOnlyList<Localizer.LanguageOption> Languages => Localizer.Languages;

    public string Language
    {
        get => Localizer.Current.Code;
        set
        {
            if (string.IsNullOrEmpty(value) || value == Language)
                return;
            Localizer.SetLanguage(value);
            settings.Language = Language;
            Notify();
            RebuildEqualizerChoices();
            RebuildEqualizerFaders();
            foreach (var output in outputs)
                output.RefreshLocalization();
            Notify(nameof(MasterVolumeText));
            Notify(nameof(RouteDetails));
            NotifyRouteState();
            ScheduleSave();
        }
    }

    public IReadOnlyList<AudioEndpoint> Sources => sources;
    public IReadOnlyList<AudioEndpoint> Microphones => microphones;
    public IReadOnlyList<OutputViewModel> Outputs => outputs;
    public bool NoOutputs => outputs.Count == 0;

    public string? SourceId
    {
        get => settings.SourceId;
        set
        {
            if (refreshingDevices || settings.SourceId == value)
                return;
            settings.SourceId = value;
            Notify();
            ScheduleSave();
            ReconcileRouting();
        }
    }

    public string? MicrophoneId
    {
        get => settings.MicrophoneId;
        set
        {
            if (refreshingDevices || settings.MicrophoneId == value)
                return;
            settings.MicrophoneId = value;
            Notify();
            ScheduleSave();
            MarkCalibrationUnverified();
        }
    }

    public bool MaintainAcousticSync
    {
        get => settings.MaintainAcousticSync;
        set
        {
            if (value == settings.MaintainAcousticSync)
                return;
            settings.MaintainAcousticSync = value;
            nextAcousticCheck = value ? DateTimeOffset.UtcNow + RouteSettlingTime : DateTimeOffset.MaxValue;
            Notify();
            ScheduleSave();
        }
    }

    public bool CorrectClockDrift
    {
        get => settings.CorrectClockDrift;
        set
        {
            if (value == settings.CorrectClockDrift)
                return;
            router.SetClockDriftCorrection(value);
            settings.CorrectClockDrift = value;
            Notify();
            ScheduleSave();
        }
    }

    public double MasterVolume
    {
        get => settings.MasterVolume;
        set
        {
            if (Math.Abs(value - settings.MasterVolume) < 0.01)
                return;
            settings.MasterVolume = value;
            Notify();
            Notify(nameof(MasterVolumeText));
            ApplyMaster();
            ScheduleSave();
        }
    }

    public string MasterVolumeText => $"{MasterVolume:0}%";
    public bool IsBusy => probeRun is not null;
    public bool CanEdit => !IsBusy;
    public string RoutingAction => Localizer.Format(wantsRouting ? "Stop" : "Start");
    public string RouteDetails => diagnostics is { } live
        ? Localizer.Format("RouteDiagnostics", live.CaptureGaps, live.CoordinatedRestarts)
        : "";
    public string StatusText
    {
        get
        {
            if (statusKey is not null)
                return Localizer.Format(statusKey, statusArguments);
            return router.IsRunning ? Localizer.Format("Routing", activeOutputs.Length) : Localizer.Format("Idle");
        }
    }

    public IReadOnlyList<Choice<string>> EqualizerTargets => equalizerTargets;
    public IReadOnlyList<Choice<EqualizerMode>> EqualizerModes => equalizerModes;
    public IReadOnlyList<EqualizerFader> EqualizerFaders => equalizerFaders;

    public string EqualizerTarget
    {
        get => equalizerTarget;
        set
        {
            if (rebuildingEqualizer || value is null || !Set(ref equalizerTarget, value))
                return;
            RebuildEqualizerFaders();
        }
    }

    public EqualizerMode EqualizerMode
    {
        get => CurrentPreset.Mode;
        set
        {
            if (rebuildingEqualizer || value == CurrentPreset.Mode)
                return;
            SetCurrentPreset(CurrentPreset.WithMode(value));
            RebuildEqualizerFaders();
        }
    }

    private EqualizerPreset CurrentPreset => FindEqualizerOutput()?.Equalizer ?? masterEqualizer;
    private OutputViewModel? FindEqualizerOutput() => outputs.FirstOrDefault(output => output.Id == equalizerTarget);

    internal void ResetPreset()
    {
        SetCurrentPreset(EqualizerPreset.Flat(EqualizerMode));
        RebuildEqualizerFaders();
    }

    internal string ExportPreset() => CurrentPreset.Export();

    internal void ImportPreset(string json)
    {
        SetCurrentPreset(EqualizerPreset.Import(json));
        RebuildEqualizerFaders();
    }

    private void RebuildEqualizerChoices()
    {
        rebuildingEqualizer = true;
        try
        {
            if (!outputs.Any(output => output.Id == equalizerTarget))
                equalizerTarget = MasterTarget;
            equalizerTargets = [new(MasterTarget, Localizer.Format("Master")),
                .. outputs.Select(output => new Choice<string>(output.Id, output.Name))];
            equalizerModes = Enum.GetValues<EqualizerMode>()
                .Select(mode => new Choice<EqualizerMode>(mode, Localizer.Format(mode.ToString()))).ToArray();
            Notify(nameof(EqualizerTargets));
            Notify(nameof(EqualizerModes));
            Notify(nameof(EqualizerTarget));
            Notify(nameof(EqualizerMode));
        }
        finally
        {
            rebuildingEqualizer = false;
        }
    }

    private void RebuildEqualizerFaders()
    {
        var preset = CurrentPreset;
        var bands = preset.GetBands();
        equalizerFaders = bands.Select((band, index) => new EqualizerFader(
            band.Frequency, band.GainDb, gain => SetBandGain(index, gain))).ToArray();
        Notify(nameof(EqualizerFaders));
        Notify(nameof(EqualizerMode));
    }

    private void CheckDevicesAndSync()
    {
        RefreshDevices();
        if (!IsBusy && MaintainAcousticSync && wantsRouting && router.IsRunning &&
            router.LastError is null && router.IsSourceQuietForProbe && activeOutputs.Length >= 2 && HasBundledProbe &&
            microphones.Any(input => input.Id == MicrophoneId && !input.IsBluetooth) &&
            DateTimeOffset.UtcNow >= nextAcousticCheck)
        {
            nextAcousticCheck = DateTimeOffset.MaxValue;
            AutomaticProbeTask = RunProbeAsync(calibrate: true, automatic: true);
        }
    }

    private void SetBandGain(int index, double gain)
    {
        var preset = CurrentPreset;
        var gains = (double[])preset.Gains.Clone();
        gains[index] = gain;
        SetCurrentPreset(new EqualizerPreset { Mode = preset.Mode, Gains = gains });
    }

    private void SetCurrentPreset(EqualizerPreset preset)
    {
        if (FindEqualizerOutput() is { } output)
        {
            output.Equalizer = preset;
            return;
        }
        masterEqualizer = preset;
        settings.MasterEqualizer = preset.Export();
        ApplyMaster();
        ScheduleSave();
    }

    internal void RefreshDevices(bool force = false)
    {
        if (IsBusy || disposed)
            return;
        IReadOnlyList<AudioEndpoint> latestOutputs;
        IReadOnlyList<AudioEndpoint> latestMicrophones;
        try
        {
            latestOutputs = AudioEndpoints.ListOutputs();
            latestMicrophones = AudioEndpoints.ListInputs();
        }
        catch (Exception exception) when (IsAudioFailure(exception))
        {
            Debug.WriteLine(exception);
            if (force || sources.Count == 0)
                SetStatus("DevicesFailed");
            return;
        }

        bool outputsChanged = !sources.SequenceEqual(latestOutputs);
        bool microphonesChanged = !microphones.SequenceEqual(latestMicrophones);
        if (outputsChanged || microphonesChanged)
        {
            refreshingDevices = true;
            try
            {
                if (outputsChanged)
                    RefreshOutputs(latestOutputs);
                if (microphonesChanged)
                    RefreshMicrophones(latestMicrophones);
            }
            finally
            {
                refreshingDevices = false;
            }
        }

        if (force && !wantsRouting)
            SetStatus(null);
        bool routeFailed = router.LastError is not null;
        if (wantsRouting && (outputsChanged || force ||
            (DateTimeOffset.UtcNow >= nextRouteRetry && (!router.IsRunning || routeFailed))))
        {
            nextRouteRetry = DateTimeOffset.UtcNow + ReconnectInterval;
            ReconcileRouting(force || routeFailed);
        }
    }

    private void RefreshOutputs(IReadOnlyList<AudioEndpoint> available)
    {
        RebindBluetoothOutputs(available);
        bool selectInitialPair = !settings.OutputSelectionSaved && available.Count(endpoint => endpoint.IsBluetooth) == 2;
        sources = available;
        outputs = available.Select(endpoint =>
        {
            if (!settings.Outputs.TryGetValue(endpoint.Id, out var outputSettings))
            {
                outputSettings = new OutputSettings();
                settings.Outputs.Add(endpoint.Id, outputSettings);
            }

            if (endpoint.BluetoothContainer is { } container && outputSettings.BluetoothContainer != container)
            {
                outputSettings.BluetoothContainer = container;
                ScheduleSave();
            }
            if (selectInitialPair && endpoint.IsBluetooth)
                outputSettings.Selected = true;
            return new OutputViewModel(endpoint, outputSettings, OutputChanged);
        }).ToArray();
        if (selectInitialPair)
        {
            settings.OutputSelectionSaved = true;
            ScheduleSave();
        }

        if (settings.SourceId is null)
        {
            settings.SourceId = available.FirstOrDefault(endpoint =>
                endpoint.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))?.Id;
        }

        Notify(nameof(Sources));
        Notify(nameof(SourceId));
        Notify(nameof(Outputs));
        Notify(nameof(NoOutputs));
        RebuildEqualizerChoices();
        RebuildEqualizerFaders();
        ApplyOutputs();
    }

    private void RebindBluetoothOutputs(IReadOnlyList<AudioEndpoint> available)
    {
        var activeIds = available.Select(endpoint => endpoint.Id).ToHashSet(StringComparer.Ordinal);
        var containers = available.Where(endpoint => endpoint.BluetoothContainer.HasValue)
            .GroupBy(endpoint => endpoint.BluetoothContainer);
        foreach (var group in containers.Where(group => group.Count() == 1))
        {
            var endpoint = group.Single();
            var previous = settings.Outputs.Where(entry => !activeIds.Contains(entry.Key) &&
                entry.Value.BluetoothContainer == group.Key).Take(2).ToArray();
            if (previous.Length != 1 || settings.Outputs.ContainsKey(endpoint.Id))
                continue;

            var (oldId, previousSettings) = previous[0];
            settings.Outputs.Remove(oldId);
            settings.Outputs.Add(endpoint.Id, previousSettings);
            if (settings.SourceId == oldId)
                settings.SourceId = endpoint.Id;
            foreach (var profile in settings.Calibrations)
            {
                if (profile.Delays.Remove(oldId, out var delay))
                    profile.Delays.TryAdd(endpoint.Id, delay);
            }
            ScheduleSave();
        }
    }

    private void RefreshMicrophones(IReadOnlyList<AudioEndpoint> available)
    {
        microphones = available;
        if (!available.Any(input => input.Id == settings.MicrophoneId))
        {
            settings.MicrophoneId = available.FirstOrDefault(input => input.IsDefault && !input.IsBluetooth)?.Id ??
                available.FirstOrDefault(input => !input.IsBluetooth)?.Id;
        }
        Notify(nameof(Microphones));
        Notify(nameof(MicrophoneId));
    }

    private void OutputChanged(OutputViewModel output, bool selectionChanged)
    {
        if (selectionChanged)
            settings.OutputSelectionSaved = true;
        ApplyOutputs();
        ScheduleSave();
        if (selectionChanged)
            ReconcileRouting();
    }

    internal void ToggleRouting()
    {
        if (wantsRouting)
        {
            wantsRouting = false;
            StopRouter();
            SetStatus(null);
            return;
        }

        if (!ValidateRoute())
            return;
        wantsRouting = true;
        if (!ReconcileRouting())
        {
            wantsRouting = false;
            NotifyRouteState();
        }
    }

    private bool ReconcileRouting(bool force = false)
    {
        if (!wantsRouting)
            return false;
        if (!ValidateRoute())
        {
            StopRouter();
            return false;
        }

        var wantedOutputs = outputs.Where(output => output.Selected).Select(output => output.Id).ToArray();
        if (!force && router.IsRunning && SourceId == activeSource &&
            wantedOutputs.ToHashSet(StringComparer.Ordinal).SetEquals(activeOutputs))
            return true;

        try
        {
            StopRouter();
            calibrationVerified = false;
            ApplyMaster();
            ApplyOutputs();
            router.Start(SourceId!, wantedOutputs);
            activeSource = SourceId;
            activeOutputs = wantedOutputs;
            nextAcousticCheck = DateTimeOffset.UtcNow + RouteSettlingTime;
            SetStatus(null);
            return true;
        }
        catch (PlaybackEndpointException exception)
        {
            Debug.WriteLine(exception);
            var failedOutput = outputs.FirstOrDefault(output => output.Id == exception.EndpointId);
            var simultaneousBluetooth = exception.WindowsCouldNotCreateStream &&
                failedOutput?.Endpoint.IsBluetooth == true &&
                outputs.Count(output => output.Selected && output.Endpoint.IsBluetooth) > 1;
            SetStatus(simultaneousBluetooth ? "BluetoothRouteFailed" : "OutputRouteFailed",
                exception.EndpointName, $"0x{exception.HResult:X8}");
            return false;
        }
        catch (Exception exception) when (IsAudioFailure(exception))
        {
            Debug.WriteLine(exception);
            SetStatus("RouteFailed");
            return false;
        }
    }

    private bool ValidateRoute()
    {
        if (!sources.Any(source => source.Id == SourceId))
        {
            SetStatus("SourceRequired");
            return false;
        }
        if (outputs.All(output => !output.Selected))
        {
            SetStatus("OutputsRequired");
            return false;
        }
        if (outputs.Any(output => output.Selected && output.Id == SourceId))
        {
            SetStatus("SourceConflict");
            return false;
        }
        return true;
    }

    private void StopRouter()
    {
        router.Stop();
        Set(ref diagnostics, null, nameof(RouteDetails));
        activeSource = null;
        activeOutputs = [];
        foreach (var output in outputs)
            output.UpdateStatus(null);
        NotifyRouteState();
    }

    private void ApplyMaster()
    {
        router.SetMaster((float)(MasterVolume / 100), masterEqualizer.GetBands());
    }

    private void ApplyOutputs()
    {
        var selected = outputs.Where(output => output.Selected).ToArray();
        var ids = selected.Select(output => output.Id).ToHashSet(StringComparer.Ordinal);
        var profile = settings.Calibrations.FindLast(item => ids.SetEquals(item.Delays.Keys));
        var delays = profile?.Delays ?? AudioEndpoints.GetEstimatedCompensation(selected.Select(output => output.Endpoint).ToArray());
        double earliest = selected.Select(output => delays.GetValueOrDefault(output.Id) + output.ManualTrim)
            .DefaultIfEmpty(0).Min();
        double shift = -Math.Min(earliest, 0);
        foreach (var output in outputs)
        {
            double automatic = delays.GetValueOrDefault(output.Id);
            double applied = output.Selected ? Math.Clamp(automatic + output.ManualTrim + shift, 0, AudioRouter.MaximumDelayMs) : 0;
            output.SetCompensation(automatic, profile is not null && output.Selected, calibrationVerified, applied);
            router.SetOutput(output.Id, (float)(output.Volume / 100), applied, output.Equalizer.GetBands());
        }
    }

    private void UpdateTelemetry()
    {
        if (!router.IsRunning)
            return;
        Set(ref diagnostics, router.GetDiagnostics(), nameof(RouteDetails));
        var statuses = router.GetStatus().ToDictionary(status => status.EndpointId, StringComparer.Ordinal);
        foreach (var output in outputs.Where(output => output.Selected))
            output.UpdateStatus(statuses.GetValueOrDefault(output.Id));
        if (!IsBusy && (router.LastError is not null || statuses.Values.Any(status => status.Failed)))
        {
            if (calibrationVerified)
                MarkCalibrationUnverified();
            SetStatus("RouteInterrupted");
        }
    }

    private void MarkCalibrationUnverified()
    {
        calibrationVerified = false;
        if (router.IsRunning)
            ApplyOutputs();
        nextAcousticCheck = DateTimeOffset.UtcNow + RouteSettlingTime;
    }

    internal bool HasBundledProbe => File.Exists(BundledProbePath);
    public bool NeedsTestWave => !HasBundledProbe;
    internal bool HasAlternateProbe => File.Exists(settings.ProbePath);
    internal void SetAlternateProbe(string path)
    {
        settings.ProbePath = path;
        ScheduleSave();
    }
    private static string BundledProbePath => Path.Combine(AppContext.BaseDirectory, "Assets", "sync-probe.wav");

    internal async Task RunProbeAsync(bool calibrate, bool automatic = false)
    {
        if (IsBusy || !ValidateRoute())
            return;
        if (automatic && !router.IsSourceQuietForProbe)
        {
            nextAcousticCheck = DateTimeOffset.UtcNow + AutoProbeDeferral;
            return;
        }
        string? microphoneId = MicrophoneId;
        if (calibrate && !microphones.Any(microphone => microphone.Id == microphoneId))
        {
            SetStatus("MicrophoneRequired");
            return;
        }

        var outputIds = outputs.Where(output => output.Selected).Select(output => output.Id).ToArray();
        if (calibrate && outputIds.Length < 2)
        {
            SetStatus("CalibrationOutputsRequired");
            return;
        }
        string? asset = HasBundledProbe ? BundledProbePath : settings.ProbePath;
        if (!calibrate)
        {
            string separateTest = Path.Combine(AppContext.BaseDirectory, "Assets", "sync-test.wav");
            if (File.Exists(separateTest))
                asset = separateTest;
        }
        if (!File.Exists(asset))
        {
            SetStatus("ProbeMissing");
            return;
        }

        bool temporaryRoute = !wantsRouting;
        if (temporaryRoute)
            wantsRouting = true;
        if (!ReconcileRouting())
        {
            if (temporaryRoute)
                wantsRouting = false;
            NotifyRouteState();
            return;
        }

        using var cancellation = new CancellationTokenSource();
        probeRun = cancellation;
        if (calibrate)
            nextAcousticCheck = DateTimeOffset.MaxValue;
        Trace.TraceInformation(automatic ? "MultiSong automatic acoustic check began during a pause." :
            "MultiSong user-requested audio probe began.");
        SetStatus(automatic ? "AutoChecking" : calibrate ? "Calibrating" : "Testing");
        try
        {
            if (!calibrate)
            {
                await calibrator.PlayTestAsync(asset!, cancellation.Token);
                SetStatus("TestFinished");
                return;
            }

            var result = await calibrator.CalibrateAsync(outputIds, microphoneId!, asset!, cancellation.Token,
                quickCheck: automatic, yieldToSource: automatic ? cancellation : null);
            cancellation.Token.ThrowIfCancellationRequested();
            var offsets = result.Outputs.ToDictionary(item => item.OutputId, item => item.AddedDelayMs, StringComparer.Ordinal);
            var ids = outputIds.ToHashSet(StringComparer.Ordinal);
            var previous = settings.Calibrations.FindLast(item => ids.SetEquals(item.Delays.Keys));
            if (!automatic || previous is null ||
                offsets.Any(item => Math.Abs(item.Value - previous.Delays[item.Key]) >= AutomaticAdjustmentDeadbandMs))
            {
                settings.Calibrations.RemoveAll(item => ids.SetEquals(item.Delays.Keys));
                settings.Calibrations.Add(new CalibrationProfile { Delays = offsets });
                ScheduleSave();
            }
            calibrationVerified = true;
            ApplyOutputs();
            SetStatus("CalibrationFinished", result.MaximumJitterMs);
        }
        catch (Exception exception) when (cancellation.IsCancellationRequested &&
            exception is OperationCanceledException or InvalidOperationException)
        {
            if (automatic && !router.IsSourceQuietForProbe)
            {
                nextAcousticCheck = DateTimeOffset.UtcNow + AutoProbeDeferral;
                SetStatus(null);
            }
            else
            {
                SetStatus("Cancelled");
            }
        }
        catch (CalibrationSignalException exception)
        {
            Debug.WriteLine(exception);
            if (exception.Reason == CalibrationFailure.RouteInterrupted && calibrationVerified)
                MarkCalibrationUnverified();
            if (exception.Reason == CalibrationFailure.NotDetected && exception.MissedOutputs.Count > 0)
            {
                var names = exception.MissedOutputs.Select(id =>
                    outputs.FirstOrDefault(output => output.Id == id)?.Name ?? id);
                SetStatus("ProbeMissingOutputs", string.Join(", ", names));
            }
            else SetStatus(exception.Reason switch
            {
                CalibrationFailure.NotDetected => "ProbeNotDetected",
                CalibrationFailure.Unstable => "ProbeUnstable",
                _ => "ProbeRouteLost"
            });
        }
        catch (Exception exception) when (IsAudioFailure(exception))
        {
            Debug.WriteLine(exception);
            SetStatus(calibrate ? "CalibrationFailed" : "TestFailed");
        }
        finally
        {
            probeRun = null;
            if (temporaryRoute)
            {
                wantsRouting = false;
                StopRouter();
            }
            NotifyRouteState();
        }
    }

    internal void CancelProbe() => probeRun?.Cancel();

    internal void SetStatus(string? key, params object[] arguments)
    {
        statusKey = key;
        statusArguments = arguments;
        NotifyRouteState();
    }

    private void NotifyRouteState()
    {
        Notify(nameof(StatusText));
        Notify(nameof(RoutingAction));
        Notify(nameof(IsBusy));
        Notify(nameof(CanEdit));
    }

    private void ScheduleSave()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void SaveSettings()
    {
        saveTimer.Stop();
        try
        {
            SettingsStore.Save(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception);
            SetStatus("SettingsFailed");
        }
    }

    private static bool IsAudioFailure(Exception exception) => exception is ArgumentException or
        InvalidOperationException or System.Runtime.InteropServices.ExternalException or
        IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or TimeoutException or AggregateException;

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        deviceTimer.Stop();
        statusTimer.Stop();
        SaveSettings();
        router.Dispose();
    }
}

internal sealed class EqualizerFader(double frequency, double gain, Action<double> change) : Bindable
{
    private double value = gain;
    public string FrequencyText => frequency < 1000 ? $"{frequency:0}" : $"{frequency / 1000:0.##}k";
    public string GainText => $"{Gain:+0.#;-0.#;0} dB";

    public double Gain
    {
        get => value;
        set
        {
            if (!Set(ref this.value, value))
                return;
            Notify(nameof(GainText));
            change(value);
        }
    }
}
