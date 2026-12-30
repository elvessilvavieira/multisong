using MultiSong.Core;

namespace MultiSong.WindowsAudio;

public sealed record OutputStatus(
    string EndpointId,
    double DriftPpm,
    double BufferedMs,
    long Underruns,
    bool Failed,
    float Peak,
    long LateRenderCallbacks);

public sealed record RouteDiagnostics(long CaptureGaps, long CoordinatedRestarts);

/// <summary>Routes a Windows playback endpoint to independently processed outputs.</summary>
public sealed class AudioRouter : IDisposable
{
    public const int MaximumDelayMs = 2000;

    private readonly object gate = new();
    private readonly Dictionary<string, SignalSettings> outputSettings = new(StringComparer.OrdinalIgnoreCase);
    private SignalSettings master = SignalSettings.Default;
    private RoutingSession? session;
    private bool correctClockDrift = true;
    private bool disposed;

    public bool IsRunning
    {
        get { lock (gate) return session is not null; }
    }

    public string? LastError
    {
        get { lock (gate) return session?.GetError(); }
    }

    public long CapturedFrames
    {
        get { lock (gate) return session?.CapturedFrames ?? 0; }
    }

    public bool IsSourceQuietForProbe
    {
        get { lock (gate) return session?.IsSourceQuietForProbe == true; }
    }

    public IReadOnlyList<string> ActiveOutputIds
    {
        get { lock (gate) return session?.GetOutputIds() ?? []; }
    }

    /// <summary>
    /// Captures the selected render endpoint by loopback. Assign Chrome or another
    /// source application to that endpoint in Windows Volume Mixer.
    /// </summary>
    public void Start(string sourceEndpointId, IReadOnlyCollection<string> outputEndpointIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceEndpointId);
        ArgumentNullException.ThrowIfNull(outputEndpointIds);
        var ids = outputEndpointIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ids.Length == 0)
            throw new ArgumentException("Select at least one playback output.", nameof(outputEndpointIds));
        if (ids.Contains(sourceEndpointId, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("The capture endpoint cannot also be a playback output.", nameof(outputEndpointIds));

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (session is not null)
                throw new InvalidOperationException("Stop the current route before starting a new one.");

            var activeOutputs = AudioEndpoints.ListOutputs()
                .Where(endpoint => ids.Contains(endpoint.Id, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            if (activeOutputs.Length != ids.Length)
                throw new InvalidOperationException("A selected playback output is no longer available.");

            var estimated = AudioEndpoints.GetEstimatedCompensation(activeOutputs);
            var settings = activeOutputs.ToDictionary(
                endpoint => endpoint.Id,
                endpoint => outputSettings.GetValueOrDefault(endpoint.Id)
                            ?? SignalSettings.Default with { DelayMs = estimated[endpoint.Id] });
            session = new RoutingSession(sourceEndpointId, activeOutputs, settings, master, correctClockDrift);
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            var previous = session;
            session = null;
            previous?.Dispose();
        }
    }

    public void SetMaster(float gain, IReadOnlyList<EqualizerBand> bands)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            master = UpdateSettings(master, gain, 0, bands);
            session?.SetMaster(master);
        }
    }

    /// <summary>Changes adaptive clock-rate correction without reopening streams or changing relative delays.</summary>
    public void SetClockDriftCorrection(bool enabled)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            correctClockDrift = enabled;
            session?.SetClockDriftCorrection(enabled);
        }
    }

    public void SetOutput(string outputEndpointId, float gain, double delayMs, IReadOnlyList<EqualizerBand> bands)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputEndpointId);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var current = outputSettings.GetValueOrDefault(outputEndpointId) ?? SignalSettings.Default;
            var settings = UpdateSettings(current, gain, delayMs, bands);
            outputSettings[outputEndpointId] = settings;
            session?.SetOutput(outputEndpointId, settings);
        }
    }

    public IReadOnlyList<OutputStatus> GetStatus()
    {
        lock (gate) return session?.GetStatus() ?? [];
    }

    public RouteDiagnostics? GetDiagnostics()
    {
        lock (gate) return session?.GetDiagnostics();
    }

    /// <summary>Temporarily replaces the captured source with silence and supplied probe audio.</summary>
    public IDisposable BeginProbeSession(bool bypassOutputDelay, CancellationTokenSource? yieldToSource = null)
    {
        lock (gate)
            return RequireSession().BeginProbeSession(bypassOutputDelay, yieldToSource);
    }

    /// <summary>
    /// Sends supplied mono audio to the chosen output or to all active outputs.
    /// Returns the monotonic Stopwatch timestamp at which the first probe frame enters the output buffers.
    /// </summary>
    public Task<long> PlayProbeAsync(float[] monoSamples, int sampleRate, string? outputId,
        CancellationToken cancellationToken)
    {
        lock (gate)
            return RequireSession().PlayProbeAsync(monoSamples, sampleRate, outputId, cancellationToken);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;

            disposed = true;
            Stop();
        }
    }

    private RoutingSession RequireSession()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return session ?? throw new InvalidOperationException("Start audio routing before running a probe.");
    }

    private static SignalSettings UpdateSettings(SignalSettings current, float gain, double delayMs,
        IReadOnlyList<EqualizerBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        if (!float.IsFinite(gain) || gain is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(gain));
        if (!double.IsFinite(delayMs) || delayMs is < 0 or > MaximumDelayMs)
            throw new ArgumentOutOfRangeException(nameof(delayMs));
        if (bands.Count > 31 || bands.Any(band =>
                !double.IsFinite(band.Frequency) || band.Frequency is < 10 or > 22000 ||
                !double.IsFinite(band.GainDb) || band.GainDb is < -24 or > 24 ||
                !double.IsFinite(band.Q) || band.Q is < 0.05 or > 20))
            throw new ArgumentException("The equalizer settings are out of range.", nameof(bands));

        return new(gain, delayMs, current.Bands.SequenceEqual(bands) ? current.Bands : bands.ToArray());
    }
}
