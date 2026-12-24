namespace MultiSong.Core.Audio;

// Detect the first audible frame after missing capture data or a sustained quiet source.
internal sealed class SourceResumeDetector(int sampleRate)
{
    private const float AudibleLevel = 0.0001f;
    // A natural pause shorter than the playback queue can still have audible
    // material waiting to render. Only re-anchor sustained silence or capture gaps.
    private readonly int quietLimit = sampleRate * 140 / 1000;
    private int quietFrames;
    private bool resuming = true;

    public void MarkGap() => resuming = true;

    public int Observe(ReadOnlySpan<float> stereo, bool captureReady)
    {
        if (!captureReady)
        {
            MarkGap();
            return -1;
        }

        for (var offset = 0; offset < stereo.Length; offset += 2)
        {
            if (Math.Abs(stereo[offset]) < AudibleLevel && Math.Abs(stereo[offset + 1]) < AudibleLevel)
            {
                if (quietFrames < quietLimit && ++quietFrames == quietLimit)
                    MarkGap();
                continue;
            }

            quietFrames = 0;
            if (resuming)
            {
                resuming = false;
                return offset;
            }
        }

        return -1;
    }
}
