using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace MultiSong.Calibration;

internal sealed class TimedMicrophoneCapture : IAsyncDisposable
{
    private const double ReferenceTicksPerSecond = 10_000_000;
    private const int RetainedSeconds = 7;
    private readonly TaskCompletionSource<int> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource shutdown = new();
    private readonly Queue<Packet> packets = new();
    private readonly Task worker;
    private readonly object gate = new();
    private int sampleRate;

    public TimedMicrophoneCapture(string microphoneId)
    {
        worker = Task.Factory.StartNew(() => Record(microphoneId), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public Task<int> WaitUntilReadyAsync(CancellationToken token) =>
        ready.Task.WaitAsync(TimeSpan.FromSeconds(4), token);

    public float[]? Read(long startTimestamp, double durationMs)
    {
        if (worker.IsFaulted)
            worker.GetAwaiter().GetResult();

        // WASAPI QPC timestamps are expressed in 100 ns units. Stopwatch reports raw QPC ticks.
        var start = startTimestamp * (ReferenceTicksPerSecond / Stopwatch.Frequency);
        var length = (int)Math.Ceiling(durationMs * sampleRate / 1000);
        var result = new float[length];
        int covered = 0;
        int lastCoveredFrame = 0;

        lock (gate)
        {
            foreach (var packet in packets)
            {
                var offset = (int)Math.Round((packet.QpcTime - start) * sampleRate / ReferenceTicksPerSecond);
                var first = Math.Max(0, offset);
                var last = Math.Min(length, offset + packet.Samples.Length);
                if (last <= first)
                    continue;

                Array.Copy(packet.Samples, first - offset, result, first, last - first);
                covered += Math.Max(0, last - Math.Max(lastCoveredFrame, first));
                lastCoveredFrame = Math.Max(lastCoveredFrame, last);
            }
        }

        return covered >= length * 0.98 ? result : null;
    }

    public async ValueTask DisposeAsync()
    {
        shutdown.Cancel();
        try
        {
            await worker.ConfigureAwait(false);
        }
        finally
        {
            shutdown.Dispose();
        }
    }

    private void Record(string microphoneId)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(microphoneId);
            if (device.DataFlow != DataFlow.Capture)
                throw new InvalidOperationException("Select a recording endpoint as the calibration microphone.");

            using var client = device.AudioClient;
            using var readyEvent = new EventWaitHandle(false, EventResetMode.AutoReset);
            var format = client.MixFormat;
            var decoder = new MonoWaveDecoder(format);
            sampleRate = format.SampleRate;
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback,
                0, 0, format, Guid.Empty);
            client.SetEventHandle(readyEvent.SafeWaitHandle.DangerousGetHandle());
            var capture = client.AudioCaptureClient;
            WaitHandle[] handles = [shutdown.Token.WaitHandle, readyEvent];
            client.Start();
            try
            {
                while (WaitHandle.WaitAny(handles) == 1 && !shutdown.IsCancellationRequested)
                {
                    while (capture.GetNextPacketSize() > 0 && !shutdown.IsCancellationRequested)
                    {
                        var buffer = capture.GetBuffer(out var frames, out var flags, out _, out var qpcTime);
                        if (frames == 0)
                            break;

                        try
                        {
                            if ((flags & (AudioClientBufferFlags.TimestampError | AudioClientBufferFlags.DataDiscontinuity)) != 0)
                                continue;

                            var samples = (flags & AudioClientBufferFlags.Silent) != 0
                                ? new float[frames]
                                : DecodeBuffer(buffer, format.BlockAlign, frames, decoder);

                            lock (gate)
                            {
                                packets.Enqueue(new Packet(qpcTime, samples));
                                while (packets.Peek().QpcTime < qpcTime - RetainedSeconds * ReferenceTicksPerSecond)
                                    packets.Dequeue();
                            }

                            ready.TrySetResult(sampleRate);
                        }
                        finally
                        {
                            capture.ReleaseBuffer(frames);
                        }
                    }
                }
            }
            finally
            {
                client.Stop();
            }
        }
        catch (Exception error)
        {
            ready.TrySetException(error);
            throw;
        }
    }

    private static float[] DecodeBuffer(IntPtr buffer, int frameBytes, int frames, MonoWaveDecoder decoder)
    {
        var bytes = new byte[checked(frames * frameBytes)];
        Marshal.Copy(buffer, bytes, 0, bytes.Length);
        return decoder.Decode(bytes);
    }

    private sealed record Packet(long QpcTime, float[] Samples);
}
