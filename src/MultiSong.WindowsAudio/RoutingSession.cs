using System.Diagnostics;
using System.Runtime.InteropServices;
using MultiSong.Core.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MultiSong.WindowsAudio;

internal sealed class RoutingSession : IDisposable
{
    internal const int SampleRate = 48000;
    private const int PumpBlockFrames = SampleRate / 50;
    private const double CaptureTargetMs = 200;
    private const int ResumeLeadMs = 265;
    private const int AutomaticProbeQuietFrames = SampleRate * 10;

    private readonly object probeGate = new();
    private readonly ManualResetEvent shutdown = new(false);
    private readonly Dictionary<string, RenderOutput> outputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly StereoEqualizer masterEqualizer = new(SampleRate);
    private readonly SourceResumeDetector resumeDetector = new();
    private MMDevice? sourceEndpoint;
    private WasapiCapture? capture;
    private EndpointFormat? captureFormat;
    private StereoBuffer? captureBuffer;
    private Thread? pumpThread;
    private SignalSettings masterSettings;
    private float[] decoded = [];
    private string? failure;
    private Probe? probe;
    private ProbeSession? probeSession;
    private int probeMode;
    private bool stopping;
    private bool correctClockDrift;
    private long capturedFrames;
    private long captureGaps;
    private long coordinatedRestarts;
    private int sourceQuietFrames;

    public RoutingSession(string sourceId, IReadOnlyList<AudioEndpoint> endpoints,
        IReadOnlyDictionary<string, SignalSettings> outputSettings, SignalSettings master,
        bool correctClockDrift = true)
    {
        masterSettings = master;
        this.correctClockDrift = correctClockDrift;
        using var enumerator = new MMDeviceEnumerator();
        try
        {
            sourceEndpoint = enumerator.GetDevice(sourceId);
            capture = new EventLoopbackCapture(sourceEndpoint);
            captureFormat = new EndpointFormat(capture.WaveFormat);
            captureBuffer = new StereoBuffer(capture.WaveFormat.SampleRate, capacityMs: 900);
            capture.DataAvailable += OnCaptured;
            capture.RecordingStopped += OnCaptureStopped;

            foreach (var endpoint in endpoints)
            {
                MMDevice? device = null;
                try
                {
                    device = enumerator.GetDevice(endpoint.Id);
                    outputs.Add(endpoint.Id, new RenderOutput(device, outputSettings[endpoint.Id],
                        GetProbeMode, IsClockDriftCorrectionEnabled));
                }
                catch (Exception error) when (error is COMException or NotSupportedException or InvalidOperationException)
                {
                    device?.Dispose();
                    throw new PlaybackEndpointException(endpoint.Id, endpoint.Name, error);
                }
            }

            capture.StartRecording();
            foreach (var output in outputs.Values)
                output.Start();

            pumpThread = new Thread(Pump)
            {
                IsBackground = true,
                Name = "MultiSong audio routing",
                Priority = ThreadPriority.AboveNormal
            };
            pumpThread.Start();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string? GetError() => Volatile.Read(ref failure)
        ?? outputs.Values.Select(output => output.Failure).FirstOrDefault(error => error is not null);

    public long CapturedFrames => Interlocked.Read(ref capturedFrames);
    public RouteDiagnostics GetDiagnostics() =>
        new(Interlocked.Read(ref captureGaps), Interlocked.Read(ref coordinatedRestarts));
    public bool IsSourceQuietForProbe => Volatile.Read(ref sourceQuietFrames) >= AutomaticProbeQuietFrames;

    public IReadOnlyList<string> GetOutputIds() => outputs.Keys.ToArray();

    public IReadOnlyList<OutputStatus> GetStatus() => outputs.Values.Select(output => output.GetStatus()).ToArray();

    public void SetMaster(SignalSettings settings) => Volatile.Write(ref masterSettings, settings);

    public void SetClockDriftCorrection(bool enabled) => Volatile.Write(ref correctClockDrift, enabled);

    private bool IsClockDriftCorrectionEnabled() => Volatile.Read(ref correctClockDrift);

    public void SetOutput(string id, SignalSettings settings)
    {
        if (outputs.TryGetValue(id, out var output))
            output.SetSettings(settings);
    }

    public IDisposable BeginProbeSession(bool bypassOutputDelay, CancellationTokenSource? yieldToSource)
    {
        lock (probeGate)
        {
            ObjectDisposedException.ThrowIf(stopping, this);
            if (probeSession is not null)
                throw new InvalidOperationException("A speaker test is already running.");

            if (yieldToSource is not null && !IsSourceQuietForProbe)
            {
                _ = yieldToSource.CancelAsync();
                throw new OperationCanceledException(yieldToSource.Token);
            }

            probeSession = new ProbeSession(this, yieldToSource);
            Volatile.Write(ref probeMode, bypassOutputDelay ? 2 : 1);
            return probeSession;
        }
    }

    public Task<long> PlayProbeAsync(float[] monoSamples, int sampleRate, string? outputId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(monoSamples);
        if (sampleRate is < 8000 or > 192000)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (monoSamples.Length == 0 || monoSamples.Length > sampleRate * 10)
            throw new ArgumentException("Supply between one frame and ten seconds of probe audio.", nameof(monoSamples));
        token.ThrowIfCancellationRequested();

        var frames = (int)Math.Ceiling(monoSamples.Length * ((double)SampleRate / sampleRate));
        var converted = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            var position = i * ((double)sampleRate / SampleRate);
            var index = Math.Min((int)position, monoSamples.Length - 1);
            var next = Math.Min(index + 1, monoSamples.Length - 1);
            var sample = monoSamples[index] + (monoSamples[next] - monoSamples[index]) * (float)(position - index);
            converted[i] = float.IsFinite(sample) ? Math.Clamp(sample, -0.5f, 0.5f) : 0;
        }

        lock (probeGate)
        {
            ObjectDisposedException.ThrowIf(stopping, this);
            if (probeSession is null)
                throw new InvalidOperationException("Begin the probe session before supplying test audio.");
            if (probe is not null)
                throw new InvalidOperationException("Wait until the previous test signal has been queued.");
            if (outputId is not null && !outputs.ContainsKey(outputId))
                throw new ArgumentException("The requested output is not active.", nameof(outputId));
            if (GetError() is { } error)
                throw new InvalidOperationException(error);

            probe = new Probe(converted, outputId, token);
            return probe.Started.Task;
        }
    }

    public void Dispose()
    {
        lock (probeGate)
        {
            if (stopping)
                return;
            Volatile.Write(ref stopping, true);
            probe?.Started.TrySetCanceled();
            probe = null;
        }

        shutdown.Set();
        if (pumpThread?.IsAlive == true)
            pumpThread.Join();
        try
        {
            if (capture is not null)
            {
                capture.DataAvailable -= OnCaptured;
                capture.RecordingStopped -= OnCaptureStopped;
                capture.Dispose();
            }
        }
        finally
        {
            foreach (var output in outputs.Values)
            {
                try { output.Dispose(); }
                catch (Exception error) { Trace.TraceWarning(error.Message); }
            }
            sourceEndpoint?.Dispose();
            shutdown.Dispose();
        }
    }

    private int GetProbeMode() => Volatile.Read(ref probeMode);

    private void OnCaptured(object? sender, WaveInEventArgs args)
    {
        if (Volatile.Read(ref stopping) || captureFormat is not { } format)
            return;

        var frameCount = args.BytesRecorded / format.Format.BlockAlign;
        var length = frameCount * 2;
        if (decoded.Length < length)
            decoded = new float[length];
        var samples = decoded.AsSpan(0, length);
        format.Decode(args.Buffer.AsSpan(0, args.BytesRecorded), samples);
        captureBuffer!.Append(samples);
        Interlocked.Add(ref capturedFrames, frameCount);
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs args)
    {
        if (!Volatile.Read(ref stopping))
            Volatile.Write(ref failure, args.Exception?.Message ?? "Audio capture stopped unexpectedly.");
    }

    private void Pump()
    {
        var source = new float[PumpBlockFrames * 2];
        var test = new float[PumpBlockFrames * 2];
        var origin = Stopwatch.GetTimestamp();
        var written = 0L;
        var lastCoordinatedResume = origin;
        var recoveryPending = false;
        var captureGap = new SustainedUnderrun(SampleRate * 40 / 1000);
        var sourceWasAudible = false;
        var startedPresentation = false;
        try
        {
            while (!shutdown.WaitOne(4))
            {
                var now = Stopwatch.GetTimestamp();
                var expected = (now - origin) * SampleRate / Stopwatch.Frequency;
                // A debugger stop or system sleep must not create a backlog of stale audio.
                if (expected - written > SampleRate / 4)
                {
                    captureBuffer!.Clear();
                    resumeDetector.MarkGap();
                    written = expected - PumpBlockFrames;
                }

                while (written < expected)
                {
                    var frames = (int)Math.Min(PumpBlockFrames, expected - written);
                    var sourceSamples = source.AsSpan(0, frames * 2);
                    var captureReady = captureBuffer!.Read(sourceSamples, SampleRate, CaptureTargetMs,
                        out int missingSourceFrames, correctClockDrift: IsClockDriftCorrectionEnabled());
                    foreach (var output in outputs.Values)
                        recoveryPending |= output.TakeRecoveryRequest();

                    if (recoveryPending && Stopwatch.GetElapsedTime(lastCoordinatedResume) >= TimeSpan.FromMilliseconds(750))
                    {
                        resumeDetector.MarkGap();
                        recoveryPending = false;
                        Trace.TraceInformation("MultiSong output recovery scheduled after sustained starvation.");
                    }

                    var resumeOffset = resumeDetector.Observe(sourceSamples, captureReady);
                    sourceWasAudible |= resumeDetector.FirstAudibleOffset >= 0;
                    if (sourceWasAudible && captureGap.Observe(missingSourceFrames, frames))
                        Interlocked.Increment(ref captureGaps);
                    Volatile.Write(ref sourceQuietFrames, resumeDetector.QuietFrames);
                    masterEqualizer.Process(sourceSamples, Volatile.Read(ref masterSettings));
                    var blockTime = origin + written * Stopwatch.Frequency / SampleRate;

                    lock (probeGate)
                    {
                        if (resumeDetector.FirstAudibleOffset >= 0 && probeSession is { YieldToSource: { } cancellation } pendingProbe)
                        {
                            EndProbeSession(pendingProbe);
                            _ = cancellation.CancelAsync();
                            resumeOffset = resumeDetector.FirstAudibleOffset;
                            resumeDetector.AcknowledgeResume();
                            Trace.TraceInformation("MultiSong deferred an acoustic probe because source playback resumed.");
                        }

                        if (probeSession is null)
                        {
                            if (resumeOffset >= 0)
                            {
                                if (startedPresentation)
                                    Interlocked.Increment(ref coordinatedRestarts);
                                startedPresentation = true;
                                lastCoordinatedResume = Stopwatch.GetTimestamp();
                                var presentAt = lastCoordinatedResume + Stopwatch.Frequency * ResumeLeadMs / 1000;
                                foreach (var output in outputs.Values)
                                    output.AppendAtResume(sourceSamples[resumeOffset..], presentAt);
                            }
                            else
                            {
                                foreach (var output in outputs.Values)
                                    output.Append(sourceSamples);
                            }
                        }
                        else
                        {
                            resumeDetector.MarkGap();
                            WriteProbeBlock(sourceSamples, test.AsSpan(0, frames * 2), blockTime);
                        }
                    }

                    written += frames;
                }
            }
        }
        catch (Exception error)
        {
            Volatile.Write(ref failure, error.Message);
            lock (probeGate)
                probe?.Started.TrySetException(error);
        }
    }

    private void WriteProbeBlock(Span<float> silence, Span<float> test, long blockTime)
    {
        silence.Clear();
        if (probe is { Token.IsCancellationRequested: true })
        {
            probe.Started.TrySetCanceled(probe.Token);
            probe = null;
        }

        var active = probe;
        if (active is not null)
        {
            test.Clear();
            var frames = Math.Min(test.Length / 2, active.Samples.Length - active.Position);
            for (var index = 0; index < frames; index++)
            {
                test[index * 2] = active.Samples[active.Position + index];
                test[index * 2 + 1] = test[index * 2];
            }
            active.Position += frames;
        }

        foreach (var (id, output) in outputs)
        {
            var receivesProbe = active is not null &&
                (active.OutputId is null || string.Equals(active.OutputId, id, StringComparison.OrdinalIgnoreCase));
            output.Append(receivesProbe ? test : silence);
        }

        if (active is null)
            return;

        active.Started.TrySetResult(blockTime);
        if (active.Position == active.Samples.Length)
            probe = null;
    }

    private void EndProbeSession(ProbeSession session)
    {
        lock (probeGate)
        {
            if (!ReferenceEquals(session, probeSession))
                return;
            probe?.Started.TrySetCanceled();
            probe = null;
            probeSession = null;
            Volatile.Write(ref probeMode, 0);
        }
    }

    private sealed class Probe(float[] samples, string? outputId, CancellationToken token)
    {
        public readonly float[] Samples = samples;
        public readonly string? OutputId = outputId;
        public readonly CancellationToken Token = token;
        public readonly TaskCompletionSource<long> Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Position;
    }

    private sealed class ProbeSession(RoutingSession owner, CancellationTokenSource? yieldToSource) : IDisposable
    {
        public CancellationTokenSource? YieldToSource { get; } = yieldToSource;
        public void Dispose() => owner.EndProbeSession(this);
    }

    private sealed class EventLoopbackCapture(MMDevice endpoint) : WasapiCapture(endpoint, true, 60)
    {
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            AudioClientStreamFlags.Loopback;
    }
}
