namespace MultiSong.Core.Audio;

// Tracks source activity and locates the first usable frame for an explicitly armed restart.
internal sealed class SourceResumeDetector
{
    private const float AudibleLevel = 0.0001f;
    private bool resuming = true;

    public int QuietFrames { get; private set; }
    public int FirstAudibleOffset { get; private set; }

    public void MarkGap() => resuming = true;
    public void AcknowledgeResume() => resuming = false;

    public int Observe(ReadOnlySpan<float> stereo, bool captureReady)
    {
        FirstAudibleOffset = -1;
        int resumeOffset = -1;
        for (var offset = 0; offset < stereo.Length; offset += 2)
        {
            if (Math.Abs(stereo[offset]) < AudibleLevel && Math.Abs(stereo[offset + 1]) < AudibleLevel)
            {
                if (QuietFrames < int.MaxValue)
                    QuietFrames++;
                continue;
            }

            if (FirstAudibleOffset < 0)
                FirstAudibleOffset = offset;
            QuietFrames = 0;
            if (resuming && captureReady)
            {
                resuming = false;
                resumeOffset = offset;
            }
        }

        return resumeOffset;
    }
}
