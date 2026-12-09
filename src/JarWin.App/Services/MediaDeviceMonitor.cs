using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;

namespace DynamicIsland.Services;

/// <summary>Enumerates connected capture devices: audio input endpoints and Windows camera-class devices.</summary>
public static class MediaDeviceMonitor
{
    public sealed record Snapshot(IReadOnlyList<string> Microphones, IReadOnlyList<string> Cameras);

    // GUID_DEVCLASS_CAMERA from Windows setup class definitions.
    private static readonly Guid CameraClass = new("ca3e7ab9-b4c3-4ae6-8251-579ef933890f");
    private const uint DigcfPresent = 0x00000002;
    private const uint SpdrpDeviceDesc = 0x00000000;
    private const uint SpdrpFriendlyName = 0x0000000C;

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoData
    {
        public int Size;
        public Guid ClassGuid;
        public int DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref DeviceInfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet, ref DeviceInfoData deviceInfoData, uint property,
        out uint propertyRegDataType, IntPtr propertyBuffer, uint propertyBufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    public static Snapshot Read()
    {
        return new Snapshot(ReadMicrophones(), ReadCameras());
    }

    private static IReadOnlyList<string> ReadMicrophones()
    {
        var names = new List<string>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device)
                {
                    var name = device.FriendlyName?.Trim();
                    if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("media devices: microphones", ex);
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static IReadOnlyList<string> ReadCameras()
    {
        var names = new List<string>();
        var guid = CameraClass;
        var set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DigcfPresent);
        if (set == new IntPtr(-1))
        {
            Log.Write("media devices: camera enumeration failed: " + Marshal.GetLastWin32Error());
            return names;
        }

        try
        {
            for (uint i = 0; ; i++)
            {
                var info = new DeviceInfoData { Size = Marshal.SizeOf<DeviceInfoData>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref info)) break;

                var name = ReadDeviceProperty(set, ref info, SpdrpFriendlyName)
                    ?? ReadDeviceProperty(set, ref info, SpdrpDeviceDesc);
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
            }
        }
        catch (Exception ex)
        {
            Log.Error("media devices: cameras", ex);
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string? ReadDeviceProperty(IntPtr set, ref DeviceInfoData info, uint property)
    {
        var buffer = Marshal.AllocHGlobal(4096);
        try
        {
            if (!SetupDiGetDeviceRegistryProperty(set, ref info, property, out _, buffer, 4096, out _))
                return null;
            return Marshal.PtrToStringUni(buffer)?.TrimEnd('\0', ' ');
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
