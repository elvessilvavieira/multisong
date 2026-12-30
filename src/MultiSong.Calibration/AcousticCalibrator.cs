using MultiSong.Core.Calibration;
using MultiSong.WindowsAudio;

namespace MultiSong.Calibration;

public sealed class AcousticCalibrator(AudioRouter router)
{
    private const int RequiredPasses = 2;
    private const int EarlyAgreement = 3;
    private const int AcousticSearchMs = 1800;
    private const int CaptureTailMs = 150;
    private const int DeviceWarmUpMs = 700;
    private const int ListeningTestTailMs = AudioRouter.MaximumDelayMs + 1000;
    private const double MaximumStableSpreadMs = 8;
    private const double MinimumMatchConfidence = 0.70;

    public async Task<CalibrationResult> CalibrateAsync(
        IReadOnlyList<string> outputIds,
        string microphoneId,
        string probeWavePath,
        CancellationToken cancellationToken = default,
        bool quickCheck = false,
        CancellationTokenSource? yieldToSource = null)
    {
        ArgumentNullException.ThrowIfNull(outputIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(microphoneId);
        var outputs = outputIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var activeOutputs = router.ActiveOutputIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (outputs.Length < 2 || outputs.Any(output => !activeOutputs.Contains(output)))
            throw new InvalidOperationException("Start routing to at least two active outputs before calibrating.");

        cancellationToken.ThrowIfCancellationRequested();
        var probe = RecordedProbe.Load(probeWavePath);
        var matcher = new ProbeMatcher(probe.Samples, probe.SampleRate);
        var recordDurationMs = Math.Ceiling(probe.DurationMs) + AcousticSearchMs;

        using var probeSession = router.BeginProbeSession(bypassOutputDelay: true, yieldToSource);
        await using var microphone = new TimedMicrophoneCapture(microphoneId);
        var microphoneRate = await microphone.WaitUntilReadyAsync(cancellationToken).ConfigureAwait(false);
        await Task.Delay(DeviceWarmUpMs, cancellationToken).ConfigureAwait(false);
        if (!quickCheck)
        {
            // Silence can leave a Bluetooth speaker's playback path idle. Discard the first audible
            // pulse so the first measured pass does not also measure the speaker waking up.
            var warmup = Array.ConvertAll(probe.Samples, sample => sample * 0.35f);
            CheckRoute();
            await router.PlayProbeAsync(warmup, probe.SampleRate, null, cancellationToken).ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromMilliseconds(recordDurationMs + CaptureTailMs), cancellationToken)
                .ConfigureAwait(false);
        }

        var completedPasses = new List<ProbeMatch[]>();
        var detections = new int[outputs.Length];
        var retries = new bool[outputs.Length];
        var maximumPasses = quickCheck ? 3 : ProbeConsensus.MaximumPasses;
        var earlyAgreement = quickCheck ? RequiredPasses : EarlyAgreement;
        for (var pass = 0; pass < maximumPasses; pass++)
        {
            var measurements = new ProbeMatch[outputs.Length];
            var allDetected = true;

            for (var index = 0; index < outputs.Length; index++)
            {
                // Reverse alternate passes so a warm-up or environmental change affects both outputs.
                var outputIndex = pass % 2 == 0 ? index : outputs.Length - index - 1;
                var match = await MeasureAsync(outputs[outputIndex]).ConfigureAwait(false);
                if (match is null && !quickCheck && !retries[outputIndex])
                {
                    retries[outputIndex] = true;
                    match = await MeasureAsync(outputs[outputIndex]).ConfigureAwait(false);
                }
                if (match is { } detected)
                {
                    measurements[outputIndex] = detected;
                    detections[outputIndex]++;
                }
                else
                    allDetected = false;
            }

            if (allDetected)
                completedPasses.Add(measurements);

            var early = ProbeConsensus.Find(completedPasses, earlyAgreement, MaximumStableSpreadMs);
            if (early.Count > 0)
                return Summarize(outputs, early);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (completedPasses.Count < RequiredPasses)
            throw new CalibrationSignalException(CalibrationFailure.NotDetected,
                "The microphone could not detect a clear probe on every output in enough passes.",
                outputs.Where((_, index) => detections[index] < RequiredPasses).ToArray());

        var stable = ProbeConsensus.Find(completedPasses, RequiredPasses, MaximumStableSpreadMs);
        if (stable.Count == 0)
            throw new CalibrationSignalException(CalibrationFailure.Unstable,
                "The relative delay changed too much between probes.");

        return Summarize(outputs, stable);

        async Task<ProbeMatch?> MeasureAsync(string outputId)
        {
            CheckRoute();
            long sentAt;
            try
            {
                sentAt = await router.PlayProbeAsync(probe.Samples, probe.SampleRate, outputId, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException) when (router.LastError is not null || !router.IsRunning)
            {
                throw Interrupted();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(recordDurationMs + CaptureTailMs), cancellationToken)
                .ConfigureAwait(false);
            CheckRoute();
            var recording = microphone.Read(sentAt, recordDurationMs);
            var match = recording is null ? null : matcher.Find(recording, microphoneRate, AcousticSearchMs);
            return match is { Confidence: >= MinimumMatchConfidence } ? match : null;
        }
    }

    public async Task PlayTestAsync(string probeWavePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var probe = RecordedProbe.Load(probeWavePath);
        using var probeSession = router.BeginProbeSession(bypassOutputDelay: false);
        await Task.Delay(DeviceWarmUpMs, cancellationToken).ConfigureAwait(false);
        await router.PlayProbeAsync(probe.Samples, probe.SampleRate, null, cancellationToken).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromMilliseconds(probe.DurationMs + ListeningTestTailMs), cancellationToken)
            .ConfigureAwait(false);
    }

    private void CheckRoute()
    {
        if (!router.IsRunning || router.LastError is not null)
            throw Interrupted();
    }

    private static CalibrationSignalException Interrupted() =>
        new(CalibrationFailure.RouteInterrupted, "An audio endpoint stopped during calibration.");

    private static CalibrationResult Summarize(string[] outputIds, IReadOnlyList<ProbeMatch[]> completePasses)
    {
        var medians = new double[outputIds.Length];
        for (var index = 0; index < outputIds.Length; index++)
            medians[index] = Median(completePasses.Select(pass => pass[index].DelayMs));

        var reference = Array.IndexOf(medians, medians.Max());
        var estimates = new double[outputIds.Length];
        var spreads = new double[outputIds.Length];
        for (var index = 0; index < outputIds.Length; index++)
        {
            var offsets = completePasses.Select(pass => pass[index].DelayMs - pass[reference].DelayMs).ToArray();
            estimates[index] = Median(offsets);
            spreads[index] = offsets.Max() - offsets.Min();
        }

        var slowest = estimates.Max();
        var results = new OutputCalibration[outputIds.Length];
        for (var index = 0; index < outputIds.Length; index++)
        {
            results[index] = new OutputCalibration(outputIds[index], slowest - estimates[index], spreads[index],
                Median(completePasses.Select(pass => pass[index].Confidence)), medians[index]);
        }

        return new CalibrationResult(Array.AsReadOnly(results));
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }
}
