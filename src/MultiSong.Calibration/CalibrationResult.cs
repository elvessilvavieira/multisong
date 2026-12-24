namespace MultiSong.Calibration;

public sealed record OutputCalibration(
    string OutputId,
    double AddedDelayMs,
    double JitterMs,
    double Confidence,
    double MeasuredLatencyMs);

public sealed record CalibrationResult(IReadOnlyList<OutputCalibration> Outputs)
{
    public double MaximumJitterMs => Outputs.Max(output => output.JitterMs);
    public double MinimumConfidence => Outputs.Min(output => output.Confidence);
}

public enum CalibrationFailure { NotDetected, Unstable, RouteInterrupted }

public sealed class CalibrationSignalException(
    CalibrationFailure reason, string message, IReadOnlyList<string>? missedOutputs = null) : InvalidOperationException(message)
{
    public CalibrationFailure Reason { get; } = reason;
    public IReadOnlyList<string> MissedOutputs { get; } = missedOutputs ?? [];
}
