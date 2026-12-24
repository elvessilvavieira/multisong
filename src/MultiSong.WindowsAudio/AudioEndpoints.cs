using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;

namespace MultiSong.WindowsAudio;

public sealed record AudioEndpoint(
    string Id,
    string Name,
    bool IsBluetooth,
    bool IsDefault,
    double EstimatedLatencyMs = 0,
    Guid? BluetoothContainer = null);

public static class AudioEndpoints
{
    private static readonly PropertyKey ContainerIdKey = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    public static IReadOnlyList<AudioEndpoint> ListOutputs() => List(DataFlow.Render);

    public static IReadOnlyList<AudioEndpoint> ListInputs() => List(DataFlow.Capture);

    public static IReadOnlyDictionary<string, double> GetEstimatedCompensation(
        IReadOnlyList<AudioEndpoint> outputs)
    {
        if (outputs.Count == 0)
            return new Dictionary<string, double>();

        var latencies = outputs.ToDictionary(
            output => output.Id,
            output => output.EstimatedLatencyMs + (output.IsBluetooth ? 180 : 0));
        var slowest = latencies.Values.Max();
        return latencies.ToDictionary(item => item.Key, item => Math.Round(slowest - item.Value));
    }

    private static IReadOnlyList<AudioEndpoint> List(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        if (enumerator.HasDefaultAudioEndpoint(flow, Role.Multimedia))
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            defaultId = defaultDevice.ID;
        }

        var endpoints = new List<AudioEndpoint>();
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (endpoint)
            {
                var id = endpoint.ID;
                var name = endpoint.FriendlyName;
                var isBluetooth = IsBluetooth(name) || IsBluetooth(endpoint.DeviceFriendlyName) ||
                    IsBluetooth(endpoint.InstanceId) || HasBluetoothAncestor(id);
                Guid? bluetoothContainer = isBluetooth ? ReadBluetoothContainer(endpoint) : null;
                var latencyMs = 0.0;
                try
                {
                    using var client = endpoint.AudioClient;
                    latencyMs = client.DefaultDevicePeriod / 10_000.0;
                }
                catch (COMException)
                {
                    // A device can disappear between enumeration and the period query.
                }

                endpoints.Add(new(id, name, isBluetooth,
                    string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase), latencyMs, bluetoothContainer));
            }
        }

        return endpoints.OrderByDescending(endpoint => endpoint.IsDefault)
            .ThenBy(endpoint => endpoint.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static Guid? ReadBluetoothContainer(MMDevice endpoint)
    {
        try
        {
            var properties = endpoint.Properties;
            return properties.Contains(ContainerIdKey) && properties[ContainerIdKey].Value is Guid id && id != Guid.Empty
                ? id : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static bool IsBluetooth(string? name) =>
        name?.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) is true ||
        name?.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase) is true ||
        name?.Contains("BTHHFENUM", StringComparison.OrdinalIgnoreCase) is true ||
        name?.Contains("BTHLE", StringComparison.OrdinalIgnoreCase) is true;

    private static bool HasBluetoothAncestor(string endpointId)
    {
        const int success = 0;
        var nodeName = new StringBuilder(256);
        if (CM_Locate_DevNode(out var node, @"SWD\MMDEVAPI\" + endpointId, 0) != success)
            return false;

        while (CM_Get_Parent(out var parent, node, 0) == success)
        {
            node = parent;
            nodeName.Clear();
            if (CM_Get_Device_ID(node, nodeName, nodeName.Capacity, 0) == success &&
                IsBluetooth(nodeName.ToString()))
                return true;
        }

        return false;
    }

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNode(out uint node, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_Parent(out uint parent, uint node, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_IDW", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID(uint node, StringBuilder deviceId, int length, uint flags);
}
