using System.Diagnostics;
using MultiSong.Core.Audio;

internal static class AudioBufferChecks
{
    public static void RetainsChannelValues()
    {
        var queue = new StereoBuffer(44_100);
        var stereo = new float[4410 * 2];
        for (var index = 0; index < stereo.Length; index += 2)
        {
            stereo[index] = 0.25f;
            stereo[index + 1] = -0.5f;
        }

        queue.Append(stereo);
        var rendered = new float[480 * 2];
        if (!queue.Read(rendered, 48_000, 70))
            throw new InvalidOperationException("The buffer did not prime from sufficient input.");

        for (var index = 0; index < rendered.Length; index += 2)
        {
            if (Math.Abs(rendered[index] - 0.25f) > 0.0001 ||
                Math.Abs(rendered[index + 1] + 0.5f) > 0.0001)
                throw new InvalidOperationException("Rate conversion altered a constant value or crossed channels.");
        }

        queue.Clear();
        if (queue.Read(rendered, 48_000, 70) || rendered.Any(sample => sample != 0))
            throw new InvalidOperationException("A cleared buffer returned old audio.");
    }

    public static void FollowsClockMismatch()
    {
        var queue = new StereoBuffer(48_000);
        var input = new float[481 * 2];
        var output = new float[480 * 2];
        for (var tick = 0; tick < 9; tick++)
            queue.Append(input.AsSpan(0, output.Length));

        for (var tick = 0; tick < 2_000; tick++)
        {
            // One extra frame per ten blocks is a 208 ppm producer clock offset.
            queue.Append(tick % 10 == 0 ? input : input.AsSpan(0, output.Length));
            if (!queue.Read(output, 48_000, 90))
                throw new InvalidOperationException("The simulated output underrun with sufficient input.");
        }

        var (bufferedMs, driftPpm) = queue.GetStatus();
        if (Math.Abs(driftPpm - 208) > 50 || Math.Abs(bufferedMs - 80) > 2)
            throw new InvalidOperationException($"Correction measured {driftPpm:F0} ppm and {bufferedMs:F1} ms.");
    }

    public static void DetectsTheFirstResumedFrame()
    {
        var detector = new SourceResumeDetector(1_000);
        float[] startsAfterOneFrame = [0, 0, 0.2f, 0.3f];
        if (detector.Observe(startsAfterOneFrame, captureReady: true) != 2)
            throw new InvalidOperationException("Did not identify the first audible frame.");

        detector.Observe(new float[200], captureReady: true);
        if (detector.Observe(startsAfterOneFrame, captureReady: true) != -1)
            throw new InvalidOperationException("A short natural pause reset the output timeline.");

        detector.Observe(new float[300], captureReady: true);
        if (detector.Observe(startsAfterOneFrame, captureReady: true) != 2)
            throw new InvalidOperationException("A sustained pause did not schedule a shared resume.");

        detector.Observe(startsAfterOneFrame, captureReady: false);
        if (detector.Observe(startsAfterOneFrame, captureReady: true) != 2)
            throw new InvalidOperationException("The first fresh audio packet after a capture gap was not marked.");
    }

    public static void ResumesOnCommonTimeline()
    {
        var first = new StereoBuffer(48_000);
        var second = new StereoBuffer(48_000);
        var fresh = Enumerable.Repeat(0.25f, 10_000).ToArray();
        long resumeTime = At(100);
        first.AppendAtResume(fresh, resumeTime);
        second.AppendAtResume(fresh, resumeTime);

        var early = Enumerable.Repeat(1f, 480 * 2).ToArray();
        if (!first.Read(early, 48000, 90, At(80)) || early.Any(sample => sample != 0) || !first.IsAwaitingResume)
            throw new InvalidOperationException("The output advanced its source queue before the shared resume time.");

        var a = new float[480 * 2];
        var b = new float[441 * 2];
        if (!first.Read(a, 48_000, 90, At(98)) || !second.Read(b, 44_100, 90, At(95)))
            throw new InvalidOperationException("One output could not read the shared restart.");

        int firstAudible = Array.FindIndex(a, sample => sample != 0) / 2;
        int secondAudible = Array.FindIndex(b, sample => sample != 0) / 2;
        var timeA = 98 + firstAudible * 1000.0 / 48_000;
        var timeB = 95 + secondAudible * 1000.0 / 44_100;
        if (firstAudible <= 0 || secondAudible <= 0 ||
            Math.Abs(timeA - 100) > 0.05 || Math.Abs(timeB - 100) > 0.05)
            throw new InvalidOperationException($"Output restart times differed: {timeA:F3} ms and {timeB:F3} ms.");
    }

    public static void JoinsAfterResumeBoundary()
    {
        var queue = new StereoBuffer(48_000);
        queue.Append(Enumerable.Repeat(-0.5f, 9_600).ToArray());
        var fresh = new float[9_600];
        for (var frame = 0; frame < fresh.Length / 2; frame++)
            fresh[frame * 2] = fresh[frame * 2 + 1] = frame / 10_000f;

        queue.AppendAtResume(fresh, At(100));
        var samples = new float[480 * 2];
        if (!queue.Read(samples, 48_000, 90) || samples.Any(sample => sample != 0))
            throw new InvalidOperationException("A callback lacking a presentation time released audio.");

        if (!queue.Read(samples, 48_000, 90, At(104)) || queue.IsAwaitingResume ||
            Math.Abs(samples[0] - 0.0192f) > 0.0002 || samples.Any(sample => sample < 0))
            throw new InvalidOperationException("The late output did not join at the current source position.");
    }

    private static long At(int milliseconds) => Stopwatch.Frequency * milliseconds / 1000;
}
