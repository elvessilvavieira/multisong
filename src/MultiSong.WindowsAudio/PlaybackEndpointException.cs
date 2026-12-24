namespace MultiSong.WindowsAudio;

/// <summary>Identifies the output that Windows refused to open.</summary>
public sealed class PlaybackEndpointException : InvalidOperationException
{
    private const int EndpointCreateFailed = unchecked((int)0x8889000F);

    internal PlaybackEndpointException(string endpointId, string endpointName, Exception cause)
        : base($"Could not open Windows playback endpoint '{endpointName}'.", cause)
    {
        EndpointId = endpointId;
        EndpointName = endpointName;
        HResult = cause.HResult;
    }

    public string EndpointId { get; }
    public string EndpointName { get; }
    public bool WindowsCouldNotCreateStream => HResult == EndpointCreateFailed;
}
