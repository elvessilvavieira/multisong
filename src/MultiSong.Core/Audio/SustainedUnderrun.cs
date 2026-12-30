namespace MultiSong.Core.Audio;

internal sealed class SustainedUnderrun(int recoveryFrames)
{
    private int missing;
    private bool reported;

    public bool Observe(int missingFrames, int requestedFrames)
    {
        if (missingFrames < requestedFrames)
        {
            missing = 0;
            reported = false;
        }

        if (reported)
            return false;
        missing += missingFrames;
        if (missing < recoveryFrames)
            return false;

        reported = true;
        return true;
    }
}
