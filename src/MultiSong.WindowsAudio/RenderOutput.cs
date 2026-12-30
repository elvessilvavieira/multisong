using System.Diagnostics;
using MultiSong.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MultiSong.WindowsAudio;

internal sealed class RenderOutput : IWaveProvider, IDisposable
{
    private const double BufferTargetMs = 240;
    private const int LateCallbackMs = 100;
    private readonly MMDevice endpoint;
    private readonly WasapiOut output;
    private readonly EndpointFormat format;
    private readonly StereoBuffer queue = new(RoutingSession.SampleRate, capacityMs: 900, keepTimelineOnUnderrun: true);
    private readonly StereoEqualizer equalizer;
    private readonly StereoDelay delay;
    private readonly Func<int> getProbeMode;
    private readonly Func<bool> isClockDriftCorrectionEnabled;
    private readonly SustainedUnderrun recovery;
    private float[] readBuffer = [];
    private SignalSettings settings;
    private bool running;
    private bool rendered;
    private bool missingAudio;
    private int previousProbeMode;
    private long underruns;
    private long lateRenderCallbacks;
    private long previousCallbackAt;
    private int needsRecovery;
    private long submittedFrames;
    private float peak;
    private string? failure;

    public RenderOutput(MMDevice endpoint, SignalSettings settings, Func<int> getProbeMode,
        Func<bool> isClockDriftCorrectionEnabled)
    {
        this.endpoint = endpoint;
        this.settings = settings;
        this.getProbeMode = getProbeMode;
        this.isClockDriftCorrectionEnabled = isClockDriftCorrectionEnabled;
        Id = endpoint.ID;
        output = new WasapiOut(endpoint, AudioClientShareMode.Shared, true, 45);
        try
        {
            format = new EndpointFormat(output.OutputWaveFormat);
            equalizer = new StereoEqualizer(WaveFormat.SampleRate);
            delay = new StereoDelay(WaveFormat.SampleRate, AudioRouter.MaximumDelayMs);
            recovery = new SustainedUnderrun(WaveFormat.SampleRate * 160 / 1000);
            output.Init(this);
            output.PlaybackStopped += OnPlaybackStopped;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    public string Id { get; }
    public WaveFormat WaveFormat => format.Format;
    public string? Failure => Volatile.Read(ref failure);

    public void Start()
    {
        Volatile.Write(ref running, true);
        output.Play();
    }

    public void Append(ReadOnlySpan<float> frames) => queue.Append(frames);

    public void AppendAtResume(ReadOnlySpan<float> frames, long presentationTime) =>
        queue.AppendAtResume(frames, presentationTime);

    public bool TakeRecoveryRequest() => Interlocked.Exchange(ref needsRecovery, 0) != 0;

    public void SetSettings(SignalSettings values) => Volatile.Write(ref settings, values);

    public OutputStatus GetStatus()
    {
        var (buffered, drift) = queue.GetStatus();
        return new(Id, drift, buffered, Interlocked.Read(ref underruns), Failure is not null,
            Volatile.Read(ref peak), Interlocked.Read(ref lateRenderCallbacks));
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        var now = Stopwatch.GetTimestamp();
        if (rendered && previousCallbackAt != 0 &&
            now - previousCallbackAt > Stopwatch.Frequency * LateCallbackMs / 1000)
            Interlocked.Increment(ref lateRenderCallbacks);
        previousCallbackAt = now;

        var frameCount = count / WaveFormat.BlockAlign;
        var floatCount = frameCount * 2;
        if (readBuffer.Length < floatCount)
            readBuffer = new float[floatCount];
        var samples = readBuffer.AsSpan(0, floatCount);
        var firstSampleTime = queue.IsAwaitingResume ? EstimatePresentationTime() : 0;
        if (queue.Read(samples, WaveFormat.SampleRate, BufferTargetMs, out int missingFrames,
            firstSampleTime, isClockDriftCorrectionEnabled()))
            rendered = true;

        if (rendered)
        {
            if (missingFrames > 0 && !missingAudio)
                Interlocked.Increment(ref underruns);
            missingAudio = missingFrames > 0;
            if (recovery.Observe(missingFrames, frameCount))
                Interlocked.Exchange(ref needsRecovery, 1);
        }

        var values = Volatile.Read(ref settings);
        var probeMode = getProbeMode();
        if (previousProbeMode != probeMode)
        {
            delay.Reset();
            previousProbeMode = probeMode;
        }
        delay.Process(samples, probeMode == 2 ? 0 : values.DelayMs);
        var currentPeak = equalizer.Process(samples, probeMode == 0 ? values : SignalSettings.Default);
        Volatile.Write(ref peak, Math.Clamp(currentPeak, 0, 1));
        format.Encode(samples, buffer.AsSpan(offset, count));
        submittedFrames += frameCount;
        return count;
    }

    private long EstimatePresentationTime()
    {
        // NAudio reports the position consumed by the Windows stream, in bytes.
        // The samples already submitted ahead of that position precede this callback.
        var playedFrames = output.GetPosition() / WaveFormat.BlockAlign;
        var queuedFrames = Math.Clamp(submittedFrames - playedFrames, 0, WaveFormat.SampleRate / 4);
        return Stopwatch.GetTimestamp() + queuedFrames * Stopwatch.Frequency / WaveFormat.SampleRate;
    }

    public void Dispose()
    {
        Volatile.Write(ref running, false);
        output.PlaybackStopped -= OnPlaybackStopped;
        try { output.Dispose(); }
        finally { endpoint.Dispose(); }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs args)
    {
        if (Volatile.Read(ref running))
            Volatile.Write(ref failure, args.Exception?.Message ?? "The output stopped unexpectedly.");
    }
}
